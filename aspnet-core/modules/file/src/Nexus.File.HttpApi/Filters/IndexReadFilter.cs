using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Nexus.File.Errors;
using Nexus.File.Permissions;
using Nexus.File.VersionGrants;
using Nexus.HttpClients.Authorization;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;

namespace Nexus.File.HttpApi;

public sealed class IndexReadFilter : IAsyncResourceFilter, IAsyncActionFilter, IAlwaysRunResultFilter
{
    private readonly IConfiguration settings;
    private readonly IHttpClientFactory clients;
    private readonly ICorrelationIdProvider correlations;
    private readonly ILogger<IndexReadFilter> log;
    private static readonly JsonElement scopeApis = JsonSerializer.Deserialize<JsonElement>(
        typeof(IndexReadFilter).Assembly.GetManifestResourceStream("file-source")!).GetProperty("apis");
    private static readonly JsonElement contract = Contract();
    private static readonly JsonSerializerOptions strict = new JsonSerializerOptions { AllowDuplicateProperties = false };

    public IndexReadFilter(IConfiguration settings, IHttpClientFactory clients, ICorrelationIdProvider correlations,
        ILogger<IndexReadFilter> log)
    {
        this.settings = settings;
        this.clients = clients;
        this.correlations = correlations;
        this.log = log;
    }

    private static JsonElement Contract()
    {
        using var stream = typeof(IndexReadFilter).Assembly.GetManifestResourceStream("File.Read")!;
        var apis = JsonNode.Parse(stream)!["apis"]!.AsArray();
        foreach (var api in apis)
            api!["enabled"] = api["code"]!.GetValue<string>() is "FileRead.IndexMetadata" or "FileRead.IndexContent";
        return JsonSerializer.SerializeToElement(apis);
    }

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        var operation = http.Items[typeof(IFileEntry)] as string;
        if (operation is "FileRead.Members" or "FileRead.Retirement")
        {
            var request = http.Request;
            try
            {
                if (!request.HasJsonContentType()) throw new JsonException();
                request.EnableBuffering(8192, 8192);
                var input = await request.ReadFromJsonAsync<JsonElement>(strict, http.RequestAborted);
                request.Body.Position = 0;
                if (operation == "FileRead.Retirement")
                {
                    if (input.EnumerateObject().Count() != 2 ||
                        !input.GetProperty("fileId").TryGetGuid(out var file) || file == Guid.Empty ||
                        !input.GetProperty("versionId").TryGetGuid(out var version) || version == Guid.Empty)
                        throw new JsonException();
                    http.Items[typeof(FileReads.RetirementController)] = (file, version);
                }
                else
                {
                    var expected = input.GetProperty("expected");
                    var hasCursor = input.TryGetProperty("cursor", out var cursor);
                    if (input.EnumerateObject().Count() != (hasCursor ? 2 : 1) ||
                        hasCursor && string.IsNullOrWhiteSpace(cursor.GetString()) ||
                        expected.EnumerateObject().Count() != 2 ||
                        !expected.GetProperty("revision").TryGetInt64(out var revision) || revision is < 0 or > 9007199254740991 ||
                        string.IsNullOrWhiteSpace(expected.GetProperty("authorizationVersion").GetString())) throw new JsonException();
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or IOException)
            {
                context.Result = new StatusCodeResult(400);
                return;
            }
        }
        await next();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var request = http.Request;
        var ct = http.RequestAborted;
        var operation = http.Items[typeof(IFileEntry)] as string;
        var retirement = operation == "FileRead.Retirement";
        var scope = operation is "FileRead.Revision" or "FileRead.Members";
        if (request.Query.Count > 0 || (http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true) != (retirement || operation == "FileRead.Members") ||
            (scope || retirement) && (!request.IsHttps || request.Headers.ContainsKey("X-Nexus-Operation") ||
                http.Features.Get<IHttpRequestFeature>()?.RawTarget?.Contains('%') == true) ||
            context.ActionArguments.Values.OfType<Guid>().Contains(Guid.Empty))
        {
            context.Result = new StatusCodeResult(400);
            return;
        }
        var (status, api) = scope || retirement
            ? (200, (scope ? scopeApis : contract).EnumerateArray().Single(a => a.GetProperty("operation").GetString() == operation))
            : await OperationRoutes.MatchAsync(request, contract, ct);
        if (status != 200 || api.GetProperty("operation").GetString() != operation ||
            !Guid.TryParse(http.User.FindFirst(AbpClaimTypes.UserId)?.Value, out var actor) ||
            request.Headers.Authorization.Count != 1 ||
            !AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var token) ||
            request.Headers.ContainsKey("Cookie") ||
            request.Headers.Keys.Any(name => name.StartsWith("X-Nexus-", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("X-Nexus-Operation", StringComparison.OrdinalIgnoreCase)) ||
            request.Headers.TryGetValue("X-Nexus-Operation", out var header) && (header.Count != 1 || header[0] != operation))
        {
            context.Result = new StatusCodeResult(403);
            return;
        }
        var revision = settings["File:Authorization:Revision"];
        var clientId = settings[retirement ? "File:Authorization:Retirement:ClientId" : "File:Authorization:IndexClientId"];
        if (string.IsNullOrWhiteSpace(revision) || string.IsNullOrWhiteSpace(clientId) ||
            settings[retirement ? "File:Authorization:Retirement:Machine" : "File:Authorization:IndexMachine"] is not { Length: >= 32 } credential)
        {
            context.Result = new StatusCodeResult(503);
            return;
        }
        var entry = JsonSerializer.SerializeToElement(new { application = "File", operation, api = operation, revision });
        try
        {
            using var client = clients.CreateClient("FileAuthorization");
            using var message = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/file-qa-decisions");
            message.Headers.Authorization = new("Bearer", credential);
            message.Headers.Add("X-Nexus-Subject-Proof", token.Parameter);
            message.Content = JsonContent.Create(new
            {
                schemaVersion = "1.0", stage = "service", mode = "machine", entry,
                capabilities = new[] { "fileQaAssignment" }
            });
            using var response = await client.SendAsync(message, ct);
            var decision = await response.Content.ReadFromJsonAsync<JsonElement>(strict, ct);
            if ((int)response.StatusCode != 200)
            {
                context.Result = new StatusCodeResult(((int)response.StatusCode, decision.GetProperty("code").GetString()) switch
                {
                    (401, "Subject") => 401, (403, "Operation") => 403, _ => 503
                });
                return;
            }
            Validate(decision, entry, api, actor, clientId);
            http.Items[typeof(IndexReadRequest)] = decision;
            http.Items[typeof(IndexReadFilter)] = decision.GetProperty("decisionId").GetString();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or
            OperationCanceledException or KeyNotFoundException or FormatException)
        {
            context.Result = new StatusCodeResult(503);
            return;
        }
        var executed = await next();
        if (executed.Exception != null)
        {
            executed.ExceptionHandled = true;
            executed.Result = new StatusCodeResult(executed.Exception switch
            {
                VersionGrantFailure { Status: 409 } => 409,
                VersionGrantFailure { Status: 400 } => 400,
                VersionGrantFailure { Status: 404 } or BusinessException { Code: UploadErrorCodes.FileMissing } => 404,
                _ => 503
            });
        }
    }

