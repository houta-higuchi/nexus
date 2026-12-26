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
    private readonly FileQaDelegatedDecision delegated;
    private readonly FileQaMachineDecision index;
    private readonly AdminSession session;
    private readonly IFileVersionPolicy policy;
    private readonly IUnitOfWorkManager units;
    private readonly ICorrelationIdProvider correlations;
    private readonly IConfiguration settings;

    public FileQaDecision(FileQaDelegatedDecision delegated, AdminSession session, IFileVersionPolicy policy, IUnitOfWorkManager units,
        ICorrelationIdProvider correlations, IConfiguration settings, FileQaMachineDecision index)
    {
        this.delegated = delegated;
        this.index = index;
        this.session = session;
        this.policy = policy;
        this.units = units;
        this.correlations = correlations;
        this.settings = settings;
    }

    public async Task<IResult> DecideAsync(HttpContext http, IConfigurationSection? executor)
    {
        IResult Error(int status, string code) => Results.Json(new
        {
            code, correlationId = correlations.Get() ?? http.TraceIdentifier
        }, statusCode: status);

        var request = http.Request;
        if (executor == null || request.Headers.Authorization.Count != 1) return Error(401, "Caller");
        var taskData = executor["FileQaProfile"] == "taskData";
        if (executor["FileQaProfile"] == null || executor["Stage"] != (taskData ? "task" : "service") ||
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
                body.GetProperty("schemaVersion").GetString() != "1.0" || body.GetProperty("stage").GetString() != executor["Stage"] ||
                body.GetProperty("capabilities").GetArrayLength() != 1 ||
                body.GetProperty("capabilities")[0].GetString() != "fileQaAssignment") return Error(400, "Request");
            if (entry.GetProperty("application").GetString() != executor["Application"]) return Error(403, "Operation");

            if (executor["FileQaProfile"] == "target") return await delegated.DecideAsync(http, executor, body);
            if (taskData) return await index.TaskAsync(http, executor, body);
            if (executor["FileQaProfile"] == "machine")
                return await index.DecideAsync(http, executor, body);
            if (executor["FileQaProfile"] != "site" || executor["Application"] != "File" || executor["ClientId"] != null ||
                body.GetProperty("mode").GetString() != "user" || request.Headers.ContainsKey("X-Nexus-Upstream-Proof") ||
                request.Headers.ContainsKey("X-Nexus-Task-Id") || request.Headers.ContainsKey("X-Nexus-Task-Proof") ||
                request.Headers.ContainsKey("X-Nexus-Delegation-Proof") ||
                !executor.GetSection("Operations").GetChildren().Any(x => x.Value == api) ||
                api is not ("File.VersionGrant.GrantService" or "File.VersionGrant.RevokeService" or "File.VersionGrant.GrantAll" or "File.VersionGrant.RevokeAll" or "File.VersionGrant.Sources" or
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
