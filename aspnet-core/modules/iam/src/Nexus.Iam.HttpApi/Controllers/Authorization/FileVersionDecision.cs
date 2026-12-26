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

internal sealed class FileVersionDecision
{
    private readonly AdminSession session;
    private readonly IFileVersionPolicy policy;
    private readonly IUnitOfWorkManager units;
    private readonly ICorrelationIdProvider correlations;

    public FileVersionDecision(AdminSession session, IFileVersionPolicy policy, IUnitOfWorkManager units,
        ICorrelationIdProvider correlations)
    {
        this.session = session;
        this.policy = policy;
        this.units = units;
        this.correlations = correlations;
    }

    public async Task<IResult> DecideAsync(HttpContext http, IConfigurationSection? executor)
    {
        IResult Error(int status, string code) => Results.Json(new
        {
            code, correlationId = correlations.Get() ?? http.TraceIdentifier
        }, statusCode: status);

        if (executor == null) return Error(401, "Caller");
        if (executor["Application"] != "File" || executor["Stage"] != "service" ||
            executor["VersionGrants"] != "user" || executor["ClientId"] != null ||
            executor["UserHttp"] != null || executor["TaskApi"] != null || executor["Delegation"] != null ||
            executor["ReadApi"] != null) return Error(403, "Operation");
        var proof = http.Request.Headers["X-Nexus-Subject-Proof"];
        if (proof.Count != 1 || string.IsNullOrWhiteSpace(proof[0])) return Error(401, "Subject");
        var ct = http.RequestAborted;
        if (!http.Request.HasJsonContentType()) return Error(400, "Request");
        string revision, api;
        try
        {
            var body = await http.Request.ReadFromJsonAsync<JsonElement>(ct);
            api = body.GetProperty("api").GetString()!;
            revision = body.GetProperty("revision").GetString()!;
            if (body.EnumerateObject().Count() != 8 || string.IsNullOrWhiteSpace(api) ||
                string.IsNullOrWhiteSpace(revision) || body.GetProperty("schemaVersion").GetString() != "1.0" ||
                body.GetProperty("application").GetString() != "File" || body.GetProperty("stage").GetString() != "service" ||
                body.GetProperty("mode").GetString() != "user" || body.GetProperty("operation").GetString() != api ||
                body.GetProperty("capabilities").GetArrayLength() != 1 ||
                body.GetProperty("capabilities")[0].GetString() != "exactAssignment")
                return Error(400, "Request");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Error(400, "Request");
        }

        try
        {
            var status = await session.AuthenticateAsync(http, "Bearer " + proof[0], "File");
            if (status != 200) return Error(status, status == 503 ? "Unavailable" : "Subject");
            var subjectId = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
            var decisionId = Guid.NewGuid().ToString("N");
            using var unit = units.Begin(new AbpUnitOfWorkOptions
            {
                IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
            });
            var result = await policy.EvaluateAsync(subjectId, api, revision, decisionId, executor.Key, ct);
            await unit.CompleteAsync(ct);
            if (result is not { } allowed) return Error(403, "Operation");
            return Results.Ok(new
            {
                schemaVersion = "1.0", application = "File", stage = "service", mode = "user", api, operation = api,
                subjectId, revision, decisionId, snapshot = allowed.Snapshot, assignments = allowed.Assignments
            });
        }
        catch (BusinessException ex) when (ex.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return Error(409, "Revision");
        }
        catch (Exception ex) when (ex is DbException or HttpRequestException or JsonException or TimeoutException
            or OperationCanceledException or InvalidOperationException or KeyNotFoundException)
        {
            return Error(503, "Unavailable");
        }
    }
}
