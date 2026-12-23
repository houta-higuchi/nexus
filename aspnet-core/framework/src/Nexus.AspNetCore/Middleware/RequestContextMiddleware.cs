using System.Diagnostics;
using System.Security.Cryptography;
using Nexus.HttpClients.Correlation;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;

namespace Nexus.AspNetCore.Middleware;

internal sealed class RequestContextMiddleware : IMiddleware
{
    private readonly ICorrelationIdProvider correlations;
    private readonly ILogger<RequestContextMiddleware> logger;
    private readonly IHostEnvironment environment;
    private readonly ICurrentTenant tenant;
    private readonly string? trustedClient;

    public RequestContextMiddleware(ICorrelationIdProvider correlations, ILogger<RequestContextMiddleware> logger,
        IHostEnvironment environment, ICurrentTenant tenant, IConfiguration configuration)
    {
        this.correlations = correlations;
        this.logger = logger;
        this.environment = environment;
        this.tenant = tenant;
        trustedClient = configuration["Nexus:Web:TrustedClientCertificateSha256"];
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var id = TrustedId(context) ?? Guid.NewGuid().ToString("N");
        context.Request.Headers.Remove(TrustedCorrelation.Header);
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[TrustedCorrelation.Header] = id;
            return Task.CompletedTask;
        });

        using var correlation = correlations.Change(id);
        using var scope = logger.BeginScope("CorrelationId: {CorrelationId}", id);
        var start = Stopwatch.GetTimestamp();
        var activity = Activity.Current;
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

    private string? TrustedId(HttpContext context)
    {
        if (trustedClient == null || !context.Request.IsHttps ||
            context.Connection.ClientCertificate is not { } certificate ||
            !trustedClient.Equals(certificate.GetCertHashString(HashAlgorithmName.SHA256), StringComparison.OrdinalIgnoreCase))
            return null;

        var values = context.Request.Headers[TrustedCorrelation.Header];
        return values.Count == 1 && values[0] is { Length: 32 } id &&
            Guid.TryParseExact(id, "N", out var parsed) && parsed != Guid.Empty ? id : null;
    }
}
