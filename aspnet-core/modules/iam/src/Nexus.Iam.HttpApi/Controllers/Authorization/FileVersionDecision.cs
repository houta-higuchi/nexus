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
    private readonly IConfiguration settings;
    private readonly IHttpClientFactory clients;
    private readonly IFileVersionPolicy policy;
    private readonly IUnitOfWorkManager units;
    private readonly ICorrelationIdProvider correlations;

    public FileVersionDecision(AdminSession session, IFileVersionPolicy policy, IUnitOfWorkManager units,
        ICorrelationIdProvider correlations, IConfiguration settings, IHttpClientFactory clients)
    {
        this.session = session;
        this.clients = clients;
        this.settings = settings;
        this.policy = policy;
        this.units = units;
        this.correlations = correlations;
    }

    public async Task<IResult> DecideAsync(HttpContext http, IConfigurationSection? executor, JsonElement? forwarded = null)
    {
        IResult Error(int status, string code) => Results.Json(new
        {
            code, correlationId = correlations.Get() ?? http.TraceIdentifier
        }, statusCode: status);

        var gateway = forwarded.HasValue;
        var stage = gateway ? "gateway" : "service";
        if (executor == null) return Error(401, "Caller");
        var machine = executor["ClientId"] != null;
        var mode = machine ? "machine" : "user";
        if (executor["Application"] != "File" || executor["Stage"] != stage ||
            (gateway ? executor["UserHttp"] != (machine ? null : "true") || executor["VersionGrants"] != null :
                executor["VersionGrants"] != mode || executor["UserHttp"] != null) ||
            executor["TaskApi"] != null || executor["Delegation"] != null ||
            executor["ReadApi"] != null || executor["FileQaProfile"] != null) return Error(403, "Operation");
        var proof = http.Request.Headers["X-Nexus-Subject-Proof"];
        if (proof.Count != 1 || string.IsNullOrWhiteSpace(proof[0])) return Error(401, "Subject");
        var ct = http.RequestAborted;
        if (!http.Request.HasJsonContentType()) return Error(400, "Request");
        string revision, api;
        JsonElement? target = null;
        try
        {
            var body = forwarded ?? await http.Request.ReadFromJsonAsync<JsonElement>(ct);
            api = body.GetProperty("api").GetString()!;
            revision = body.GetProperty("revision").GetString()!;
            if (machine != (api == "File.Eligibility.Index") || body.GetProperty("mode").GetString() != mode)
                return Error(403, "Operation");
            if (!gateway && api == "File.VersionGrant.Create")
            {
                target = body.GetProperty("target");
                var value = target.Value;
                if (value.EnumerateObject().Count() != 4 || !value.GetProperty("roleId").TryGetGuid(out _) ||
                    value.GetProperty("scope").GetString() is not ("global" or "organization") ||
                    value.GetProperty("purpose").GetString() is not ("preview" or "download" or "qa" or "index") ||
                    value.GetProperty("organizationId").ValueKind != JsonValueKind.Null &&
                    !value.GetProperty("organizationId").TryGetGuid(out _)) return Error(400, "Request");
            }
            if (body.EnumerateObject().Count() != (target.HasValue ? 9 : 8) || string.IsNullOrWhiteSpace(api) ||
                string.IsNullOrWhiteSpace(revision) || body.GetProperty("schemaVersion").GetString() != "1.0" ||
                body.GetProperty("application").GetString() != "File" || body.GetProperty("stage").GetString() != stage ||
                body.GetProperty("operation").GetString() != api ||
                body.GetProperty("capabilities").GetArrayLength() != (gateway ? 0 : 1) ||
                !gateway && body.GetProperty("capabilities")[0].GetString() != "exactAssignment")
                return Error(400, "Request");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Error(400, "Request");
        }

        try
        {
            Guid subjectId;
            var clientId = executor["ClientId"];
            if (machine)
            {
                if (!Uri.TryCreate(settings["Issuer"], UriKind.Absolute, out var issuer) ||
                    issuer.Scheme != "https" || issuer.UserInfo.Length > 0) return Error(503, "Unavailable");
                using var client = clients.CreateClient("Issuer");
                using var request = new HttpRequestMessage(HttpMethod.Get,
                    new Uri(issuer, "auth/session?machine=true&application=File"));
                request.Headers.Authorization = new("Bearer", proof[0]);
                using var response = await client.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                    return (int)response.StatusCode is 401 or 403 ? Error((int)response.StatusCode, "Subject") :
                        Error(503, "Unavailable");
                var subject = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                subjectId = subject.GetProperty("machineId").GetGuid();
                if (subjectId == Guid.Empty || string.IsNullOrWhiteSpace(clientId) ||
                    subject.GetProperty("clientId").GetString() != clientId) return Error(403, "Subject");
            }
            else
            {
                var status = await session.AuthenticateAsync(http, "Bearer " + proof[0], "File");
                if (status != 200) return Error(status, status == 503 ? "Unavailable" : "Subject");
                subjectId = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
                if (target?.GetProperty("purpose").GetString() == "index")
                    clientId = settings.GetSection("Authorization:MachineExecutors").GetChildren()
                        .Where(s => s["Application"] == "File" && s["Stage"] == "service" && s["VersionGrants"] == "machine" &&
                            s["Sha256"] is { Length: 64 }).SingleOrDefault()?["ClientId"];
            }
            var decisionId = Guid.NewGuid().ToString("N");
            using var unit = units.Begin(new AbpUnitOfWorkOptions
            {
                IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
            });
            var result = await policy.EvaluateAsync(subjectId, api, revision, decisionId, executor.Key, gateway, target, clientId, ct);
            await unit.CompleteAsync(ct);
            if (result is not { } allowed) return Error(403, "Operation");
            if (gateway) return Results.Ok(new
            {
                schemaVersion = "1.0", stage, api, operation = api, revision, decisionId, snapshot = allowed.Snapshot,
                plans = Array.Empty<object>()
            });
            return Results.Ok(new
            {
                schemaVersion = "1.0", application = "File", stage = "service", mode, api, operation = api,
                subjectId, revision, decisionId, snapshot = allowed.Snapshot, assignments = allowed.Assignments
            });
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
