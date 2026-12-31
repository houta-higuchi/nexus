using System.Data;
using System.Data.Common;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexus.Iam.Errors;
using Nexus.Iam.Machines;
using Volo.Abp;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Machines;

internal sealed class MachineDecision
{
    private readonly IConfiguration configuration;
    private readonly ICorrelationIdProvider correlations;
    private readonly IHttpClientFactory clients;
    private readonly IMachinePolicy policy;
    private readonly Authorization.FileQaDecision assistant;
    private readonly Authorization.FileQaMachineDecision index;
    private readonly Authorization.FileVersionDecision versions;
    private readonly Authorization.UserTaskDecision tasks;
    private readonly Authorization.DelegationDecision delegations;
    private readonly IUnitOfWorkManager units;

    public MachineDecision(IConfiguration configuration, ICorrelationIdProvider correlations, IHttpClientFactory clients,
        IMachinePolicy policy, IUnitOfWorkManager units, Authorization.UserTaskDecision tasks,
        Authorization.DelegationDecision delegations, Authorization.FileVersionDecision versions,
        Authorization.FileQaMachineDecision index, Authorization.FileQaDecision assistant)
    {
        this.assistant = assistant;
        this.index = index;
        this.versions = versions;
        this.configuration = configuration;
        this.correlations = correlations;
        this.clients = clients;
        this.policy = policy;
        this.tasks = tasks;
        this.delegations = delegations;
        this.units = units;
    }

