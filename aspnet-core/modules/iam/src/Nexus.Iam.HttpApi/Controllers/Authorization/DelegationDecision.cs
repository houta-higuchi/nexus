using System.Data;
using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Nexus.Iam.Authorization;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class DelegationDecision
{
    private readonly AdminSession session;
    private readonly IDelegationPolicy policy;
    private readonly IUnitOfWorkManager units;
    private readonly IDataProtectionProvider keys;
    private readonly IConfiguration configuration;
    private readonly ICorrelationIdProvider correlations;

    public DelegationDecision(AdminSession session, IDelegationPolicy policy, IUnitOfWorkManager units,
        IDataProtectionProvider keys, IConfiguration configuration, ICorrelationIdProvider correlations)
    {
        this.session = session;
        this.policy = policy;
        this.units = units;
        this.keys = keys;
        this.configuration = configuration;
        this.correlations = correlations;
    }

    public async Task<IResult> DecideAsync(HttpContext http, IConfigurationSection executor, Guid machine,
        string clientId, string application, string api, string operation, string revision)
    {
        IResult Failure(int status, string code) =>
            Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);

        var binding = configuration.GetSection("Authorization:Delegations:" + executor["Delegation"]);
        var source = binding["Source"];
        var target = binding["Target"];
        var issue = executor.Key == source;
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(target) || source == target ||
            !issue && executor.Key != target || binding["ClientId"] != clientId ||
            binding["Api"] != api || binding["Operation"] != operation ||
            binding["SourceApplication"] is not { Length: > 0 } origin ||
            binding["SourceApi"] is not { Length: > 0 } sourceApi ||
            binding["SourceOperation"] is not { Length: > 0 } sourceOperation ||
            binding["SourceRevision"] is not { Length: > 0 } sourceRevision ||
            binding["Resource"] is not { Length: > 0 } resource || binding["Purpose"] is not { Length: > 0 } purpose)
            return Failure(403, "Operation");
        // A previously issued proof cannot outlive either executor's delegation registration.
        var peer = configuration.GetSection("Authorization:MachineExecutors:" + (issue ? target : source));
        if (peer["Delegation"] != binding.Key || peer["Stage"] != "service" ||
            peer["Application"] != application || peer["TaskApi"] != null ||
            peer["Sha256"] is not { Length: 64 } hash || !hash.All(Uri.IsHexDigit))
            return Failure(403, "Operation");
        var proof = http.Request.Headers["X-Nexus-Upstream-Proof"];
        if (proof.Count != 1 || string.IsNullOrWhiteSpace(proof[0]) ||
            !Guid.TryParseExact(http.Request.Headers["X-Nexus-Record-Id"], "D", out var record) || record == Guid.Empty)
            return Failure(401, "Subject");

        var protector = keys.CreateProtector("Nexus.Iam.Delegation.v1", binding.Key, source, target, origin,
            sourceApi, sourceOperation, sourceRevision, machine.ToString("D"), clientId, application, api,
            operation, revision, resource, purpose, record.ToString("D")).ToTimeLimitedDataProtector();
        var decisionId = Guid.NewGuid().ToString("N");
        var chainId = decisionId;
        var userToken = proof[0]!;
        try
        {
            if (!issue)
            {
                var upstream = JsonSerializer.Deserialize<JsonElement>(protector.Unprotect(proof[0]!));
                userToken = upstream.GetProperty("userToken").GetString()!;
                chainId = upstream.GetProperty("chainId").GetString()!;
                if (string.IsNullOrWhiteSpace(userToken) || !Guid.TryParseExact(chainId, "N", out _))
                    return Failure(401, "Subject");
            }
        }
        catch (CryptographicException)
        {
            return Failure(401, "Subject");
        }
        var status = await session.AuthenticateAsync(http, "Bearer " + userToken, origin);
        if (status != 200) return Failure(status, "Subject");
        var actor = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
        var ct = http.RequestAborted;
        using var unit = units.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
        });
        var result = await policy.EvaluateAsync(actor, machine, clientId, origin, sourceApi, sourceOperation,
            sourceRevision, application, api, operation, revision, resource, purpose, record,
            chainId, decisionId, executor.Key, ct);
        await unit.CompleteAsync(ct);
        if (result == null) return Failure(403, "Operation");
        if (issue)
            http.Response.Headers["X-Nexus-Delegation-Proof"] = protector.Protect(
                JsonSerializer.Serialize(new { userToken, chainId }), TimeSpan.FromMinutes(1));
        return Results.Ok(new
        {
            schemaVersion = "1.0", decisionId, revision, snapshot = result.Value.Snapshot,
            stage = "service", api, operation, plans = new[] { result.Value.Plan }
        });
    }
}
