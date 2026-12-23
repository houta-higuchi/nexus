namespace Nexus.AuthServer.Middleware;

internal sealed class AuthCorrelationMiddleware : IMiddleware
{
    private readonly Volo.Abp.Tracing.ICorrelationIdProvider correlations;

    public AuthCorrelationMiddleware(Volo.Abp.Tracing.ICorrelationIdProvider correlations)
    {
        this.correlations = correlations;
    }

    public async Task InvokeAsync(HttpContext ctx, RequestDelegate next)
    {
        var id = Guid.NewGuid().ToString("N");
        ctx.Response.Headers["X-Correlation-Id"] = id;
        using var correlation = correlations.Change(id);
        await next(ctx);
    }
}