    public IConfigurationSection? Authenticate(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var caller)
            || !caller.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || caller.Parameter is not { Length: >= 32 } token) return null;
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        Span<byte> digest = stackalloc byte[32];
        IConfigurationSection? match = null;
        foreach (var executor in configuration.GetSection("Authorization:MachineExecutors").GetChildren())
        {
            if (executor["Sha256"] is not { Length: 64 } hash ||
                Convert.FromHexString(hash, digest, out _, out _) != System.Buffers.OperationStatus.Done ||
                !CryptographicOperations.FixedTimeEquals(digest, actual)) continue;
            if (match != null) return null;
            match = executor;
        }
        return match;
    }

    public async Task<IResult> RoutesAsync(HttpContext http, IConfigurationSection executor, string application)
    {
        if (executor["Application"] != application || executor["Stage"] != "gateway")
            return Failure(http, 403, "Application");
        try
        {
            using var unit = units.Begin(isTransactional: false);
            var (revision, apis) = await policy.RoutesAsync(application, http.RequestAborted);
            await unit.CompleteAsync(http.RequestAborted);
            return Results.Ok(new { revision, apis });
        }
        catch (Exception e) when (e is DbException or TimeoutException)
        {
            return Failure(http, 503, "Unavailable");
        }
    }

    public async Task<IResult> DecideAsync(HttpContext http, IConfigurationSection executor)
    {
        var ct = http.RequestAborted;
        if (!http.Request.HasJsonContentType()) return Failure(http, 400, "Request");
        string? api, revision, operation, application, stage;
        Guid? taskId = null;
        (Guid Organization, string Device)? report = null;
        var delegated = executor["Delegation"] != null;
        try
        {
            var body = await http.Request.ReadFromJsonAsync<JsonElement>(ct);
            api = body.GetProperty("api").GetString();
            revision = body.GetProperty("revision").GetString();
            operation = body.GetProperty("operation").GetString();
            application = body.GetProperty("application").GetString();
            stage = body.GetProperty("stage").GetString();
            if (body.TryGetProperty("sourceDevice", out var source))
            {
                if (stage != "service" || body.GetProperty("mode").GetString() != "machine" ||
                    delegated || executor["TaskApi"] != null || executor["UserHttp"] == "true" ||
                    source.GetString() is not { Length: > 0 and <= 100 } device ||
                    !body.GetProperty("organization").TryGetGuid(out var organization) || organization == Guid.Empty)
                    return Failure(http, 400, "Request");
                report = (organization, device);
            }
            if (body.GetProperty("schemaVersion").GetString() != "1.0" || string.IsNullOrWhiteSpace(api)
                || string.IsNullOrWhiteSpace(operation) || string.IsNullOrWhiteSpace(application)
                || string.IsNullOrWhiteSpace(revision) || body.GetProperty("capabilities").GetArrayLength() != (delegated ? 1 : 0)
                || body.EnumerateObject().Count() != (report.HasValue ? 10 : 8)) return Failure(http, 400, "Request");
            var mode = body.GetProperty("mode").GetString();
            if (application != executor["Application"] || stage != executor["Stage"] || stage == null || mode == null)
                return Failure(http, 403, "Operation");
            if (application == "Assistant" && stage == "gateway" && (api.StartsWith("FileQa.", StringComparison.Ordinal) ||
                api.StartsWith("Attachment.", StringComparison.Ordinal) || api.StartsWith("Statistics.", StringComparison.Ordinal)))
                return await assistant.AssistantAsync(http, executor, body, true, api.Split('.')[0]);
            if (application == "File" && stage == "gateway" &&
                (api.StartsWith("File.VersionGrant.", StringComparison.Ordinal) ||
                    api.StartsWith("File.Qa.", StringComparison.Ordinal) ||
                    api.StartsWith("File.Eligibility.", StringComparison.Ordinal)))
                return await versions.DecideAsync(http, executor, body);
            if (application == "File" && stage == "gateway" && api is "FileRead.IndexMetadata" or "FileRead.IndexContent")
                return await index.DecideAsync(http, executor, body);
            var context = new Authorization.TaskDecisionContext(application, api, operation, stage, revision);
            if (executor["UserHttp"] == "true")
            {
                if (application is not ("File" or "Assistant" or "AiAdmin") || delegated || executor["TaskApi"] != null || executor["ClientId"] != null ||
                    stage is not ("gateway" or "service") || mode != "user")
                    return Failure(http, 403, "Operation");
                return await tasks.DecideHttpAsync(http, executor.Key, context);
            }
            if (delegated)
            {
                if (executor["TaskApi"] != null || stage != "service" || mode != "delegated" ||
                    body.GetProperty("capabilities")[0].GetString() != "comparison")
                    return Failure(http, 403, "Operation");
            }
            else if (executor["TaskApi"] != null)
            {
                if (executor["ClientId"] == null)
                    return await tasks.DecideAsync(http, executor, context, mode);
                if (stage != "task" || mode != "machine" || api != executor["TaskApi"] ||
                    executor["Source"] != null || executor["Worker"] != null ||
                    !Guid.TryParseExact(http.Request.Headers["X-Nexus-Task-Id"], "D", out var id) || id == Guid.Empty)
                    return Failure(http, 403, "Operation");
                taskId = id;
            }
            else if (stage is not ("service" or "gateway") || mode != "machine")
                return Failure(http, 403, "Operation");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return Failure(http, 400, "Request");
        }

        var proof = http.Request.Headers["X-Nexus-Subject-Proof"];
        if (proof.Count != 1 || string.IsNullOrWhiteSpace(proof[0])) return Failure(http, 401, "Subject");
        if (!Uri.TryCreate(configuration["Issuer"], UriKind.Absolute, out var issuer) || issuer.Scheme != "https")
            return Failure(http, 503, "Unavailable");
        try
        {
            using var client = clients.CreateClient("Issuer");
            using var request = new HttpRequestMessage(HttpMethod.Get,
                new Uri(issuer, "auth/session?machine=true&application=" + Uri.EscapeDataString(application)));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", proof[0]);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return (int)response.StatusCode is 401 or 403 ? Failure(http, (int)response.StatusCode, "Subject")
                    : Failure(http, 503, "Unavailable");
            var subject = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            var machineId = subject.GetProperty("machineId").GetGuid();
            var clientId = subject.GetProperty("clientId").GetString();
            if (machineId == Guid.Empty || string.IsNullOrWhiteSpace(clientId)) return Failure(http, 503, "Unavailable");
            if (delegated)
                return await delegations.DecideAsync(http, executor, machineId, clientId, application, api, operation, revision);
            if (taskId.HasValue && clientId != executor["ClientId"]) return Failure(http, 403, "Subject");
            var decisionId = Guid.NewGuid().ToString("N");
            using var unit = units.Begin(new AbpUnitOfWorkOptions
            {
                IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
            });
            var snapshot = await policy.EvaluateAsync(machineId, clientId, application, api, operation,
                stage, revision, decisionId, ct, taskId, report);
            await unit.CompleteAsync(ct);
            if (snapshot == null) return Failure(http, 403, "Operation");
            if (report is { } accepted)
                return Results.Ok(new
                {
                    schemaVersion = "1.0", decisionId, revision, snapshot, stage, api, operation,
                    organization = accepted.Organization, sourceDevice = accepted.Device, plans = Array.Empty<object>()
                });
            if (taskId is Guid task)
            {
                http.Response.Headers["X-Nexus-Task-Actor"] = machineId.ToString("D");
                http.Response.Headers["X-Nexus-Task-Id"] = task.ToString("D");
            }
            return Results.Ok(new
            {
                schemaVersion = "1.0", decisionId, revision, snapshot, stage, api, operation, plans = Array.Empty<object>()
            });
        }
        catch (BusinessException e) when (e.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return Failure(http, 409, "Revision");
        }
        catch (Exception e) when (e is DbException or TimeoutException or CryptographicException or HttpRequestException or JsonException
            or KeyNotFoundException or FormatException or TaskCanceledException or InvalidOperationException)
        {
            return Failure(http, 503, "Unavailable");
        }
    }

    private IResult Failure(HttpContext http, int status, string code) =>
        Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);
}
