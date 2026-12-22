using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

namespace Nexus.Bff;

public static class BffAuthentication
{
    public static void AddBff(this WebApplicationBuilder builder, string code)
    {
        var config = builder.Configuration;
        var client = config[code + ":ClientId"] ?? code.ToLowerInvariant() + "-web";
        if (!System.Text.RegularExpressions.Regex.IsMatch(client, @"\A[A-Za-z0-9_-]{1,100}\z"))
            throw new InvalidOperationException("Invalid client ID");
        var issuer = new Uri(config["Issuer"]!);
        var services = builder.Services;
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IConnectionMultiplexer>(_ =>
            ConnectionMultiplexer.Connect(config.GetConnectionString("Redis")!));
        services.AddAuthentication("session")
            .AddCookie("session", options =>
            {
                options.Cookie.Name = "__Host-Nexus." + client;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = false;
            })
            .AddOpenIdConnect("oidc", options =>
            {
                options.Authority = issuer.AbsoluteUri;
                options.ClientId = client;
                options.ClientSecret = config[code + ":Secret"];
                options.CallbackPath = "/bff/callback";
                options.ResponseType = "code";
                options.ResponseMode = "query";
                options.RemoteSignOutPath = PathString.Empty;
                options.UsePkce = true;
                options.MapInboundClaims = false;
                options.Scope.Clear();
                options.Scope.Add("openid");
                options.Scope.Add("offline_access");
                options.SaveTokens = true;
                options.NonceCookie.SameSite = SameSiteMode.Lax;
                options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                options.TokenValidationParameters.IssuerValidator = (value, _, _) =>
                    value == issuer.AbsoluteUri ? value : throw new SecurityTokenInvalidIssuerException();
                options.TokenValidationParameters.ValidAudience = client;
                options.TokenValidationParameters.ClockSkew = TimeSpan.Zero;
                options.Events.OnRedirectToIdentityProvider = async ctx =>
                {
                    var key = $"{client}:state:{Guid.NewGuid():N}";
                    ctx.Properties.Items["attempt"] = key;
                    await Database(ctx.HttpContext).StringSetAsync(key, "1", TimeSpan.FromMinutes(10));
                };
                options.Events.OnAuthorizationCodeReceived = async ctx =>
                {
                    if (ctx.Properties?.Items["attempt"] is not { } key ||
                        !await Database(ctx.HttpContext).KeyDeleteAsync(key)) ctx.Fail("Invalid login context");
                };
                options.Events.OnRemoteFailure = ctx =>
                {
                    ctx.HandleResponse();
                    ctx.Response.StatusCode = 400;
                    return ctx.Response.WriteAsync("登录请求无效，请重新登录");
                };
            });
        services.AddOptions<CookieAuthenticationOptions>("session")
            .Configure<IConnectionMultiplexer, IDataProtectionProvider,
                Microsoft.Extensions.Options.IOptionsMonitor<OpenIdConnectOptions>, TimeProvider>((o, cache, keys, options, time) =>
                o.SessionStore = new TicketCache(cache, keys, client, options, time));
    }

    private static IDatabase Database(HttpContext ctx) =>
        ctx.RequestServices.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
}
