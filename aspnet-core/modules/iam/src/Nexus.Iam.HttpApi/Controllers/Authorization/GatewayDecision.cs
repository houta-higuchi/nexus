using System.Data.Common;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexus.Iam.Authorization;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class GatewayDecision
{
    private readonly IConfiguration configuration;
    private readonly ICorrelationIdProvider correlations;
    private readonly AdminRoutes routes;
    private readonly IAdminRouteCatalog catalog;
    private readonly AdminSession session;
    private readonly ICurrentPrincipalAccessor principals;
    private readonly IAdminOperationAccess access;
    private readonly IUnitOfWorkManager units;

    public GatewayDecision(IConfiguration configuration, ICorrelationIdProvider correlations, AdminRoutes routes,
        AdminSession session, ICurrentPrincipalAccessor principals, IAdminOperationAccess access, IUnitOfWorkManager units,
        IAdminRouteCatalog catalog)
    {
        this.configuration = configuration;
        this.correlations = correlations;
        this.routes = routes;
        this.catalog = catalog;
        this.session = session;
        this.principals = principals;
        this.access = access;
        this.units = units;
    }

    private bool Authenticate(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        Span<byte> digest = stackalloc byte[32];
        return AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var caller)
            && caller.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            && caller.Parameter is { Length: >= 32 } token
            && configuration["Authorization:Gateway:Sha256"] is { Length: 64 } hash
            && Convert.FromHexString(hash, digest, out _, out _) == System.Buffers.OperationStatus.Done
            && CryptographicOperations.FixedTimeEquals(digest, SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    public async Task<IResult> RoutesAsync(HttpContext http, string application)
    {
        if (!Authenticate(http)) return Failure(http, 401, "Caller");
        if (application != "IAM") return Failure(http, 403, "Application");
        try
        {
            using var unit = units.Begin(isTransactional: false);
            var revision = await catalog.RevisionAsync(http.RequestAborted);
            await unit.CompleteAsync(http.RequestAborted);
            return routes.Directory(revision);
        }
        catch (Exception error) when (error is DbException or TimeoutException)
        {
            return Failure(http, 503, "Unavailable");
        }
    }

    public async Task<IResult> DecideAsync(HttpContext http)
    {
        if (!Authenticate(http)) return Failure(http, 401, "Caller");
        var ct = http.RequestAborted;
        if (!http.Request.HasJsonContentType()) return Failure(http, 400, "Request");
        string? api;
        string? revision;
        try
        {
            var body = await http.Request.ReadFromJsonAsync<JsonElement>(ct);
            api = body.GetProperty("api").GetString();
            revision = body.GetProperty("revision").GetString();
            if (body.GetProperty("schemaVersion").GetString() != "1.0" || string.IsNullOrWhiteSpace(api)
                || string.IsNullOrWhiteSpace(revision) || body.GetProperty("capabilities").GetArrayLength() != 0
                || body.EnumerateObject().Count() != 8)
                return Failure(http, 400, "Request");
            if (body.GetProperty("application").GetString() != "IAM" || body.GetProperty("stage").GetString() != "gateway"
                || body.GetProperty("mode").GetString() != "user" || body.GetProperty("operation").GetString() != api)
                return Failure(http, 403, "Operation");
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return Failure(http, 400, "Request");
        }
        try
        {
            using var unit = units.Begin(isTransactional: false);
            if (routes.Version(await catalog.RevisionAsync(ct)) != revision)
                return Failure(http, 409, "Revision");
            if (routes.Find(api) is not { } action) return Failure(http, 403, "Operation");
            var proof = http.Request.Headers["X-Nexus-Subject-Proof"];
            if (proof.Count != 1 || string.IsNullOrWhiteSpace(proof[0])) return Failure(http, 401, "Subject");
            var status = await session.AuthenticateAsync(http, "Bearer " + proof[0]);
            if (status != 200) return Failure(http, status, "Subject");
            using var principal = principals.Change(http.User);
            var grants = await access.RequireEndpointAsync(action, null, ct);
            await unit.CompleteAsync(ct);
            var snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                subject = http.User.FindFirst(AbpClaimTypes.UserId)!.Value,
                revision, api, grants = grants.Order(StringComparer.Ordinal)
            })));
            var decisionId = Guid.NewGuid().ToString("N");
            return Results.Ok(new
            {
                schemaVersion = "1.0", decisionId, revision, snapshot,
                stage = "gateway", api, operation = api, plans = Array.Empty<object>()
            });
        }
        catch (AbpAuthorizationException)
        {
            return Failure(http, 403, "Operation");
        }
        catch (Exception error) when (error is DbException or TimeoutException)
        {
            return Failure(http, 503, "Unavailable");
        }
    }

    private IResult Failure(HttpContext http, int status, string code) =>
        Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);
}
