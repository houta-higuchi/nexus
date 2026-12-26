using System.Data.Common;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;
using Nexus.File.VersionGrants;
using Nexus.File.FileReads;
using Volo.Abp.Uow;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;

namespace Nexus.File.HttpApi;

public sealed class FileReadFilter : IAsyncActionFilter, IAsyncResourceFilter
{
    private readonly IFileVersionReader versions;
    private readonly IUnitOfWorkManager units;
    private readonly IConfiguration settings;
    private readonly IHttpClientFactory clients;
    private readonly ICorrelationIdProvider correlations;
    private readonly ILogger<FileReadFilter> log;
    private static readonly JsonElement entries = LoadEntries();

    public FileReadFilter(IConfiguration settings, IHttpClientFactory clients, ICorrelationIdProvider correlations,
        ILogger<FileReadFilter> log, IFileVersionReader versions, IUnitOfWorkManager units)
    {
        this.versions = versions;
        this.units = units;
        this.settings = settings;
        this.clients = clients;
        this.correlations = correlations;
        this.log = log;
    }

    private static JsonElement LoadEntries()
    {
        using var stream = typeof(FileReadFilter).Assembly.GetManifestResourceStream("File.Read")!;
        return JsonSerializer.Deserialize<JsonElement>(stream).GetProperty("apis");
    }

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        var request = http.Request;
        http.Response.Headers.CacheControl = "no-store";
        var action = ((ControllerActionDescriptor)context.ActionDescriptor).MethodInfo.Name;
        if (action is "LinesAsync" or "RenderAsync")
        {
            try
            {
                if (!request.HasJsonContentType()) throw new JsonException();
                request.EnableBuffering();
                var value = await request.ReadFromJsonAsync<JsonElement>(
                    new JsonSerializerOptions { AllowDuplicateProperties = false }, http.RequestAborted);
                if (action == "RenderAsync")
                {
                    if (value.EnumerateObject().Count() != 1 || value.GetProperty("page").GetInt32() is < 1 or > 128)
                        throw new JsonException();
                }
                else
                {
                    var first = value.GetProperty("first").GetInt32();
                    var last = value.GetProperty("last").GetInt32();
                    if (value.EnumerateObject().Count() != 2 || first <= 0 || last < first || last - first >= 100)
                        throw new JsonException();
                }
                request.Body.Position = 0;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
            {
                context.Result = new JsonResult(new { code = "Request", correlationId = correlations.Get() ?? http.TraceIdentifier })
                    { StatusCode = 400 };
                return;
            }
        }
        await next();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        var request = http.Request;
        var ct = http.RequestAborted;
        var operation = ((ControllerActionDescriptor)context.ActionDescriptor).MethodInfo.Name switch
        {
            "AttachmentAsync" => "FileRead.Download",
            "LinesAsync" => "FileRead.Lines", "RenderAsync" => "FileRead.Page",
            "CurrentAsync" => "FileRead.Current",
            "CheckAsync" => "FileRead.Check", "MetadataAsync" => "FileRead.Metadata", "StreamAsync" => "FileRead.Content",
            _ => throw new InvalidOperationException()
        };
        Guid callId = default;
        string? decisionId = null;
        void Reject(int status)
        {
            var code = status switch
            {
                400 => "Request", 401 => "Subject", 403 => "Operation", 404 => "NotFound", _ => "Unavailable"
            };
            var correlationId = correlations.Get() ?? http.TraceIdentifier;
            log.LogWarning("Denied {Operation} {CallId} {DecisionId} {Code} {CorrelationId}",
                operation, callId, decisionId, code, correlationId);
            context.Result = new JsonResult(new { code, correlationId }) { StatusCode = status };
        }

        if (!request.IsHttps || request.Headers.Authorization.Count != 1 ||
            !AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var auth) ||
            !auth.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || auth.Parameter is not { Length: > 0 } token ||
            token.Contains(',') || request.Headers["X-Nexus-Upstream-Proof"].ToString() is not { Length: > 0 } proof ||
            proof.Contains(',') || request.Headers.ContainsKey("Cookie") ||
            request.Headers.ContainsKey("X-Nexus-Subject-Proof") || request.Headers.ContainsKey("X-Nexus-Delegation-Proof") ||
            request.Headers.ContainsKey("X-Nexus-Task-Actor") || request.Headers.ContainsKey("X-Nexus-Task-Proof") ||
            request.Headers.ContainsKey("X-Nexus-User") || request.Headers.ContainsKey("X-Nexus-Operation"))
        {
            Reject(401);
            return;
        }
        var range = context.ActionArguments.TryGetValue("input", out var input) ? input as LineRangeInput : null;
        var download = operation == "FileRead.Download";
        var page = input as PageInput;
        var preview = operation is "FileRead.Lines" or "FileRead.Page";
        var current = operation == "FileRead.Current";
        var requireCurrent = request.QueryString.Value == "?requireCurrent=true";
        var versionId = context.ActionArguments.TryGetValue("versionId", out var id) && id is Guid value ? value : Guid.Empty;
        if (context.ActionArguments["fileId"] is not Guid fileId || fileId == Guid.Empty ||
            !current && versionId == Guid.Empty ||
            !Guid.TryParseExact(request.Headers["X-Nexus-Call-Id"], "D", out callId) || callId == Guid.Empty ||
            request.Headers.ContainsKey("Range") ||
            (download ? request.QueryString.HasValue || request.Headers.ContainsKey("X-Nexus-Task-Id") ||
                http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true ||
                request.Path.Value != $"/internal/file/files/{fileId:D}/versions/{versionId:D}/download" :
                preview ? (operation == "FileRead.Page" ? page == null : range == null) || request.QueryString.HasValue || request.Headers.ContainsKey("X-Nexus-Task-Id") ||
                request.Path.Value != $"/internal/file/files/{fileId:D}/versions/{versionId:D}/preview/{operation[9..].ToLowerInvariant()}" :
                http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true ||
                (current ? request.QueryString.HasValue || request.Headers.ContainsKey("X-Nexus-Task-Id") ||
                    request.Path.Value != $"/internal/file/files/{fileId:D}/qa/current" :
                    !requireCurrent && request.QueryString.Value != "?requireCurrent=false" ||
                    request.Path.Value != $"/internal/file/files/{fileId:D}/versions/{versionId:D}/qa/{operation[9..].ToLowerInvariant()}")))
        {
            Reject(400);
            return;
        }
        var task = request.Headers.ContainsKey("X-Nexus-Task-Id");
        Guid taskId = default;
        if (task && (!Guid.TryParseExact(request.Headers["X-Nexus-Task-Id"], "D", out taskId) || taskId == Guid.Empty))
        {
            Reject(400);
            return;
        }
        var prefix = task ? "File:Authorization:Worker" : "File:Authorization:Online";
        if (settings[prefix + "Target"] is not { Length: >= 32 } executor ||
            settings["File:Authorization:Revision"] is not { Length: > 0 } revision ||
            settings[prefix + "ClientId"] is not { Length: > 0 } clientId ||
            !Guid.TryParseExact(settings[prefix + "RoleId"], "D", out var role) || role == Guid.Empty)
        {
            Reject(503);
            return;
        }
        var mode = task ? "onBehalfTask" : "delegated";
        object call = page != null ? new { callId, fileId, versionId, purpose = "preview", page = page.Page } :
            download ? new { callId, fileId, versionId, purpose = "download" } :
            preview ? new { callId, fileId, versionId, purpose = "preview", first = range!.First, last = range.Last } :
            current ? new { callId, fileId, purpose = "qa", requireCurrent = true } :
            task ? new { callId, taskId, fileId, versionId, purpose = "qa", requireCurrent }
            : new { callId, fileId, versionId, purpose = "qa", requireCurrent };
        var entry = new { application = "File", api = operation, operation, revision };
        try
        {
            using var client = clients.CreateClient("FileAuthorization");
            using var query = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/file-qa-decisions");
            query.Headers.Authorization = new("Bearer", executor);
            query.Headers.Add("X-Nexus-Subject-Proof", token);
            query.Headers.Add("X-Nexus-Upstream-Proof", proof);
            Guid resolvedVersionId = default;
            if (current)
            {
                using var unit = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = false }, requiresNew: true);
                resolvedVersionId = await versions.CurrentIdAsync(fileId, ct);
                await unit.CompleteAsync(ct);
            }
            query.Content = current ? JsonContent.Create(new
            {
                schemaVersion = "1.0", stage = "service", mode, entry, call, resolvedVersionId, capabilities = new[] { "fileQaAssignment" }
            }) : JsonContent.Create(new
            {
                schemaVersion = "1.0", stage = "service", mode, entry, call, capabilities = new[] { "fileQaAssignment" }
            });
            using var response = await client.SendAsync(query, ct);
            var result = await response.Content.ReadFromJsonAsync<JsonElement>(
                new JsonSerializerOptions { AllowDuplicateProperties = false }, ct);
            if ((int)response.StatusCode != 200)
            {
                Reject(((int)response.StatusCode, result.GetProperty("code").GetString()) switch
                {
                    (401, "Subject") => 401, (403, "Operation") => 403, _ => 503
                });
                return;
            }

            if (result.EnumerateObject().Count() != (current ? 11 : 10) ||
                current && result.GetProperty("resolvedVersionId").GetGuid() != resolvedVersionId ||
                result.GetProperty("schemaVersion").GetString() != "1.0" ||
                result.GetProperty("stage").GetString() != "service" || result.GetProperty("mode").GetString() != mode ||
                !JsonElement.DeepEquals(result.GetProperty("entry"), JsonSerializer.SerializeToElement(entry)) ||
                !JsonElement.DeepEquals(result.GetProperty("call"), JsonSerializer.SerializeToElement(call)) ||
                !Guid.TryParseExact(result.GetProperty("decisionId").GetString(), "N", out var d) || d == Guid.Empty ||
                !Guid.TryParseExact(result.GetProperty("chainId").GetString(), "N", out var chain) || chain == Guid.Empty || d == chain ||
                string.IsNullOrWhiteSpace(result.GetProperty("snapshot").GetString())) throw new JsonException();
            decisionId = d.ToString("N");
            var ids = new HashSet<string>();
            var api = entries.EnumerateArray().Single(a => a.GetProperty("code").GetString() == operation);
            var actor = Validate(result.GetProperty("subject"), api, ids, null, null);
            var machine = Validate(result.GetProperty("service"), api, ids, role, clientId);
            // IAM authenticated this exact token. Verify its claims agree with the returned service.
            var segments = token.Split('.');
            if (segments.Length != 3 || actor == machine) throw new JsonException();
            var claims = JsonSerializer.Deserialize<JsonElement>(WebEncoders.Base64UrlDecode(segments[1]));
            if (claims.GetProperty("sub").GetString() != $"machine:{machine:D}" ||
                claims.GetProperty("machine_client").GetString() != clientId) throw new JsonException();
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, actor.ToString("D"))], "Delegated"));
            FileEntry.Bind(http, actor, operation);
            http.Items[typeof(FileReadRequest)] = result;
        }
        catch (Exception ex) when (ex is DbException or Volo.Abp.BusinessException or HttpRequestException or JsonException or InvalidOperationException or
            OperationCanceledException or KeyNotFoundException or FormatException)
        {
            Reject(503);
            return;
        }
        var executed = await next();
        if (executed.Exception is VersionGrantFailure or DbException or TimeoutException or IOException or Volo.Abp.BusinessException)
        {
            Reject(executed.Exception is VersionGrantFailure failure ? failure.Status : 503);
            executed.ExceptionHandled = true;
            executed.Result = context.Result;
        }
    }

    private static Guid Validate(JsonElement party, JsonElement api, HashSet<string> ids, Guid? role, string? client)
    {
        var machine = role.HasValue;
        var subject = party.GetProperty("subjectId").GetGuid();
        var ceiling = api.GetProperty("uses")[0].GetProperty("fieldCeiling");
        if (subject == Guid.Empty || party.EnumerateObject().Count() != (machine ? 4 : 3) ||
            party.GetProperty("kind").GetString() != (machine ? "service" : "user") ||
            machine && party.GetProperty("clientId").GetString() != client ||
            party.GetProperty("assignments").GetArrayLength() == 0) throw new JsonException();
        foreach (var row in party.GetProperty("assignments").EnumerateArray())
        {
            var org = row.GetProperty("organizationId").Deserialize<Guid?>();
            var source = row.GetProperty("source").GetString();
            var id = row.GetProperty("roleId").GetGuid();
            var fields = row.GetProperty("fields");
            if (row.EnumerateObject().Count() != 11 || org == Guid.Empty || id == Guid.Empty ||
                (machine ? id != role || org.HasValue || source != "machine" :
                    org.HasValue ? source is not ("assignment" or "position") : source != "global") ||
                row.GetProperty("boundary").GetString() != (org.HasValue ? "organization" : "global") ||
                row.GetProperty("sourceId").GetString() is not { Length: > 0 } key || string.IsNullOrWhiteSpace(key) || !ids.Add(key) ||
                row.GetProperty("feature").GetString() != api.GetProperty("linkedFeatures").GetString() ||
                row.GetProperty("resource").GetString() != "FileVersion" || row.GetProperty("action").GetString() != "Read" ||
                row.GetProperty("purpose").GetString() != api.GetProperty("uses")[0].GetProperty("purpose").GetString() || row.GetProperty("mandatory").EnumerateObject().Count() != 1 ||
                row.GetProperty("mandatory").GetProperty("type").GetString() != "all" ||
                fields.EnumerateObject().Count() != ceiling.EnumerateObject().Count()) throw new JsonException();
            foreach (var field in fields.EnumerateObject())
                if (!ceiling.TryGetProperty(field.Name, out _) || field.Value.EnumerateObject().Count() != 2 ||
                    field.Value.GetProperty("read").GetString() is not ("plain" or "hidden") ||
                    field.Value.GetProperty("permissions").GetArrayLength() != 0) throw new JsonException();
        }
        return subject;
    }
}
