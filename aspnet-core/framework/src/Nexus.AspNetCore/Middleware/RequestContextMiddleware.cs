using Nexus.Observability.Configuration;
using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Nexus.AspNetCore.Options;
using Nexus.HttpClients.Correlation;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;

namespace Nexus.AspNetCore.Middleware;

internal sealed class RequestContextMiddleware : IMiddleware
{
    private readonly ICorrelationIdProvider correlations;
    private readonly ILogger<RequestContextMiddleware> logger;
    private readonly IHostEnvironment environment;
    private readonly RequestTenantMiddleware tenant;
    private readonly TrustedClientOptions trustedClient;
    private readonly TelemetryHost telemetry;

    public RequestContextMiddleware(ICorrelationIdProvider correlations, ILogger<RequestContextMiddleware> logger,
        IHostEnvironment environment, RequestTenantMiddleware tenant, IOptions<TrustedClientOptions> client,
        TelemetryHost telemetry)
    {
        this.correlations = correlations;
        this.logger = logger;
        this.environment = environment;
        this.tenant = tenant;
        this.telemetry = telemetry;
        trustedClient = client.Value;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        using var owner = telemetry.Enter();
        var peer = context.Request.IsHttps
            ? context.Connection.ClientCertificate?.GetCertHashString(HashAlgorithmName.SHA256) : null;
        var trusted = peer != null && peer.Equals(trustedClient.Fingerprint, StringComparison.OrdinalIgnoreCase);
        using var trace = new HttpServerTrace(context, trusted ||
            (peer != null && trustedClient.TracePeers.Contains(peer, StringComparer.OrdinalIgnoreCase)));
        var id = (trusted ? TrustedId(context) : null) ?? Guid.NewGuid().ToString("N");
        context.Request.Headers.Remove(TrustedCorrelation.Header);
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[TrustedCorrelation.Header] = id;
            return Task.CompletedTask;
        });

        using var correlation = correlations.Change(id);
        using var scope = logger.BeginScope("CorrelationId: {CorrelationId}", id);
        var start = Stopwatch.GetTimestamp();
        var activity = trace.Activity;
        try
        {
            await next(context);
        }
        finally
        {
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
            logger.LogInformation(
                "{Service} {Method} {Route} {StatusCode} in {ElapsedMs}ms CorrelationId={CorrelationId} TraceId={TraceId} SpanId={SpanId} UserId={UserId} TenantId={TenantId}",
                environment.ApplicationName, context.Request.Method, route, context.Response.StatusCode,
                Stopwatch.GetElapsedTime(start).TotalMilliseconds, id, activity?.TraceId, activity?.SpanId,
                context.User.FindFirst(AbpClaimTypes.UserId)?.Value, tenant.Id);
        }
    }

    private static string? TrustedId(HttpContext context)
    {
        var values = context.Request.Headers[TrustedCorrelation.Header];
        return values.Count == 1 && TrustedCorrelation.IsValid(values[0]) ? values[0] : null;
    }
}
