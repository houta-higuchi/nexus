using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Http.Features;
using Nexus.File.VersionGrants;
using Nexus.HttpClients.Authorization;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;

namespace Nexus.File.HttpApi;

public sealed class VersionGrantFilter : IAsyncResourceFilter, IAsyncActionFilter, IAlwaysRunResultFilter
{
    private static readonly JsonElement contract = LoadContract();
    private readonly IConfiguration settings;
    private readonly IHttpClientFactory clients;
    private readonly ICorrelationIdProvider correlations;
    private readonly ILogger<VersionGrantFilter> log;

    public VersionGrantFilter(IConfiguration settings, IHttpClientFactory clients, ICorrelationIdProvider correlations,
        ILogger<VersionGrantFilter> log)
    {
        this.settings = settings;
        this.clients = clients;
        this.correlations = correlations;
        this.log = log;
    }

    private static JsonElement LoadContract()
    {
        using var stream = typeof(VersionGrantFilter).Assembly.GetManifestResourceStream("File.VersionGrants")!;
        // Match installed routes only. IAM independently checks the enabled flag of the active revision.
        var entries = System.Text.Json.Nodes.JsonNode.Parse(stream)!["apis"]!.AsArray();
        foreach (var api in entries) api!["enabled"] = true;
        return JsonSerializer.SerializeToElement(entries);
    }

    private JsonResult Error(HttpContext http, int status)
    {
        var code = status switch
        {
            400 => "Request", 401 => "Subject", 403 => "Operation",
            404 => "NotFound", 409 => "Conflict", _ => "Unavailable"
        };
        var correlationId = correlations.Get() ?? http.TraceIdentifier;
        log.LogWarning("Version grant denied {Actor} {Operation} {FileId} {VersionId} {GrantId} {DecisionId} {Code} {CorrelationId}",
            http.User.FindFirst(AbpClaimTypes.UserId)?.Value, http.Items[typeof(Permissions.IFileEntry)],
            http.Request.RouteValues["fileId"], http.Request.RouteValues["versionId"], http.Request.RouteValues["grantId"],
            http.Items[typeof(VersionGrantFilter)], code, correlationId);
        return new JsonResult(new { code, correlationId }) { StatusCode = status };
    }