    private static void Validate(JsonElement result, JsonElement entry, JsonElement api, Guid actor, string clientId)
    {
        var subject = result.GetProperty("subject");
        var rows = subject.GetProperty("assignments");
        var scope = entry.GetProperty("operation").GetString() is "FileRead.Revision" or "FileRead.Members";
        if (scope && string.IsNullOrWhiteSpace(result.GetProperty("authorizationVersion").GetString()) ||
            result.EnumerateObject().Count() != (scope ? 8 : 7) || result.GetProperty("schemaVersion").GetString() != "1.0" ||
            result.GetProperty("stage").GetString() != "service" || result.GetProperty("mode").GetString() != "machine" ||
            !JsonElement.DeepEquals(entry, result.GetProperty("entry")) ||
            string.IsNullOrWhiteSpace(result.GetProperty("decisionId").GetString()) ||
            string.IsNullOrWhiteSpace(result.GetProperty("snapshot").GetString()) ||
            subject.EnumerateObject().Count() != 4 || subject.GetProperty("kind").GetString() != "service" ||
            subject.GetProperty("clientId").GetString() != clientId || subject.GetProperty("subjectId").GetGuid() != actor ||
            rows.GetArrayLength() == 0) throw new JsonException();
        var ids = new HashSet<string>();
        foreach (var row in rows.EnumerateArray())
        {
            var sourceId = row.GetProperty("sourceId").GetString();
            var roleId = row.GetProperty("roleId").GetGuid();
            var fields = JsonNode.Parse(api.GetProperty("uses")[0].GetProperty("fieldCeiling").GetRawText())!;
            if (entry.GetProperty("operation").GetString() == "FileRead.Members" &&
                row.GetProperty("fields").GetProperty("name").GetProperty("read").GetString() == "hidden")
                fields["name"]!["read"] = "hidden";
            if (string.IsNullOrWhiteSpace(sourceId) || !ids.Add(sourceId) || roleId == Guid.Empty ||
                !JsonElement.DeepEquals(row, JsonSerializer.SerializeToElement(new
                {
                    source = "machine", sourceId, roleId, organizationId = (Guid?)null,
                    feature = api.GetProperty("linkedFeatures"), resource = api.GetProperty("uses")[0].GetProperty("resource"), action = "Read",
                    purpose = api.GetProperty("uses")[0].GetProperty("purpose"), boundary = "global", mandatory = new { type = "all" },
                    fields
                }))) throw new JsonException();
        }
    }

    public void OnResultExecuting(ResultExecutingContext context)
    {
        var http = context.HttpContext;
        var status = (context.Result as IStatusCodeActionResult)?.StatusCode ?? 200;
        if (status < 400) return;
        var code = status switch
        {
            400 => "Request", 401 => "Subject", 403 => "Operation", 404 => "NotFound", 409 => "Conflict", _ => "Unavailable"
        };
        context.Result = new JsonResult(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }) { StatusCode = status };
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
        var http = context.HttpContext;
        log.LogInformation("Index read {Actor} {Operation} {FileId} {VersionId} {DecisionId} {Status} {CorrelationId}",
            http.User.FindFirst(AbpClaimTypes.UserId)?.Value, http.Items[typeof(IFileEntry)], http.Request.RouteValues["fileId"],
            http.Request.RouteValues["versionId"], http.Items[typeof(IndexReadFilter)],
            context.Exception == null ? http.Response.StatusCode : 503, correlations.Get());
    }
}
