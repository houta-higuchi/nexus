using System.Data;
using System.Data.Common;
using System.Text.Json;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class FileQaDecision
{
    private readonly IFileQaDelegationPolicy assistant;
    private readonly FileQaDelegatedDecision delegated;
    private readonly FileQaMachineDecision index;
    private readonly AdminSession session;
    private readonly IFileVersionPolicy policy;
    private readonly IUnitOfWorkManager units;
    private readonly ICorrelationIdProvider correlations;
    private readonly IConfiguration settings;

    public FileQaDecision(IFileQaDelegationPolicy assistant, FileQaDelegatedDecision delegated, AdminSession session, IFileVersionPolicy policy, IUnitOfWorkManager units,
        ICorrelationIdProvider correlations, IConfiguration settings, FileQaMachineDecision index)
    {
        this.assistant = assistant;
        this.delegated = delegated;
        this.index = index;
        this.session = session;
        this.policy = policy;
        this.units = units;
        this.correlations = correlations;
        this.settings = settings;
    }

    internal async Task<IResult> AssistantAsync(HttpContext http, IConfigurationSection executor, JsonElement body, bool gateway, string group = "FileQa")
    {
        IResult Fail(int status, string code) =>
            Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);
        var proof = http.Request.Headers["X-Nexus-Subject-Proof"];
        var stage = gateway ? "gateway" : "service";
        var ct = http.RequestAborted;
        try
        {
            var input = gateway ? body : body.GetProperty("entry");
            var api = input.GetProperty("api").GetString();
            var revision = input.GetProperty("revision").GetString();
            if (executor["Application"] != "Assistant" || executor["Stage"] != stage ||
                (gateway ? executor["UserHttp"] != "true" || executor["FileQaProfile"] != null :
                    executor[group + "Profile"] != "site" ||
                    !executor.GetSection("Operations").GetChildren().Any(a => a.Value == api)) ||
                executor["ClientId"] != null || executor["TaskApi"] != null || executor["Delegation"] != null ||
                http.Request.Headers.Keys.Any(h => h.StartsWith("X-Nexus-Task-", StringComparison.OrdinalIgnoreCase)) ||
                http.Request.Headers.ContainsKey("X-Nexus-Upstream-Proof") ||
                http.Request.Headers.ContainsKey("X-Nexus-Delegation-Proof") ||
                proof.Count != 1 || body.GetProperty("mode").GetString() != "user" || api != input.GetProperty("operation").GetString() ||
                body.EnumerateObject().Count() != (gateway ? 8 : 5) ||
                (group != "FileQa" ? !SiteOperation(group, api, gateway) : api is not ("FileQa.Redeem" or "FileQa.Read" or "FileQa.Delete" or
                    "FileQa.Search" or "FileQa.Latest" or "FileQa.Ask" or "FileQa.Regenerate" or "FileQa.Reanalyze" or "FileQa.RunRead" or "FileQa.Events" or "FileQa.Evidence" or "FileQa.Preview" or "FileQa.Download" or "FileQa.Steer" or "FileQa.Cancel" or "FileQa.Tasks" or "FileQa.Ack") &&
                (gateway || api is not ("FileQa.Parse" or "FileQa.Retrieve" or "FileQa.Expand" or "FileQa.Tool" or "FileQa.Model" or "FileQa.Publish" or "FileQa.Meter"))))
                return Fail(403, "Operation");
            var status = await session.AuthenticateAsync(http, "Bearer " + proof[0], "Assistant");
            if (status != 200) return status == 503 ? Fail(503, "Unavailable") : Fail(401, "Subject");
            var actor = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
            var decisionId = Guid.NewGuid().ToString("N");
            var entry = JsonSerializer.SerializeToElement(new { application = "Assistant", api, operation = api, revision });
            using var unit = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead });
            var allowed = await assistant.SiteAsync(actor, entry, decisionId, executor.Key, stage, ct);
            await unit.CompleteAsync(ct);
            if (allowed is not { } result) return Fail(403, "Operation");
            var snapshot = result.Snapshot;
            if (gateway) return Results.Ok(new
            {
                schemaVersion = "1.0", stage, api, operation = api, revision, decisionId, snapshot, plans = Array.Empty<object>()
            });
            return Results.Ok(new
            {
                schemaVersion = "1.0", stage, entry, mode = "user", decisionId, snapshot,
                subject = new { kind = "user", subjectId = actor, assignments = result.Rows }
            });
        }
        catch (BusinessException ex) when (ex.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return group == "FileQa" ? Fail(409, "Revision") : Fail(503, "Unavailable");
        }
        catch (Exception ex) when (ex is DbException or HttpRequestException or JsonException or TimeoutException
            or OperationCanceledException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Fail(503, "Unavailable");
        }
    }

    private static bool SiteOperation(string group, string? api, bool gateway) => group switch
    {
        "Attachment" => api is "Attachment.Upload" or "Attachment.Reuse" or "Attachment.Ask" or "Attachment.History" or
            "Attachment.Result" or "Attachment.Replay" or "Attachment.Cancel" or "Attachment.Preview" or "Attachment.Download" ||
            !gateway && api is "Attachment.Parse" or "Attachment.Retrieve" or "Attachment.Rerank" or
                "Attachment.Model" or "Attachment.Publish" or "Attachment.Meter",
        "Statistics" => api == "Statistics.Temperature" ||
            !gateway && api is "Statistics.Compute" or "Statistics.Resolve" or "Statistics.Deliver",
        _ => false
    };

    public async Task<IResult> DecideAsync(HttpContext http, IConfigurationSection? executor, string group = "FileQa")
    {
        IResult Error(int status, string code) => Results.Json(new
        {
            code, correlationId = correlations.Get() ?? http.TraceIdentifier
        }, statusCode: status);

        var request = http.Request;
        if (executor == null || request.Headers.Authorization.Count != 1) return Error(401, "Caller");
        var profile = executor[group + "Profile"];
        var taskData = profile == "taskData";
        if (group != "FileQa")
        {
            if (!request.IsHttps) return Error(401, "Caller");
            if (request.Headers.ContainsKey("Cookie") || request.QueryString.HasValue ||
                request.Headers.Keys.Any(h => h.StartsWith("X-Nexus-", StringComparison.OrdinalIgnoreCase) &&
                    !h.Equals("X-Nexus-Subject-Proof", StringComparison.OrdinalIgnoreCase) &&
                    !(profile == "target" && h.Equals("X-Nexus-Upstream-Proof", StringComparison.OrdinalIgnoreCase))))
                return Error(400, "Request");
            if (executor.GetChildren().Any(s => s.Key != group + "Profile" && s.Key is not ("Application" or "Stage" or "Sha256") &&
                !(profile is "site" or "taskData" or "machine" && s.Key == "Operations") &&
                !(profile == "machine" && s.Key == "ClientId") &&
                !(taskData && s.Key is "Worker" or "Admission"))) return Error(403, "Operation");
        }
        if (profile == null || executor["Stage"] != (taskData ? "task" : "service") ||
            executor["VersionGrants"] != null || executor["UserHttp"] != null || executor["ReadApi"] != null ||
            executor["TaskApi"] != null || executor["Delegation"] != null) return Error(403, "Operation");
        var proof = request.Headers["X-Nexus-Subject-Proof"];
        if (proof.Count != 1 || string.IsNullOrWhiteSpace(proof[0])) return Error(401, "Subject");
        var ct = http.RequestAborted;
        if (request.Query.Count != 0 || !request.HasJsonContentType()) return Error(400, "Request");
        JsonElement body, entry;
        JsonElement? target = null, inspect = null;
        string api, revision;
        try
        {
            body = await request.ReadFromJsonAsync<JsonElement>(new JsonSerializerOptions { AllowDuplicateProperties = false }, ct);
            entry = body.GetProperty("entry");
            api = entry.GetProperty("api").GetString()!;
            revision = entry.GetProperty("revision").GetString()!;
            if (entry.EnumerateObject().Count() != 4 || string.IsNullOrWhiteSpace(api) ||
                string.IsNullOrWhiteSpace(revision) || entry.GetProperty("operation").GetString() != api ||
                body.GetProperty("schemaVersion").GetString() != "1.0" || body.GetProperty("stage").GetString() != executor["Stage"])
                return Error(400, "Request");
            if (body.GetProperty("capabilities").GetArrayLength() != 1 ||
                body.GetProperty("capabilities")[0].GetString() != AssistantScopeCall.Capability(group))
                return group == "FileQa" ? Error(400, "Request") : Error(503, "Unavailable");
            if (entry.GetProperty("application").GetString() != executor["Application"]) return Error(403, "Operation");

            if (group != "FileQa")
            {
                if (body.EnumerateObject().Count() != (profile == "target" || taskData ? 6 : 5)) return Error(400, "Request");
                if (profile == "target") return await delegated.EvaluateAsync(http, executor, false, body, group);
                if (profile == "site" && executor["Application"] == "Assistant")
                    return await AssistantAsync(http, executor, body, false, group);
                if (group == "Attachment" && profile == "machine" && api == "Attachment.VerifyTask")
                    return await index.DecideAsync(http, executor, body);
                if (group == "Attachment" && taskData && body.GetProperty("mode").GetString() == "onBehalfTask")
                    return await delegated.TaskDataAsync(http, executor, body, group);
                return Error(403, "Operation");
            }
            if (executor["FileQaProfile"] == "target") return await delegated.DecideAsync(http, executor, body);
            if (taskData && body.GetProperty("mode").GetString() == "onBehalfTask")
                return await delegated.TaskDataAsync(http, executor, body);
            if (taskData) return await index.TaskAsync(http, executor, body);
            if (executor["FileQaProfile"] == "machine")
                return await index.DecideAsync(http, executor, body);
            if (executor["Application"] == "Assistant") return await AssistantAsync(http, executor, body, false);
            if (executor["FileQaProfile"] != "site" || executor["Application"] != "File" || executor["ClientId"] != null ||
                body.GetProperty("mode").GetString() != "user" || request.Headers.ContainsKey("X-Nexus-Upstream-Proof") ||
                request.Headers.ContainsKey("X-Nexus-Task-Id") || request.Headers.ContainsKey("X-Nexus-Task-Proof") ||
                request.Headers.ContainsKey("X-Nexus-Delegation-Proof") ||
                !executor.GetSection("Operations").GetChildren().Any(x => x.Value == api) ||
                executor.GetSection("Operations").GetChildren().Any(x =>
                    api.StartsWith("File.Qa.", StringComparison.Ordinal) != (x.Value?.StartsWith("File.Qa.", StringComparison.Ordinal) == true)) ||
                api is not ("File.Qa.Current" or "File.Qa.Versions" or "File.Qa.Launch" or
                    "File.VersionGrant.GrantService" or "File.VersionGrant.RevokeService" or "File.VersionGrant.GrantAll" or "File.VersionGrant.RevokeAll" or "File.VersionGrant.Sources" or
                    "File.VersionGrant.Remaining"))
                return Error(403, "Operation");
            if (api is "File.VersionGrant.GrantAll" or "File.VersionGrant.GrantService")
            {
                target = body.GetProperty("target");
                var value = target.Value;
                var purpose = value.GetProperty("purpose").GetString();
                var organization = value.GetProperty("organizationId").Deserialize<Guid?>();
                if (value.EnumerateObject().Count() != 5 || value.GetProperty("roleId").GetGuid() == Guid.Empty ||
                    organization == Guid.Empty || value.GetProperty("scope").GetString() != (organization.HasValue ? "organization" : "global") ||
                    purpose is not ("preview" or "download" or "qa" or "index") ||
                    (api == "File.VersionGrant.GrantService"
                        ? value.GetProperty("principal").GetString() is not ("online" or "worker")
                        : value.GetProperty("principal").GetString() != (purpose == "index" ? "index" : "user")))
                    return Error(400, "Request");
            }
            if (api == "File.VersionGrant.Remaining")
            {
                inspect = body.GetProperty("inspect");
                if (inspect.Value.EnumerateObject().Count() != 2 ||
                    inspect.Value.GetProperty("userId").GetGuid() == Guid.Empty ||
                    inspect.Value.GetProperty("purpose").GetString() is not ("qa" or "preview" or "download"))
                    return Error(400, "Request");
            }
            if (body.EnumerateObject().Count() != (target.HasValue || inspect.HasValue ? 6 : 5)) return Error(400, "Request");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Error(400, "Request");
        }
        try
        {
            var status = await session.AuthenticateAsync(http, "Bearer " + proof[0], "File");
            if (status != 200) return status == 503 ? Error(503, "Unavailable") : Error(401, "Subject");
            var actor = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
            var decisionId = Guid.NewGuid().ToString("N");
            var clientId = target?.GetProperty("purpose").GetString() == "index"
                ? settings.GetSection("Authorization:MachineExecutors").GetChildren()
                    .SingleOrDefault(s => s["Application"] == "File" && s["Stage"] == "service" &&
                        s["VersionGrants"] == "machine" && s["Sha256"] is { Length: 64 })?["ClientId"]
                : null;
            using var unit = units.Begin(new AbpUnitOfWorkOptions
            {
                IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
            });
            var result = await policy.EvaluateAsync(actor, api, revision, decisionId, executor.Key, false, target, clientId, ct, site: true, inspect: inspect);
            await unit.CompleteAsync(ct);
            if (result is not { } decision) return Error(403, "Operation");
            var response = new Dictionary<string, object>
            {
                ["schemaVersion"] = "1.0", ["stage"] = "service", ["mode"] = "user", ["entry"] = entry,
                ["decisionId"] = decisionId, ["snapshot"] = decision.Snapshot,
                ["subject"] = new { subjectId = actor, kind = "user", assignments = decision.Assignments }
            };
            if (target.HasValue) response["target"] = target.Value;
            if (inspect.HasValue)
            {
                response["inspect"] = inspect.Value;
                response["inspectedAssignments"] = decision.Inspected;
            }
            return Results.Ok(response);
        }
        catch (BusinessException ex) when (ex.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return Error(409, "Revision");
        }
        catch (Exception ex) when (ex is DbException or HttpRequestException or JsonException or TimeoutException
            or OperationCanceledException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Error(503, "Unavailable");
        }
    }
}