    public void OnResultExecuting(ResultExecutingContext context)
    {
        // Authentication and model binding can short-circuit before the action filter runs.
        if (context.Result is IStatusCodeActionResult { StatusCode: int status } && status >= 400 &&
            context.Result is not JsonResult { Value: not Volo.Abp.Http.RemoteServiceErrorResponse })
            context.Result = Error(context.HttpContext, status);
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        var request = http.Request;
        var create = http.Items[typeof(Permissions.IFileEntry)] as string == "File.VersionGrant.Create";
        if (request.Query.Count != 0 || !create && http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
        {
            context.Result = Error(http, 400);
            return;
        }
        if (create)
        {
            try
            {
                if (!request.HasJsonContentType()) throw new JsonException();
                request.EnableBuffering();
                var value = await request.ReadFromJsonAsync<JsonElement>(http.RequestAborted);
                if (value.EnumerateObject().Count() != 4 || !value.GetProperty("roleId").TryGetGuid(out var role) ||
                    role == Guid.Empty || value.GetProperty("scope").GetString() is not ("global" or "organization") ||
                    value.GetProperty("purpose").GetString() is not ("preview" or "download" or "qa" or "index") ||
                    value.GetProperty("organizationId").ValueKind != JsonValueKind.Null &&
                    !value.GetProperty("organizationId").TryGetGuid(out _)) throw new JsonException();
                request.Body.Position = 0;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
            {
                context.Result = Error(http, 400);
                return;
            }
        }
        await next();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var ct = http.RequestAborted;
        var operation = VersionGrantRequest.Operation(((ControllerActionDescriptor)context.ActionDescriptor).MethodInfo.Name);
        var actor = http.User.FindFirst(AbpClaimTypes.UserId)?.Value;
        var revision = settings["File:Authorization:Revision"];
        var index = operation == "File.Eligibility.Index";
        var credential = settings[index ? "File:Authorization:VersionGrantMachine" : "File:Authorization:VersionGrantUser"];
        if (string.IsNullOrWhiteSpace(revision) || credential is not { Length: >= 32 })
        {
            context.Result = Error(http, 503);
            return;
        }
        var (status, api) = await OperationRoutes.MatchAsync(http.Request, contract, ct);
        if (status != 200 || api.GetProperty("operation").GetString() != operation || actor == null ||
            !AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var token) ||
            http.Request.Headers.TryGetValue("X-Nexus-Operation", out var header) && (header.Count != 1 || header[0] != operation))
        {
            context.Result = Error(http, 403);
            return;
        }
        if (context.ActionArguments.Values.OfType<Guid>().Contains(Guid.Empty))
        {
            context.Result = Error(http, 400);
            return;
        }
        var body = new Dictionary<string, object>
        {
            ["schemaVersion"] = "1.0", ["application"] = "File", ["stage"] = "service", ["mode"] = index ? "machine" : "user",
            ["api"] = operation, ["operation"] = operation, ["revision"] = revision,
            ["capabilities"] = new[] { "exactAssignment" }
        };
        if (context.ActionArguments.TryGetValue("input", out var value) && value is VersionGrantInput input)
        {
            if (input.OrganizationId == Guid.Empty || (input.Scope == "global") != (input.OrganizationId == null) ||
                input.Purpose == "index" && input.OrganizationId != null)
            {
                context.Result = Error(http, 400);
                return;
            }
            body["target"] = input;
            http.Items[typeof(VersionGrantInput)] = input;
        }
        try
        {
            using var client = clients.CreateClient("FileAuthorization");
            using var request = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/file-version-decisions");
            request.Headers.Authorization = new("Bearer", credential);
            request.Headers.Add("X-Nexus-Subject-Proof", token.Parameter);
            request.Content = JsonContent.Create(body);
            using var response = await client.SendAsync(request, ct);
            var result = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if ((int)response.StatusCode != 200)
            {
                var code = result.GetProperty("code").GetString();
                context.Result = Error(http, ((int)response.StatusCode, code) switch
                {
                    (401, "Subject") => 401, (403, "Operation" or "Subject") => 403, _ => 503
                });
                return;
            }
            Validate(result, actor, revision, api);
            http.Items[typeof(VersionGrantRequest)] = result;
            http.Items[typeof(VersionGrantFilter)] = result.GetProperty("decisionId").GetString();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or
            OperationCanceledException or KeyNotFoundException or FormatException)
        {
            context.Result = Error(http, 503);
            return;
        }
        var executed = await next();
        var failure = executed.Exception switch
        {
            VersionGrantFailure denied => denied.Status,
            Volo.Abp.Data.AbpDbConcurrencyException => 409,
            System.Data.Common.DbException or TimeoutException => 503,
            _ => 0
        };
        if (failure != 0)
        {
            executed.ExceptionHandled = true;
            executed.Result = Error(http, failure);
        }
    }

    private static void Validate(JsonElement decision, string actor, string revision, JsonElement api)
    {
        var operation = api.GetProperty("operation").GetString();
        var use = api.GetProperty("uses")[0];
        var index = operation == "File.Eligibility.Index";
        if (decision.EnumerateObject().Count() != 11 || decision.GetProperty("schemaVersion").GetString() != "1.0" ||
            decision.GetProperty("application").GetString() != "File" || decision.GetProperty("stage").GetString() != "service" ||
            decision.GetProperty("mode").GetString() != (index ? "machine" : "user") || decision.GetProperty("subjectId").GetGuid() != Guid.Parse(actor) ||
            decision.GetProperty("api").GetString() != operation || decision.GetProperty("operation").GetString() != operation ||
            decision.GetProperty("revision").GetString() != revision || string.IsNullOrWhiteSpace(decision.GetProperty("snapshot").GetString()) ||
            string.IsNullOrWhiteSpace(decision.GetProperty("decisionId").GetString()) ||
            decision.GetProperty("assignments").GetArrayLength() == 0) throw new JsonException();
        var ids = new HashSet<string>();
        foreach (var row in decision.GetProperty("assignments").EnumerateArray())
        {
            var hasHints = row.TryGetProperty("previewOperations", out var hints);
            var scoped = row.GetProperty("organizationId").ValueKind != JsonValueKind.Null;
            var source = row.GetProperty("source").GetString();
            if (row.EnumerateObject().Count() != (hasHints ? 12 : 11) ||
                (index ? scoped || source != "machine" : scoped ? source is not ("assignment" or "position") || row.GetProperty("organizationId").GetGuid() == Guid.Empty :
                    source != "global") || row.GetProperty("roleId").GetGuid() == Guid.Empty ||
                row.GetProperty("sourceId").GetString() is not { Length: > 0 } id || string.IsNullOrWhiteSpace(id) || !ids.Add(id) ||
                row.GetProperty("boundary").GetString() != (scoped ? "organization" : "global") ||
                row.GetProperty("feature").GetString() != api.GetProperty("linkedFeatures").GetString() ||
                row.GetProperty("resource").GetString() != "VersionGrant" ||
                row.GetProperty("action").GetString() != use.GetProperty("action").GetString() ||
                row.GetProperty("purpose").GetString() != use.GetProperty("purpose").GetString() ||
                row.GetProperty("mandatory").EnumerateObject().Count() != 1 ||
                row.GetProperty("mandatory").GetProperty("type").GetString() != "all" ||
                !JsonElement.DeepEquals(row.GetProperty("fields"), use.GetProperty("fieldCeiling")))
                throw new JsonException();
            if (hasHints)
            {
                var codes = hints.EnumerateArray().Select(h => h.GetString()).ToArray();
                if (operation != "File.VersionGrant.List" || codes.Distinct().Count() != codes.Length ||
                    codes.Any(c => c is not ("File.VersionGrant.Create" or "File.VersionGrant.Revoke"))) throw new JsonException();
            }
        }
    }
}
