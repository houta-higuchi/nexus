using Nexus.File.Errors;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;
using Nexus.File.Assistant;
using Microsoft.Extensions.Options;
using Nexus.File.Uploads;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;

namespace Nexus.File.HttpApi;

public sealed class AssistantFileFilter : IAsyncActionFilter
{
    private readonly ICorrelationIdProvider correlations;
    private readonly UploadOptions uploads;
    private readonly IConfiguration settings;
    private readonly IHttpClientFactory clients;
    private readonly TimeProvider clock;
    private readonly ILogger<AssistantFileFilter> log;

    public AssistantFileFilter(IConfiguration settings, IHttpClientFactory clients, TimeProvider clock,
        ILogger<AssistantFileFilter> log, IOptions<UploadOptions> uploads, ICorrelationIdProvider correlations)
    {
        this.correlations = correlations;
        this.uploads = uploads.Value;
        this.settings = settings;
        this.clients = clients;
        this.clock = clock;
        this.log = log;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var correlationId = correlations.Get() ?? http.TraceIdentifier;
        var method = ((ControllerActionDescriptor)context.ActionDescriptor).MethodInfo.Name;
        var operation = IAssistantFileRequest.Operation(method);
        var group = operation.StartsWith("FileAttachment.", StringComparison.Ordinal) ? "Attachment" : "Statistics";
        var config = settings.GetSection("File:Authorization:" + group);
        var request = http.Request;
        var headers = request.Headers;
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        var status = 503;
        Guid? actor = null;
        Guid? machine = null;
        Guid? callId = null;
        string? decisionId = null;
        string? target = null;
        ActionExecutedContext? executed = null;
        try
        {
            if (!request.IsHttps || headers.Authorization.Count != 1 ||
                !AuthenticationHeaderValue.TryParse(headers.Authorization, out var auth) ||
                !auth.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || auth.Parameter is not { Length: > 0 } token ||
                token.Contains(',') || headers["X-Nexus-Upstream-Proof"].ToString() is not { Length: > 0 } proof ||
                proof.Contains(',') || headers.ContainsKey("Cookie") ||
                headers.Keys.Any(name => name.StartsWith("X-Nexus-", StringComparison.OrdinalIgnoreCase) &&
                    !new[] { "X-Nexus-Upstream-Proof", "X-Nexus-Call-Id", "X-Nexus-Task-Id", "X-Nexus-Purpose" }
                        .Contains(name, StringComparer.OrdinalIgnoreCase)))
                throw new AssistantFileFailure(AssistantFileErrorCodes.Subject);
            if (!uploads.NewFilesOnly) throw new AssistantFileFailure(AssistantFileErrorCodes.Unavailable);
            var (call, bytes) = await AssistantParameters.ParseAsync(request, operation);
            callId = call.GetProperty("callId").GetGuid();
            target = Target(call);
            var decision = await DecideAsync(config, group, operation, token, proof, call, http.RequestAborted);
            actor = decision.GetProperty("subject").GetProperty("subjectId").GetGuid();
            machine = decision.GetProperty("service").GetProperty("subjectId").GetGuid();
            decisionId = decision.GetProperty("decisionId").GetString();
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, actor.Value.ToString("D"))], "Delegated"));
            FileEntry.Bind(http, actor, operation);
            http.Items[typeof(AssistantFileRequest)] = new AssistantFileCall(decision, bytes);
            // Bind only after the exact body and route have been checked against IAM.
            if (operation == "FileStatistics.Freeze")
                context.ActionArguments["input"] = new StatisticsFreezeInput(call.GetProperty("requestId").GetGuid(),
                    call.GetProperty("scopeId").GetString()!, call.GetProperty("sourceRevision").GetString()!,
                    call.GetProperty("directoryIds").Deserialize<Guid[]>()!, call.GetProperty("ruleId").GetString()!);
            if (operation == "FileStatistics.Page")
                context.ActionArguments["input"] = new StatisticsPageInput(call.GetProperty("id").GetGuid(),
                    call.GetProperty("offset").GetInt32());
            if (operation == "FileAttachment.Lines")
                context.ActionArguments["input"] = new AttachmentLinesInput(call.GetProperty("fileId").GetGuid(),
                    call.GetProperty("versionId").GetGuid(), call.GetProperty("first").GetInt32(), call.GetProperty("last").GetInt32());
            executed = await next();
            if (executed.Exception is AssistantFileFailure failure) throw failure;
            if (executed.Exception != null || executed.Result is not ObjectResult { Value: { } dto })
                throw new AssistantFileFailure(AssistantFileErrorCodes.Unavailable);
            var deadline = dto switch
            {
                AttachmentCreatedDto created => created.ExpiresAt,
                AttachmentLinesDto lines => lines.DeliveryDeadline,
                StatisticsManifestDto manifest => manifest.ExpiresAt,
                StatisticsPageDto page => page.DeliveryDeadline,
                AssistantFileDto file => file.ExpiresAt,
                _ => throw new AssistantFileFailure(AssistantFileErrorCodes.Unavailable)
            };
            if (clock.GetUtcNow().ToUnixTimeMilliseconds() >= deadline)
                throw new AssistantFileFailure(group == "Attachment" ? AssistantFileErrorCodes.NotFound : AssistantFileErrorCodes.Expired);
            if (dto is not AssistantFileDto binary)
            {
                if (dto is AttachmentCreatedDto created) target = created.VersionId.ToString();
                if (dto is StatisticsManifestDto manifest) target = manifest.Id.ToString();
                executed.Result = new JsonResult(dto);
            }
            else if (binary.Bytes is byte[] data)
            {
                if (binary.FileName != null)
                    http.Response.Headers.ContentDisposition = "attachment; filename*=UTF-8''" + Uri.EscapeDataString(binary.FileName);
                executed.Result = new FileContentResult(data, group == "Attachment" ? "application/octet-stream" : "text/csv");
            }
            else executed.Result = new NoContentResult();
            status = executed.Result is NoContentResult ? 204 : 200;
        }
        catch (Exception error) when (error is not OperationCanceledException || !http.RequestAborted.IsCancellationRequested)
        {
            status = (error as AssistantFileFailure)?.Code switch
            {
                AssistantFileErrorCodes.Request => 400,
                AssistantFileErrorCodes.Subject => 401,
                AssistantFileErrorCodes.Operation => 403,
                AssistantFileErrorCodes.NotFound => 404,
                AssistantFileErrorCodes.Conflict or AssistantFileErrorCodes.Expired => 409,
                AssistantFileErrorCodes.InvalidInput => 422,
                _ => 503
            };
            var code = status switch
            {
                400 => "Request", 401 => "Subject", 403 => "Operation", 404 => "NotFound",
                409 => "Conflict", 422 => "InvalidInput", _ => "Unavailable"
            };
            var result = new JsonResult(new { code, correlationId }) { StatusCode = status };
            if (executed == null) context.Result = result;
            else
            {
                executed.ExceptionHandled = true;
                executed.Result = result;
            }
        }
        finally
        {
            log.LogInformation("Assistant file {Operation} actor {Actor} machine {Machine} call {CallId} decision {DecisionId} target {Target} status {Status} trace {CorrelationId}",
                operation, actor, machine, callId, decisionId, target, status, correlationId);
        }
    }

    private static string? Target(JsonElement call) => call.TryGetProperty("id", out var id) ? id.GetString() :
        call.TryGetProperty("versionId", out var version) ? version.GetString() : null;

    private async Task<JsonElement> DecideAsync(IConfiguration config, string group, string operation,
        string token, string proof, JsonElement call, CancellationToken ct)
    {
        var task = call.TryGetProperty("taskId", out _);
        var prefix = task ? "Worker" : "Online";
        if (config[task ? "WorkerTarget" : "Target"] is not { Length: >= 32 } executor ||
            config["Revision"] is not { Length: > 0 } revision ||
            config[prefix + "ClientId"] is not { Length: > 0 } clientId ||
            !Guid.TryParseExact(config[prefix + "RoleId"], "D", out var role) || role == Guid.Empty ||
            task && (config["Target"] == executor || config["OnlineClientId"] == clientId ||
                Guid.TryParse(config["OnlineRoleId"], out var online) && role == online))
            throw new AssistantFileFailure(AssistantFileErrorCodes.Unavailable);
        var mode = task ? "onBehalfTask" : "delegated";
        var path = group == "Attachment" ? "private-attachments" : "statistics";
        var capability = group == "Attachment" ? "privateAttachmentAssignment" : "statisticsAssignment";
        var entry = new { application = "File", api = operation, operation, revision };
        using var client = clients.CreateClient("FileAuthorization");
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/authorization/v1/{path}-decisions");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", executor);
        message.Headers.Add("X-Nexus-Subject-Proof", token);
        message.Headers.Add("X-Nexus-Upstream-Proof", proof);
        message.Content = JsonContent.Create(new
        {
            schemaVersion = "1.0", stage = "service", mode, entry, call, capabilities = new[] { capability }
        });
        using var response = await client.SendAsync(message, ct);
        var strict = new JsonSerializerOptions { AllowDuplicateProperties = false };
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(strict, ct);
        if ((int)response.StatusCode != 200)
            throw new AssistantFileFailure(((int)response.StatusCode, result.GetProperty("code").GetString()) switch
            {
                (401, "Subject") => AssistantFileErrorCodes.Subject,
                (403, "Operation") => AssistantFileErrorCodes.Operation,
                _ => AssistantFileErrorCodes.Unavailable
            });
        if (result.EnumerateObject().Count() != 10 || result.GetProperty("schemaVersion").GetString() != "1.0" ||
            result.GetProperty("stage").GetString() != "service" || result.GetProperty("mode").GetString() != mode ||
            !JsonElement.DeepEquals(result.GetProperty("entry"), JsonSerializer.SerializeToElement(entry)) ||
            !JsonElement.DeepEquals(result.GetProperty("call"), call) ||
            !Guid.TryParseExact(result.GetProperty("decisionId").GetString(), "N", out var d) || d == Guid.Empty ||
            !Guid.TryParseExact(result.GetProperty("chainId").GetString(), "N", out var chain) || chain == Guid.Empty || d == chain ||
            string.IsNullOrWhiteSpace(result.GetProperty("snapshot").GetString())) throw new JsonException();
        using var stream = typeof(AssistantFileFilter).Assembly.GetManifestResourceStream("File." + group)!;
        var use = JsonSerializer.Deserialize<JsonElement>(stream).GetProperty("apis").EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == operation).GetProperty("uses")[0];
        var ids = new HashSet<string>();
        var actor = Validate(result.GetProperty("subject"), false);
        var service = Validate(result.GetProperty("service"), true);
        // IAM authenticated this exact token. Reject a decision for a different service.
        if (actor == service || token.Split('.') is not [_, var payload, _]) throw new JsonException();
        var claims = JsonSerializer.Deserialize<JsonElement>(WebEncoders.Base64UrlDecode(payload), strict);
        if (claims.GetProperty("sub").GetString() != $"machine:{service:D}" ||
            claims.GetProperty("machine_client").GetString() != clientId) throw new JsonException();
        return result;

        Guid Validate(JsonElement party, bool machine)
        {
            var subject = party.GetProperty("subjectId").GetGuid();
            if (subject == Guid.Empty || party.EnumerateObject().Count() != (machine ? 4 : 3) ||
                party.GetProperty("kind").GetString() != (machine ? "service" : "user") ||
                machine && party.GetProperty("clientId").GetString() != clientId ||
                party.GetProperty("assignments").GetArrayLength() == 0) throw new JsonException();
            foreach (var row in party.GetProperty("assignments").EnumerateArray())
            {
                var org = row.GetProperty("organizationId").Deserialize<Guid?>();
                var source = row.GetProperty("source").GetString();
                var id = row.GetProperty("roleId").GetGuid();
                if (row.EnumerateObject().Count() != 11 || org == Guid.Empty || id == Guid.Empty ||
                    (machine ? id != role || org.HasValue || source != "machine" :
                        org.HasValue ? source is not ("assignment" or "position") : source != "global") ||
                    row.GetProperty("boundary").GetString() != (org.HasValue ? "organization" : "global") ||
                    row.GetProperty("sourceId").GetString() is not { Length: > 0 } key || !ids.Add(key) ||
                    row.GetProperty("feature").GetString() != operation ||
                    row.GetProperty("resource").GetString() != use.GetProperty("resource").GetString() ||
                    row.GetProperty("action").GetString() != use.GetProperty("action").GetString() ||
                    row.GetProperty("purpose").GetString() != use.GetProperty("purpose").GetString() ||
                    row.GetProperty("mandatory").EnumerateObject().Count() != 1 ||
                    row.GetProperty("mandatory").GetProperty("type").GetString() != "all" ||
                    !JsonElement.DeepEquals(row.GetProperty("fields"), use.GetProperty("fieldCeiling")))
                    throw new JsonException();
            }
            return subject;
        }
    }
}
