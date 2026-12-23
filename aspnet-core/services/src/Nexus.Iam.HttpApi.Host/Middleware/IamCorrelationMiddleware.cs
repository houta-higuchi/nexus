namespace Nexus.Iam.HttpApi.Host.Middleware;

internal sealed class IamCorrelationMiddleware : IMiddleware
{
    private readonly Volo.Abp.Tracing.ICorrelationIdProvider correlations;

    public IamCorrelationMiddleware(Volo.Abp.Tracing.ICorrelationIdProvider correlations)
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
