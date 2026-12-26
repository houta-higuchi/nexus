using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class FileQaDelegatedDecision
{
    private readonly AdminSession session;
    private readonly IConfiguration config;
    private readonly IHttpClientFactory clients;
    private readonly IFileQaDelegationPolicy policy;
    private readonly IDataProtectionProvider keys;
    private readonly IUnitOfWorkManager units;
    private readonly TimeProvider time;
    private readonly ICorrelationIdProvider correlations;

    public FileQaDelegatedDecision(AdminSession session, IConfiguration config, IHttpClientFactory clients,
        IFileQaDelegationPolicy policy, IDataProtectionProvider keys, IUnitOfWorkManager units, TimeProvider time,
        ICorrelationIdProvider correlations)
    {
        this.session = session;
        this.config = config;
        this.clients = clients;
        this.policy = policy;
        this.keys = keys;
        this.units = units;
        this.time = time;
        this.correlations = correlations;
    }

    private static bool Executor(IConfigurationSection section, string application, string profile) =>
        section["Stage"] == "service" && section["Application"] == application && section["FileQaProfile"] == profile &&
        section["Sha256"] is { Length: 64 } hash && hash.All(Uri.IsHexDigit) &&
        section.GetChildren().All(c => c.Key is "Application" or "Stage" or "Sha256" or "FileQaProfile");

    private static bool Single(string? value) =>
        value is { Length: > 0 and <= 16384 } && value.All(c => c is > ' ' and <= '~' and not ',');

    // Only read claims after the issuer has authenticated this exact access token and audience.
    private static JsonElement Claims(string token) =>
        JsonSerializer.Deserialize<JsonElement>(WebEncoders.Base64UrlDecode(token.Split('.')[1]));

    private IResult Error(HttpContext http, int status, string code) =>
        Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);

    public Task<IResult> DecideAsync(HttpContext http, IConfigurationSection executor, JsonElement body) =>
        EvaluateAsync(http, executor, false, body);

    public async Task<IResult> EvaluateAsync(HttpContext http, IConfigurationSection? executor, bool issue, JsonElement? input = null)
    {
        var request = http.Request;
        var ct = http.RequestAborted;
        if (!request.IsHttps || executor == null || request.Headers.Authorization.Count != 1) return Error(http, 401, "Caller");
        if (!request.HasJsonContentType() || request.QueryString.HasValue ||
            request.Headers.ContainsKey("Cookie") || request.Headers.ContainsKey("X-Nexus-Task-Actor") ||
            request.Headers.ContainsKey("X-Nexus-Task-Proof") || request.Headers.ContainsKey("X-Nexus-Task-Id") || request.Headers.ContainsKey("X-Nexus-Delegation-Proof"))
            return Error(http, 400, "Request");
        var subject = request.Headers["X-Nexus-Subject-Proof"].ToString();
        var upstream = request.Headers["X-Nexus-Upstream-Proof"].ToString();
        if (!Single(subject) || !Single(upstream)) return Error(http, 401, "Subject");

        JsonElement body, call, entry;
        string operation;
        try
        {
            body = input ?? await request.ReadFromJsonAsync<JsonElement>(new JsonSerializerOptions { AllowDuplicateProperties = false }, ct);
            call = body.GetProperty("call");
            entry = body.GetProperty(issue ? "target" : "entry");
            operation = entry.GetProperty("api").GetString()!;
            if (body.EnumerateObject().Count() != (issue ? 5 : 6) || body.GetProperty("schemaVersion").GetString() != "1.0" ||
                body.GetProperty("mode").GetString() != "delegated" ||
                !issue && (body.GetProperty("stage").GetString() != "service" ||
                    body.GetProperty("capabilities").GetArrayLength() != 1 ||
                    body.GetProperty("capabilities")[0].GetString() != "fileQaAssignment") ||
                operation is not ("FileRead.Check" or "FileRead.Metadata" or "FileRead.Content") ||
                call.EnumerateObject().Count() != 5 || call.GetProperty("purpose").GetString() != "qa" ||
                call.GetProperty("requireCurrent").ValueKind != JsonValueKind.False ||
                new[] { "fileId", "versionId", "callId" }.Any(k => !call.GetProperty(k).TryGetGuid(out var id) || id == Guid.Empty))
                return Error(http, 400, "Request");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Error(http, 400, "Request");
        }
        try
        {
            var binding = config.GetSection("Authorization:FileQa:Bindings").GetChildren().SingleOrDefault(b =>
                b[issue ? "Source" : "Target"] == executor.Key && b["Mode"] == "delegated" && b["Purpose"] == "qa" &&
                b.GetSection("Operations").GetChildren().Any(x => x.Value == operation));
            if (binding?["Source"] is not { Length: > 0 } from || binding["Target"] is not { Length: > 0 } to ||
                !Executor(config.GetSection("Authorization:MachineExecutors:" + from), "Assistant", "issue") ||
                !Executor(config.GetSection("Authorization:MachineExecutors:" + to), "File", "target") ||
                binding["ClientId"] is not { Length: > 0 } clientId ||
                !Guid.TryParseExact(binding["RoleId"], "D", out var role) || role == Guid.Empty ||
                !int.TryParse(binding["LifetimeSeconds"], out var seconds) || seconds is < 1 or > 60 ||
                binding["SourceRevision"] is not { Length: > 0 } sourceRevision ||
                binding["TargetRevision"] is not { Length: > 0 } revision) return Error(http, 403, "Operation");
            var source = JsonSerializer.SerializeToElement(new
            {
                application = "Assistant", api = "FileQa.DelegateQa", operation = "FileQa.DelegateQa", revision = sourceRevision
            });
            var target = JsonSerializer.SerializeToElement(new { application = "File", api = operation, operation, revision });
            if (!JsonElement.DeepEquals(target, entry) ||
                issue && (!body.TryGetProperty("source", out var supplied) || !JsonElement.DeepEquals(source, supplied)))
                return Error(http, 403, "Operation");
            if (!Uri.TryCreate(config["Issuer"], UriKind.Absolute, out var issuer) || issuer.Scheme != "https" || issuer.UserInfo.Length > 0)
                return Error(http, 503, "Unavailable");
            using var client = clients.CreateClient("Issuer");
            using var check = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer, "/auth/session?machine=true&application=File"));
            check.Headers.Authorization = new("Bearer", subject);
            using var verified = await client.SendAsync(check, ct);
            if (!verified.IsSuccessStatusCode)
                return (int)verified.StatusCode is 401 or 403 ? Error(http, 401, "Subject") : Error(http, 503, "Unavailable");
            var caller = await verified.Content.ReadFromJsonAsync<JsonElement>(ct);
            var machine = caller.GetProperty("machineId").GetGuid();
            if (machine == Guid.Empty || caller.GetProperty("clientId").GetString() != clientId) return Error(http, 401, "Subject");
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subject)));
            var protector = keys.CreateProtector("Nexus.Iam.FileQa.Online.v1", binding.Key, from, to, issuer.AbsoluteUri,
                source.GetRawText(), target.GetRawText(), clientId, machine.ToString("D"), role.ToString("D"), fingerprint);
            var decision = Guid.NewGuid();
            var chain = decision;
            Guid actor, sid;
            string presenter;
            var expiresAt = time.GetUtcNow().AddSeconds(seconds);
            if (issue)
            {
                var status = await session.AuthenticateAsync(http, "Bearer " + upstream, "Assistant");
                if (status != 200) return Error(http, status, status == 503 ? "Unavailable" : "Subject");
                actor = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
                var claims = Claims(upstream);
                sid = claims.GetProperty("sid").GetGuid();
                presenter = claims.GetProperty("client_id").GetString()!;
                foreach (var payload in new[] { claims, Claims(subject) })
                {
                    var expiry = DateTimeOffset.FromUnixTimeSeconds(payload.GetProperty("exp").GetInt64());
                    if (expiry < expiresAt) expiresAt = expiry;
                }
            }
            else
            {
                var proof = JsonSerializer.Deserialize<JsonElement>(protector.Unprotect(upstream));
                actor = proof.GetProperty("actor").GetGuid();
                sid = proof.GetProperty("sid").GetGuid();
                presenter = proof.GetProperty("presenter").GetString()!;
                chain = proof.GetProperty("chain").GetGuid();
                expiresAt = proof.GetProperty("expiresAt").GetDateTimeOffset();
                if (chain == decision || expiresAt <= time.GetUtcNow() || !JsonElement.DeepEquals(proof.GetProperty("call"), call))
                    return Error(http, 401, "Subject");
            }
            using var unit = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead });
            var result = await policy.EvaluateAsync(actor, sid, presenter, machine, clientId, role, source, target, call,
                chain, decision, executor.Key, expiresAt, ct);
            await unit.CompleteAsync(ct);
            if (result is not { } allowed) return Error(http, 403, "Operation");
            if (expiresAt <= time.GetUtcNow()) return Error(http, 401, "Subject");
            var chainId = chain.ToString("N");
            if (issue)
            {
                http.Response.Headers["X-Nexus-Delegation-Proof"] = protector.Protect(
                    JsonSerializer.Serialize(new { actor, sid, presenter, chain, expiresAt, call }));
                return Results.Ok(new { callId = call.GetProperty("callId"), chainId, expiresAt });
            }
            return Results.Ok(new
            {
                schemaVersion = "1.0", stage = "service", mode = "delegated", entry, decisionId = decision.ToString("N"),
                snapshot = allowed.Snapshot, subject = allowed.Subject, service = allowed.Service, chainId, call
            });
        }
        catch (CryptographicException)
        {
            return Error(http, 401, "Subject");
        }
        catch (BusinessException ex) when (ex.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return Error(http, 409, "Revision");
        }
        catch (Exception ex) when (ex is DbException or HttpRequestException or JsonException or TimeoutException
            or OperationCanceledException or InvalidOperationException or KeyNotFoundException or FormatException
            or IndexOutOfRangeException or ArgumentException)
        {
            return Error(http, 503, "Unavailable");
        }
    }
}
