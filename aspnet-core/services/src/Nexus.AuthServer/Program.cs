using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexus.AuthServer.Authentication;
using Nexus.AuthServer.Middleware;
using Nexus.AuthServer.Profile;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;

namespace Nexus.AuthServer;

public static class AuthServer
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
        var config = builder.Configuration;
        if (settings != null) config.AddConfiguration(settings);
        builder.Host.UseAutofac();
        await builder.AddApplicationAsync<NexusAuthServerModule>();
        builder.Logging.AddFilter("OpenIddict", LogLevel.Warning)
            .AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        var services = builder.Services;
        services.TryAddSingleton(TimeProvider.System);
        var protection = services.AddDataProtection().SetApplicationName("Nexus.AuthServer");
        services.AddOpenIddict().AddServer(options =>
        {
            options.SetIssuer(new Uri(config["Issuer"]!))
                .SetAuthorizationEndpointUris("connect/authorize").SetTokenEndpointUris("connect/token")
                .SetUserInfoEndpointUris("auth/session")
                .AllowAuthorizationCodeFlow().AllowRefreshTokenFlow().RequireProofKeyForCodeExchange()
                .DisableAccessTokenEncryption()
                .SetAuthorizationCodeLifetime(TimeSpan.FromMinutes(1))
                .SetAccessTokenLifetime(TimeSpan.FromMinutes(15))
                .SetRefreshTokenLifetime(TimeSpan.FromHours(8));
            options.UseAspNetCore().EnableAuthorizationEndpointPassthrough().EnableTokenEndpointPassthrough()
                .EnableUserInfoEndpointPassthrough();
            if (builder.Environment.IsEnvironment("Testing"))
                options.AddEphemeralEncryptionKey().AddEphemeralSigningKey();
            else
            {
                X509Certificate2 Load(string key) =>
                    X509CertificateLoader.LoadPkcs12FromFile(config[key]!, config[key + "Password"]);
                options.AddEncryptionCertificate(Load("EncryptionCertificate"))
                    .AddSigningCertificate(Load("SigningCertificate"));
            }
        });
        if (builder.Environment.IsEnvironment("Testing")) protection.UseEphemeralDataProtectionProvider();
        else protection.PersistKeysToFileSystem(new DirectoryInfo(config["KeyDirectory"]!))
            .ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(
                config["KeyCertificate"]!, config["KeyCertificatePassword"]));
        LoginEndpoints.Configure(services);
        builder.Services.AddScoped<AuthCorrelationMiddleware>();
        builder.Services.AddScoped<AuthTransactionMiddleware>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.UseMiddleware<AuthCorrelationMiddleware>();
        app.UseStaticFiles();
        app.MapFallbackToFile("/", "index.html");
        app.MapFallbackToFile("/login", "index.html");
        app.MapFallbackToFile("/profile", "index.html");
        app.UseMiddleware<AuthTransactionMiddleware>();
        app.UseAuthentication();
        LoginEndpoints.Map(app);
        ProfileEndpoints.Map(app);
        return app;
    }
}
