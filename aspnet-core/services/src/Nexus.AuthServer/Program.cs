using Nexus.Configuration.Nacos.Extensions;
using System.Security.Cryptography.X509Certificates;
using Nexus.AuthServer.Authentication;
using Nexus.AuthServer.Middleware;
using Nexus.AuthServer.Profile;
using Nexus.DataProtection.Configuration;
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
        Action<IWebHostBuilder>? configure = null, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder.WebHost);
        var config = builder.Configuration;
        if (settings != null) config.AddConfiguration(settings);
        await builder.Configuration.AddNacosAsync(cancellationToken);
        builder.Host.UseAutofac();
        await builder.AddApplicationAsync<NexusAuthServerModule>();
        builder.Logging.AddFilter("OpenIddict", LogLevel.Warning);
        var services = builder.Services;
        builder.AddNexusDataProtection("Nexus.AuthServer");
        services.AddOpenIddict().AddServer(options =>
        {
            options.SetIssuer(new Uri(config["Issuer"]!))
                .SetAuthorizationEndpointUris("connect/authorize").SetTokenEndpointUris("connect/token")
                .SetUserInfoEndpointUris("auth/session")
                .AllowClientCredentialsFlow()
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
        LoginEndpoints.Configure(services);
        builder.Services.AddScoped<AuthTransactionMiddleware>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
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
