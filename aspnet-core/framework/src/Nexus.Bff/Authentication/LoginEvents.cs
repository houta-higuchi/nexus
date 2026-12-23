using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Nexus.Redis.Connections;

namespace Nexus.Bff.Authentication;

internal sealed class LoginEvents : OpenIdConnectEvents
{
    private readonly RedisConnection redis;

    public LoginEvents(RedisConnection redis)
    {
        this.redis = redis;
    }

    public override async Task RedirectToIdentityProvider(RedirectContext ctx)
    {
        var key = $"{ctx.Options.ClientId}:state:{Guid.NewGuid():N}";
        ctx.Properties.Items["attempt"] = key;
        var connection = await redis.GetAsync(ctx.HttpContext.RequestAborted);
        await connection.GetDatabase().StringSetAsync(key, "1", TimeSpan.FromMinutes(10));
    }

    public override async Task AuthorizationCodeReceived(AuthorizationCodeReceivedContext ctx)
    {
        if (ctx.Properties?.Items["attempt"] is not { } key)
        {
            ctx.Fail("Invalid login context");
            return;
        }
        var connection = await redis.GetAsync(ctx.HttpContext.RequestAborted);
        if (!await connection.GetDatabase().KeyDeleteAsync(key)) ctx.Fail("Invalid login context");
    }

    public override Task RemoteFailure(RemoteFailureContext ctx)
    {
        ctx.HandleResponse();
        ctx.Response.StatusCode = 400;
        return ctx.Response.WriteAsync("登录请求无效，请重新登录");
    }
}
