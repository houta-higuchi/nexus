using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Nexus.Redis.Connections;

namespace Nexus.Bff.Middleware;

internal sealed class SessionMiddleware
{
    private readonly RequestDelegate next;
    private readonly string code;
    private readonly RedisConnection redis;
    private readonly IOptionsMonitor<OpenIdConnectOptions> options;

    public SessionMiddleware(RequestDelegate next, string code, IOptionsMonitor<OpenIdConnectOptions> options,
        RedisConnection redis)
    {
        this.next = next;
        this.code = code;
        this.redis = redis;
        this.options = options;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        var isApi = ctx.Request.Path.StartsWithSegments("/api", out var rest);
        var activity = ctx.Request.Path == "/bff/activity" && HttpMethods.IsPost(ctx.Request.Method);
        if (!activity && !isApi && !ctx.Request.Path.StartsWithSegments("/bff/user"))
        {
            await next(ctx);
            return;
        }
        ctx.Response.Headers.CacheControl = "no-store";
        var path = Uri.UnescapeDataString(rest.Value ?? "");
        if (isApi && (path.StartsWith("//", StringComparison.Ordinal) || path.IndexOfAny([':', '\\']) >= 0))
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        // A cold cache outage must remain a dependency failure even for requests without a ticket.
        await redis.GetAsync(ctx.RequestAborted);
        var token = await ctx.GetTokenAsync("access_token");
        if (token == null)
        {
            ctx.Response.StatusCode = 401;
            return;
        }
        var oidc = options.Get("oidc");
        var listApps = ctx.Request.Path == "/bff/user/apps";
        var page = 1;
        if (listApps && ctx.Request.Query.TryGetValue("page", out var raw) &&
            (!int.TryParse(raw, out page) || page is < 1 or > int.MaxValue / 50))
        {
            ctx.Response.StatusCode = 400;
            return;
        }
        var endpoint = new Uri(new Uri(oidc.Authority!), "auth/session?application=" + Uri.EscapeDataString(code)
            + (listApps ? $"&listApps=true&page={page}" : ""));
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        if (activity) request.Headers.Add("X-Nexus-Activity", "1");
        request.Headers.Authorization = new("Bearer", token);
        using var response = await oidc.Backchannel.SendAsync(request, ctx.RequestAborted);
        if (!response.IsSuccessStatusCode)
        {
            ctx.Response.StatusCode = (int)response.StatusCode is 401 or 403 ? (int)response.StatusCode : 503;
            return;
        }
        var user = await response.Content.ReadFromJsonAsync<JsonElement>(ctx.RequestAborted);
        if (user.GetProperty("sub").GetString() != ctx.User.FindFirst("sub")?.Value)
        {
            ctx.Response.StatusCode = 401;
            return;
        }
        if (isApi)
        {
            ctx.Request.Headers.Remove("Cookie");
            ctx.Request.Headers.Remove("X-Nexus-Activity");
            ctx.Request.Headers.Authorization = "Bearer " + token;
            ctx.Response.OnStarting(() =>
            {
                ctx.Response.Headers.Remove("Set-Cookie");
                return Task.CompletedTask;
            });
        }
        else
        {
            ctx.Items["user"] = user;
            if (code == "File" && ctx.Request.Path.StartsWithSegments("/bff/user"))
                ctx.Request.Headers.Authorization = "Bearer " + token;
        }
        await next(ctx);
    }
}
