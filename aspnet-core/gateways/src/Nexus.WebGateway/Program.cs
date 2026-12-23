using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Nexus.Bff.Authentication;
using Nexus.Bff.Endpoints;
using Nexus.WebGateway.DataProtection;
using Nexus.WebGateway.Middleware;

namespace Nexus.WebGateway;

public static class WebGateway
{
    public static async Task Main(string[] args)
    {
        await using var app = await CreateAsync(args);
        await app.RunAsync();
    }

    public static async Task<WebApplication> CreateAsync(string[] args, IConfiguration? settings = null,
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
            builder.Services.AddSingleton<IDataProtectionProvider, TestKeyProvider>();
        else protection.PersistKeysToFileSystem(new DirectoryInfo(config["KeyDirectory"]!))
            .ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(
                config["KeyCertificate"]!, config["KeyCertificatePassword"]));
        builder.Host.UseAutofac();
        await builder.AddApplicationAsync<NexusWebGatewayModule>();
        builder.AddBff(site);
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.UseMiddleware<GatewayRequestMiddleware>(home);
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
