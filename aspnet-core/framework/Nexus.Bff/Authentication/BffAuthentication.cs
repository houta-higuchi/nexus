using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Nexus.Bff.Endpoints;
using StackExchange.Redis;

namespace Nexus.Bff.Authentication;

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
                options.EventsType = typeof(LoginEvents);
            });
        services.AddScoped<LoginEvents>();
        services.AddScoped<BackchannelEndpoint>();
        services.AddScoped<GatewayLogout>();
        services.AddSingleton(new BffClient(client));
        services.AddSingleton<TicketCache>();
        services.AddSingleton<Microsoft.Extensions.Options.IConfigureOptions<CookieAuthenticationOptions>, TicketOptions>();
    }
}
