using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using StackExchange.Redis;

namespace Nexus.Bff.Authentication;

internal sealed class LoginEvents : OpenIdConnectEvents
{
    private readonly IConnectionMultiplexer redis;

    public LoginEvents(IConnectionMultiplexer redis)
    {
        this.redis = redis;
    }

    public override async Task RedirectToIdentityProvider(RedirectContext ctx)
    {
        var key = $"{ctx.Options.ClientId}:state:{Guid.NewGuid():N}";
        ctx.Properties.Items["attempt"] = key;
        await redis.GetDatabase().StringSetAsync(key, "1", TimeSpan.FromMinutes(10));
    }

    public override async Task AuthorizationCodeReceived(AuthorizationCodeReceivedContext ctx)
    {
        if (ctx.Properties?.Items["attempt"] is not { } key ||
            !await redis.GetDatabase().KeyDeleteAsync(key)) ctx.Fail("Invalid login context");
    }

    public override Task RemoteFailure(RemoteFailureContext ctx)
    {
        ctx.HandleResponse();
        ctx.Response.StatusCode = 400;
        return ctx.Response.WriteAsync("登录请求无效，请重新登录");
    }
}
