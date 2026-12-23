using Volo.Abp.Uow;

namespace Nexus.AuthServer.Middleware;

internal sealed class AuthTransactionMiddleware : IMiddleware
{
    private readonly IUnitOfWorkManager units;

    public AuthTransactionMiddleware(IUnitOfWorkManager units)
    {
        this.units = units;
    }

    public async Task InvokeAsync(HttpContext ctx, RequestDelegate next)
    {
        if (ctx.Request.Path == "/auth/login")
        {
            await next(ctx);
            return;
        }
        using var unit = units.Begin(isTransactional: true);
        await next(ctx);
        await unit.CompleteAsync(ctx.RequestAborted);
    }
}
