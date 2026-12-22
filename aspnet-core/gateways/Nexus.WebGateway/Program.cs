using System.Text.Json;
using Nexus.Bff;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;

public static class WebGateway
{
    public static Task Main(string[] args) => Create(args).RunAsync();

    public static WebApplication Create(string[] args, IConfiguration? settings = null,
        Action<IWebHostBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder.WebHost);
        if (settings != null) builder.Configuration.AddConfiguration(settings);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        var site = builder.Configuration["Site"] ?? "IAM";
        if (!System.Text.RegularExpressions.Regex.IsMatch(site, @"\A[A-Za-z][A-Za-z0-9_-]{0,63}\z"))
            throw new InvalidOperationException("Invalid gateway site");
        var home = new Uri(builder.Configuration[site + ":Home"]!);
        if (home.Scheme != "https" || home.AbsolutePath != "/" || home.Query + home.Fragment + home.UserInfo != "")
            throw new InvalidOperationException("Gateway home must be an HTTPS origin");
        var config = builder.Configuration;
        var protection = builder.Services.AddDataProtection().SetApplicationName("Nexus.WebGateway." + site);
        if (builder.Environment.IsEnvironment("Testing"))
            builder.Services.AddSingleton<IDataProtectionProvider>(sp =>
                sp.GetService<EphemeralDataProtectionProvider>() ?? new EphemeralDataProtectionProvider());
        else protection.PersistKeysToFileSystem(new DirectoryInfo(config["KeyDirectory"]!))
            .ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(
                config["KeyCertificate"]!, config["KeyCertificatePassword"]));
        builder.Services.AddHttpForwarder();
        builder.AddBff(site);
        var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            var request = ctx.Request;
            if (!request.IsHttps || !string.Equals(request.Host.Value, home.Authority, StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 400;
                return;
            }
            if (request.Path != BackchannelEndpoint.Path && !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) &&
                (request.Headers.Origin != home.GetLeftPart(UriPartial.Authority) ||
                 request.Headers["X-Nexus-CSRF"] != "1"))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            try
            {
                await next();
            }
            catch (Exception error) when (!ctx.Response.HasStarted && !ctx.RequestAborted.IsCancellationRequested &&
                error is StackExchange.Redis.RedisException or TimeoutException or HttpRequestException
                    or OperationCanceledException or JsonException)
            {
                ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                ctx.Response.Headers.CacheControl = "no-store";
            }
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseAuthentication();
        app.MapBff(site);
        app.MapGet("/bff/profile", () => Results.Redirect(new Uri(new Uri(config["Issuer"]!), "/profile").AbsoluteUri));
        app.MapGet("/bff/portal", () => Results.Redirect(config["Issuer"]!));
        if (site == "File")
        {
            app.MapGet("/bff/user/workbench", (HttpContext ctx) =>
            {
                var user = (JsonElement)ctx.Items["user"]!;
                var grants = user.GetProperty("permissions").EnumerateArray();
                if (!grants.Any(g => g.GetString() == "File.Workbench")) return Results.StatusCode(403);
                return Results.Ok(new { username = user.GetProperty("userName") });
            });
        }
        return app;
    }
}
