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
    private static readonly JsonElement contract = LoadContract("File.VersionGrants");
    private static readonly JsonElement selection = LoadContract("File.Selection");
    private static readonly JsonElement management = LoadContract("File.FileGrants");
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

    private static JsonElement LoadContract(string name)
    {
        using var stream = typeof(VersionGrantFilter).Assembly.GetManifestResourceStream(name)!;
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
        var operation = http.Items[typeof(Permissions.IFileEntry)] as string;
        var whole = operation == "File.VersionGrant.GrantAll";
        var service = operation == "File.VersionGrant.GrantService";
        var inspect = operation == "File.VersionGrant.Remaining";
        var launch = operation == "File.Qa.Launch";
        var create = launch || service || inspect || whole || operation == "File.VersionGrant.Create";
        var cursor = operation is "File.Qa.Current" or "File.Qa.Versions" && request.Query.Count == 1 &&
            request.Query.Keys.Single() == "cursor" && request.Query["cursor"].Count == 1 &&
            request.Query["cursor"][0] is { Length: > 0 and <= 256 };
        if (request.Query.Count != 0 && !cursor || !create && http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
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
                var value = await request.ReadFromJsonAsync<JsonElement>(
                    new JsonSerializerOptions { AllowDuplicateProperties = false }, http.RequestAborted);
                if (launch)
                {
                    if (value.EnumerateObject().Count() != 2 || value.GetProperty("requestId").GetGuid() == Guid.Empty ||
                        value.GetProperty("items").GetArrayLength() == 0) throw new JsonException();
                    foreach (var item in value.GetProperty("items").EnumerateArray())
                    {
                        if (item.EnumerateObject().Count() != 3 || item.GetProperty("fileId").GetGuid() == Guid.Empty ||
                            item.GetProperty("versionId").GetGuid() == Guid.Empty ||
                            item.GetProperty("selection").GetString() is not ("current" or "fixed")) throw new JsonException();
                    }
                }
                else if (service)
                {
                    var fixedVersion = value.GetProperty("versionScope").GetString() == "fixed";
                    if (value.EnumerateObject().Count() != (fixedVersion ? 5 : 4) ||
                        value.GetProperty("roleId").GetGuid() == Guid.Empty || value.GetProperty("principal").GetString() is not ("online" or "worker") ||
                        value.GetProperty("purpose").GetString() != "qa" &&
                            !(value.GetProperty("principal").GetString() == "online" && value.GetProperty("purpose").GetString() is "preview" or "download") ||
                        (fixedVersion ? value.GetProperty("versionId").GetGuid() == Guid.Empty :
                            value.GetProperty("versionScope").GetString() != "wholeFile")) throw new JsonException();
                }
                else if (inspect)
                {
                    if (value.EnumerateObject().Count() != 2 ||
                        !value.GetProperty("userId").TryGetGuid(out var user) || user == Guid.Empty ||
                        value.GetProperty("purpose").GetString() is not ("preview" or "download" or "qa")) throw new JsonException();
                }
                else if (value.EnumerateObject().Count() != (whole ? 5 : 4) ||
                    whole && value.GetProperty("versionScope").GetString() != "wholeFile" || !value.GetProperty("roleId").TryGetGuid(out var role) ||
                    role == Guid.Empty || value.GetProperty("scope").GetString() is not ("global" or "organization") ||
                    value.GetProperty("purpose").GetString() is not ("preview" or "download" or "qa" or "index") ||
                    value.GetProperty("organizationId").ValueKind != JsonValueKind.Null &&
                    !value.GetProperty("organizationId").TryGetGuid(out _)) throw new JsonException();
                request.Body.Position = 0;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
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
        var choice = operation.StartsWith("File.Qa.", StringComparison.Ordinal);
        var site = choice || management.EnumerateArray().Any(a => a.GetProperty("operation").GetString() == operation);
        var credential = settings[choice ? "File:Authorization:Selection" : site ? "File:Authorization:FileQaSite" : index ? "File:Authorization:VersionGrantMachine" : "File:Authorization:VersionGrantUser"];
        if (string.IsNullOrWhiteSpace(revision) || credential is not { Length: >= 32 })
        {
            context.Result = Error(http, 503);
            return;
        }
        var (status, api) = await OperationRoutes.MatchAsync(http.Request, choice ? selection : site ? management : contract, ct);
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
        if (site)
            body = new Dictionary<string, object>
            {
                ["schemaVersion"] = "1.0", ["stage"] = "service", ["mode"] = "user",
                ["entry"] = new { application = "File", api = operation, operation, revision },
                ["capabilities"] = new[] { "fileQaAssignment" }
            };
        if (context.ActionArguments.TryGetValue("input", out var raw) && raw is ServiceGrantInput serviceGrant)
        {
            body["target"] = new
            {
                serviceGrant.RoleId, organizationId = (Guid?)null, scope = "global", serviceGrant.Purpose, serviceGrant.Principal
            };
            http.Items[typeof(VersionGrantInput)] = serviceGrant;
        }
        if (context.ActionArguments.TryGetValue("input", out var value) && value is VersionGrantInput input)
        {
            if (input.OrganizationId == Guid.Empty || (input.Scope == "global") != (input.OrganizationId == null) ||
                input.Purpose == "index" && input.OrganizationId != null)
            {
                context.Result = Error(http, 400);
                return;
            }
            body["target"] = site ? new
            {
                input.RoleId, input.OrganizationId, input.Scope, input.Purpose,
                principal = input.Purpose == "index" ? "index" : "user"
            } : input;
            http.Items[typeof(VersionGrantInput)] = input;
        }
        else if (value is InspectGrantInput inspect)
        {
            body["inspect"] = inspect;
            http.Items[typeof(VersionGrantInput)] = inspect;
        }
        if (choice) http.Items[typeof(VersionGrantInput)] = value is FileSelectionInput ? value : context.ActionArguments.TryGetValue("cursor", out var cursor) ? cursor : null;
        try
        {
            using var client = clients.CreateClient("FileAuthorization");
            using var request = new HttpRequestMessage(HttpMethod.Post, site
                ? "/authorization/v1/file-qa-decisions" : "/authorization/v1/file-version-decisions");
            request.Headers.Authorization = new("Bearer", credential);
            request.Headers.Add("X-Nexus-Subject-Proof", token.Parameter);
            request.Content = JsonContent.Create(body);
            using var response = await client.SendAsync(request, ct);
            var result = await response.Content.ReadFromJsonAsync<JsonElement>(new JsonSerializerOptions { AllowDuplicateProperties = false }, ct);
            if ((int)response.StatusCode != 200)
            {
                var code = result.GetProperty("code").GetString();
                context.Result = Error(http, ((int)response.StatusCode, code) switch
                {
                    (401, "Subject") => 401, (403, "Operation" or "Subject") => 403, _ => 503
                });
                return;
            }
            if (site) ValidateSite(result, actor, api, body);
            else Validate(result, actor, revision, api);
            if (choice)
            {
                const string qa = "File.Eligibility.Qa";
                using var check = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/file-version-decisions");
                check.Headers.Authorization = new("Bearer", settings["File:Authorization:VersionGrantUser"]);
                check.Headers.Add("X-Nexus-Subject-Proof", token.Parameter);
                check.Content = JsonContent.Create(new
                {
                    schemaVersion = "1.0", stage = "service", application = "File", mode = "user", revision,
                    api = qa, operation = qa, capabilities = new[] { "exactAssignment" }
                });
                using var eligibility = await client.SendAsync(check, ct);
                if (!eligibility.IsSuccessStatusCode)
                {
                    context.Result = Error(http, (int)eligibility.StatusCode == 403 ? 403 : 503);
                    return;
                }
                var verified = await eligibility.Content.ReadFromJsonAsync<JsonElement>(
                    new JsonSerializerOptions { AllowDuplicateProperties = false }, ct);
                Validate(verified, actor, revision, contract.EnumerateArray().Single(a => a.GetProperty("operation").GetString() == qa));
                http.Items[typeof(FileChoicesDto)] = verified;
            }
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

    private static void ValidateSite(JsonElement decision, string actor, JsonElement api, Dictionary<string, object> body)
    {
        var subject = decision.GetProperty("subject");
        var options = JsonSerializerOptions.Web;
        bool Echo(string key) => JsonElement.DeepEquals(decision.GetProperty(key), JsonSerializer.SerializeToElement(body[key], options));
        var inspect = body.ContainsKey("inspect");
        if (decision.EnumerateObject().Count() != (inspect ? 9 : body.ContainsKey("target") ? 8 : 7) ||
            inspect && !Echo("inspect") ||
            decision.GetProperty("schemaVersion").GetString() != "1.0" || decision.GetProperty("mode").GetString() != "user" ||
            decision.GetProperty("stage").GetString() != "service" || !Echo("entry") ||
            body.ContainsKey("target") && !Echo("target") ||
            subject.EnumerateObject().Count() != 3 || subject.GetProperty("kind").GetString() != "user" ||
            subject.GetProperty("subjectId").GetGuid() != Guid.Parse(actor) ||
            string.IsNullOrWhiteSpace(decision.GetProperty("decisionId").GetString()) ||
            string.IsNullOrWhiteSpace(decision.GetProperty("snapshot").GetString()) ||
            subject.GetProperty("assignments").GetArrayLength() == 0) throw new JsonException();
        var ids = new HashSet<string>();
        ValidateRows(subject.GetProperty("assignments"), api, false, ids);
        if (inspect)
        {
            var eligibility = decision.GetProperty("inspect").GetProperty("purpose").GetString() switch
            {
                "qa" => "File.Eligibility.Qa",
                "download" => "File.Eligibility.Download",
                "preview" => "File.Eligibility.Preview",
                _ => throw new JsonException()
            };
            var expected = contract.EnumerateArray().Single(a => a.GetProperty("operation").GetString() == eligibility);
            ValidateRows(decision.GetProperty("inspectedAssignments"), expected, false, ids);
        }
    }

    private static void Validate(JsonElement decision, string actor, string revision, JsonElement api)
    {
        var operation = api.GetProperty("operation").GetString();
        var index = operation == "File.Eligibility.Index";
        if (decision.EnumerateObject().Count() != 11 || decision.GetProperty("schemaVersion").GetString() != "1.0" ||
            decision.GetProperty("application").GetString() != "File" || decision.GetProperty("stage").GetString() != "service" ||
            decision.GetProperty("mode").GetString() != (index ? "machine" : "user") || decision.GetProperty("subjectId").GetGuid() != Guid.Parse(actor) ||
            decision.GetProperty("api").GetString() != operation || decision.GetProperty("operation").GetString() != operation ||
            decision.GetProperty("revision").GetString() != revision || string.IsNullOrWhiteSpace(decision.GetProperty("snapshot").GetString()) ||
            string.IsNullOrWhiteSpace(decision.GetProperty("decisionId").GetString()) ||
            decision.GetProperty("assignments").GetArrayLength() == 0) throw new JsonException();
        ValidateRows(decision.GetProperty("assignments"), api, index, new HashSet<string>());
    }

    private static void ValidateRows(JsonElement rows, JsonElement api, bool index, HashSet<string> ids)
    {
        var use = api.GetProperty("uses")[0];
        foreach (var row in rows.EnumerateArray())
        {
            var hasHints = row.TryGetProperty("previewOperations", out var hints);
            var scoped = row.GetProperty("organizationId").ValueKind != JsonValueKind.Null;
            var source = row.GetProperty("source").GetString();
            if (!hasHints && api.GetProperty("operation").GetString() is "File.Qa.Current" or "File.Qa.Versions" ||
                row.EnumerateObject().Count() != (hasHints ? 12 : 11) ||
                (index ? scoped || source != "machine" : scoped ? source is not ("assignment" or "position") || row.GetProperty("organizationId").GetGuid() == Guid.Empty :
                    source != "global") || row.GetProperty("roleId").GetGuid() == Guid.Empty ||
                row.GetProperty("sourceId").GetString() is not { Length: > 0 } id || string.IsNullOrWhiteSpace(id) || !ids.Add(id) ||
                row.GetProperty("boundary").GetString() != (scoped ? "organization" : "global") ||
                row.GetProperty("feature").GetString() != api.GetProperty("linkedFeatures").GetString() ||
                row.GetProperty("resource").GetString() != use.GetProperty("resource").GetString() ||
                row.GetProperty("action").GetString() != use.GetProperty("action").GetString() ||
                row.GetProperty("purpose").GetString() != use.GetProperty("purpose").GetString() ||
                row.GetProperty("mandatory").EnumerateObject().Count() != 1 ||
                row.GetProperty("mandatory").GetProperty("type").GetString() != "all" ||
                !JsonElement.DeepEquals(row.GetProperty("fields"), use.GetProperty("fieldCeiling")))
                throw new JsonException();
            if (hasHints)
            {
                var codes = hints.EnumerateArray().Select(h => h.GetString()).ToArray();
                if (!use.TryGetProperty("previewOperations", out var defined) || codes.Distinct().Count() != codes.Length ||
                    codes.Any(c => !defined.EnumerateArray().Any(d => d.GetString() == c))) throw new JsonException();
            }
        }
    }
}
