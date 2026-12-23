using Nexus.Configuration.Nacos.Extensions;
using Nexus.Iam.HttpApi.Host.BackgroundServices;
using Nexus.Iam.HttpApi.Host.Middleware;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;

namespace Nexus.Iam.HttpApi.Host;

public static class IamHost
{
    public static async Task Main(string[] args)
    {
        await using var app = await CreateAsync(args);
        await app.RunAsync();
    }

    public static async Task<WebApplication> CreateAsync(string[] args, IConfiguration? configuration = null,
        Action<IWebHostBuilder>? configure = null, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(args);
        if (configuration != null) builder.Configuration.AddConfiguration(configuration);
        await builder.Configuration.AddNacosAsync(cancellationToken);
        builder.Host.UseAutofac();
        builder.Services.AddScoped<AuditCleanupJob>();
        builder.Services.AddHostedService<AuditCleanup>();
        builder.Services.AddHttpClient("Issuer", client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        configure?.Invoke(builder.WebHost);
        await builder.AddApplicationAsync<NexusIamHttpApiHostModule>();
        builder.Services.AddScoped<IamCorrelationMiddleware>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.UseMiddleware<IamCorrelationMiddleware>();
        app.MapControllers();
        return app;
    }
}
