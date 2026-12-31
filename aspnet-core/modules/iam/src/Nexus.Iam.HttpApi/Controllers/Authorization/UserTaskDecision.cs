using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class UserTaskDecision
{
    private readonly AdminSession session;
    private readonly IUserTaskPolicy policy;
    private readonly IUnitOfWorkManager units;
    private readonly IDataProtectionProvider keys;
    private readonly ICorrelationIdProvider correlations;

    public UserTaskDecision(AdminSession session, IUserTaskPolicy policy, IUnitOfWorkManager units,
        IDataProtectionProvider keys, ICorrelationIdProvider correlations)
    {
        this.session = session;
        this.policy = policy;
        this.units = units;
        this.keys = keys;
        this.correlations = correlations;
    }

    internal static IDataProtector Relation(IDataProtectionProvider keys, string source, string worker, string application,
        string api, string operation, Guid id) =>
        keys.CreateProtector("Nexus.Iam.UserTask.v1", source, worker, application, api, operation, id.ToString("D"));

    public async Task<IResult> DecideHttpAsync(HttpContext http, string caller, TaskDecisionContext request)
    {
        var proof = http.Request.Headers["X-Nexus-Subject-Proof"];
        var status = proof.Count == 1 && !string.IsNullOrWhiteSpace(proof[0])
            ? await session.AuthenticateAsync(http, "Bearer " + proof[0], request.Application) : 401;
        if (status != 200)
            return Results.Json(new { code = "Subject", correlationId = correlations.Get() ?? http.TraceIdentifier },
                statusCode: status);
        var actor = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
        return await EvaluateAsync(http, actor, null, caller, "", request, null);
    }

    public async Task<IResult> DecideAsync(HttpContext http, IConfigurationSection executor, TaskDecisionContext request,
        string mode)
    {
        IResult Failure(int status, string code) =>
            Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);

        var submit = request.Stage == "service";
        var source = submit ? executor.Key : executor["Source"];
        var worker = submit ? executor["Worker"] : executor.Key;
        if (executor["TaskApi"] != request.Api || string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(worker)
            || request.Stage is not ("service" or "task") || mode != (submit ? "user" : "onBehalfTask"))
            return Failure(403, "Operation");
        var proof = http.Request.Headers["X-Nexus-Subject-Proof"];
        if (proof.Count != 1 || string.IsNullOrWhiteSpace(proof[0]) ||
            !Guid.TryParseExact(http.Request.Headers["X-Nexus-Task-Id"], "D", out var id) || id == Guid.Empty)
            return Failure(401, "Subject");

        var protector = Relation(keys, source, worker, request.Application, request.Api, request.Operation, id);
        Guid actor;
        if (submit)
        {
            var status = await session.AuthenticateAsync(http, "Bearer " + proof[0], request.Application);
            if (status != 200) return Failure(status, "Subject");
            actor = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
        }
        else
        {
            try
            {
                if (!Guid.TryParseExact(protector.Unprotect(proof[0]!), "D", out actor) || actor == Guid.Empty)
                    return Failure(401, "Subject");
            }
            catch (CryptographicException)
            {
                return Failure(401, "Subject");
            }
        }
        return await EvaluateAsync(http, actor, id, source, worker, request,
            submit ? protector : null);
    }

    private async Task<IResult> EvaluateAsync(HttpContext http, Guid actor, Guid? taskId, string source, string worker,
        TaskDecisionContext request, IDataProtector? submit)
    {
        IResult Failure(int status, string code) =>
            Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);

        var ct = http.RequestAborted;
        var decisionId = Guid.NewGuid().ToString("N");
        try
        {
            using var unit = units.Begin(new AbpUnitOfWorkOptions
            {
                IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
            });
            var snapshot = await policy.EvaluateAsync(actor, taskId, source, worker, request.Application, request.Api, request.Operation, request.Stage,
                request.Revision, decisionId, ct);
            await unit.CompleteAsync(ct);
            if (snapshot == null) return Failure(403, "Operation");
            if (taskId is Guid id)
            {
                if (submit != null) http.Response.Headers["X-Nexus-Task-Proof"] = submit.Protect(actor.ToString("D"));
                http.Response.Headers["X-Nexus-Task-Actor"] = actor.ToString("D");
                http.Response.Headers["X-Nexus-Task-Id"] = id.ToString("D");
            }
            return Results.Ok(new
            {
                schemaVersion = "1.0", decisionId, revision = request.Revision, snapshot, stage = request.Stage,
                api = request.Api, operation = request.Operation, plans = Array.Empty<object>()
            });
        }
        catch (BusinessException e) when (e.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return Failure(409, "Revision");
        }
        catch (Exception e) when (e is DbException or TimeoutException or CryptographicException or JsonException
            or KeyNotFoundException or InvalidOperationException)
        {
            return Failure(503, "Unavailable");
        }
    }
}
