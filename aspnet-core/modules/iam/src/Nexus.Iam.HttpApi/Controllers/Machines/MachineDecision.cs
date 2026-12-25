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
    private readonly IUnitOfWorkManager units;

    public MachineDecision(IConfiguration configuration, ICorrelationIdProvider correlations, IHttpClientFactory clients,
        IMachinePolicy policy, IUnitOfWorkManager units)
    {
        this.configuration = configuration;
        this.correlations = correlations;
        this.clients = clients;
        this.policy = policy;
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
        try
        {
            var body = await http.Request.ReadFromJsonAsync<JsonElement>(ct);
            api = body.GetProperty("api").GetString();
            revision = body.GetProperty("revision").GetString();
            operation = body.GetProperty("operation").GetString();
            application = body.GetProperty("application").GetString();
            stage = body.GetProperty("stage").GetString();
            if (body.GetProperty("schemaVersion").GetString() != "1.0" || string.IsNullOrWhiteSpace(api)
                || string.IsNullOrWhiteSpace(operation) || string.IsNullOrWhiteSpace(application)
                || string.IsNullOrWhiteSpace(revision) || body.GetProperty("capabilities").GetArrayLength() != 0
                || body.EnumerateObject().Count() != 8) return Failure(http, 400, "Request");
            if (application != executor["Application"] || stage is not ("service" or "gateway")
                || stage != executor["Stage"] || body.GetProperty("mode").GetString() != "machine")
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
            var decisionId = Guid.NewGuid().ToString("N");
            using var unit = units.Begin(new AbpUnitOfWorkOptions
            {
                IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
            });
            var snapshot = await policy.EvaluateAsync(machineId, clientId, application, api, operation,
                stage, revision, decisionId, ct);
            await unit.CompleteAsync(ct);
            if (snapshot == null) return Failure(http, 403, "Operation");
            return Results.Ok(new
            {
                schemaVersion = "1.0", decisionId, revision, snapshot, stage, api, operation, plans = Array.Empty<object>()
            });
        }
        catch (BusinessException e) when (e.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return Failure(http, 409, "Revision");
        }
        catch (Exception e) when (e is DbException or TimeoutException or HttpRequestException or JsonException
            or KeyNotFoundException or FormatException or TaskCanceledException or InvalidOperationException)
        {
            return Failure(http, 503, "Unavailable");
        }
    }

    private IResult Failure(HttpContext http, int status, string code) =>
        Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);
}
