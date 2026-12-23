using Nexus.AuthServer.Logout;
using Nexus.AuthServer.Profile;
using OpenIddict.Server.AspNetCore;

namespace Nexus.AuthServer.Authentication;

internal static class LoginEndpoints
{
    internal const string Scheme = OpenIddictServerAspNetCoreDefaults.AuthenticationScheme;
    internal const string Cookie = "Nexus.Login";
    internal class Credentials
    {
        private readonly string _userName;
        private readonly string _password;
        private readonly string? _returnUrl;
        private readonly string? _newPassword;

        public Credentials(string userName, string password, string? returnUrl, string? newPassword)
        {
            _userName = userName;
            _password = password;
            _returnUrl = returnUrl;
            _newPassword = newPassword;
        }

        public string UserName
        {
            get { return _userName; }
        }

        public string Password
        {
            get { return _password; }
        }

        public string? ReturnUrl
        {
            get { return _returnUrl; }
        }

        public string? NewPassword
        {
            get { return _newPassword; }
        }
    }

    internal static void Configure(IServiceCollection services)
    {
        services.AddSingleton<LoginLimits>();
        services.AddScoped<BackchannelLogout>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<SessionHandler>();
        services.AddScoped<AuthorizationHandler>();
        services.AddScoped<ProfileEndpoints>();
        services.AddHttpClient("logout", client => client.Timeout = TimeSpan.FromSeconds(4))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.SecurePolicy = CookieSecurePolicy.Always; });
        services.AddAuthentication().AddCookie(Cookie, o =>
        {
            o.Cookie.Name = "__Host-Nexus.Auth";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = false;
        });
    }

    internal static void Map(WebApplication app)
    {
        app.MapGet("/auth/session", (SessionHandler handler, HttpContext ctx, string application, bool? listApps, int? page) =>
            handler.SessionAsync(ctx, application, listApps, page));
        app.MapPost("/auth/session", (SessionHandler handler, HttpContext ctx, string application) =>
            handler.LogoutAsync(ctx, application));
        app.MapGet("/auth/apps", (SessionHandler handler, HttpContext ctx, int? page) => handler.AppsAsync(ctx, page));
        app.MapGet("/auth/context", (LoginHandler handler, string? returnUrl, HttpContext ctx) =>
            handler.ContextAsync(returnUrl, ctx));
        app.MapPost("/auth/login", (LoginHandler handler, Credentials input, HttpContext ctx) => handler.LoginAsync(input, ctx));
        app.MapPost("/connect/token", (AuthorizationHandler handler, HttpContext ctx) => handler.ExchangeAsync(ctx));
        app.MapGet("/connect/authorize", (AuthorizationHandler handler, HttpContext ctx) => handler.AuthorizeAsync(ctx));
    }
}
