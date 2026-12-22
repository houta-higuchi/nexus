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
        var home = new Uri(builder.Configuration["IAM:Home"]!);
        var config = builder.Configuration;
        var protection = builder.Services.AddDataProtection().SetApplicationName("Nexus.WebGateway");
        if (builder.Environment.IsEnvironment("Testing"))
            builder.Services.AddSingleton<IDataProtectionProvider>(sp =>
                sp.GetService<EphemeralDataProtectionProvider>() ?? new EphemeralDataProtectionProvider());
        else protection.PersistKeysToFileSystem(new DirectoryInfo(config["KeyDirectory"]!))
            .ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(
                config["KeyCertificate"]!, config["KeyCertificatePassword"]));
        builder.Services.AddHttpForwarder();
        builder.AddBff("IAM");
        var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            var request = ctx.Request;
            if (!request.IsHttps || !string.Equals(request.Host.Value, home.Authority, StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 400;
                return;
            }
            if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) &&
                (request.Headers.Origin != home.GetLeftPart(UriPartial.Authority) ||
                 request.Headers["X-Nexus-CSRF"] != "1"))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            await next();
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseAuthentication();
        app.MapBff("IAM");
        return app;
    }
}
