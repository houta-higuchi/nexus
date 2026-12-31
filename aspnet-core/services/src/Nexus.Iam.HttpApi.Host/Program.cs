using Nexus.DataProtection.Configuration;
using Nexus.Iam.HttpApi.Authorization;
using Nexus.HttpClients.Requests;
using Nexus.BackgroundWorkers.Configuration;
using Nexus.Configuration.Nacos.Extensions;
using Nexus.HttpClients.Configuration;
using Nexus.Iam.HttpApi.Host.BackgroundServices;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Tracing;
using Volo.Abp.EventBus.RabbitMq;
using Volo.Abp.Modularity.PlugIns;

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
        if (builder.Configuration.GetSection("Authorization:MachineExecutors").GetChildren()
            .Any(e => e["FileQaProfile"] is "issue" or "target" || e["AttachmentProfile"] is "issue" or "target" ||
                e["StatisticsProfile"] is "issue" or "target" || e["Delegation"] != null || e["TaskApi"] != null && (e["Worker"] != null || e["Source"] != null)))
            builder.AddNexusDataProtection("Nexus.Iam.UserTasks");
        builder.Host.UseAutofac();
        builder.Services.AddNexusHttpClient("AssistantTask", TimeSpan.FromSeconds(5), bufferResponse: true);
        builder.Services.AddOptions<NexusHttpClientOptions>("AssistantTask")
            .Configure<ICorrelationIdProvider, IConfiguration>((options, correlations, config) =>
            {
                Uri.TryCreate(config["Authorization:FileQa:Verification:Origin"], UriKind.Absolute, out var origin);
                options.TrustOrigin(origin, () => correlations.Get());
            });
        builder.Services.AddNexusHttpClient("AttachmentTask", TimeSpan.FromSeconds(5), bufferResponse: true);
        builder.Services.AddOptions<NexusHttpClientOptions>("AttachmentTask")
            .Configure<ICorrelationIdProvider, IConfiguration>((options, correlations, config) =>
            {
                Uri.TryCreate(config["Authorization:Attachment:Verification:Origin"], UriKind.Absolute, out var origin);
                options.TrustOrigin(origin, () => correlations.Get());
            });
        builder.Services.AddNexusHttpClient("Issuer", TimeSpan.FromSeconds(10), bufferResponse: true)
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                var settings = builder.Configuration.GetSection("Nexus:HttpClients:Issuer");
                Uri.TryCreate(builder.Configuration["Issuer"], UriKind.Absolute, out var issuer);
                return ClientCertificateTransport.Create(issuer, target => target.AbsolutePath == "/auth/session",
                    settings["ClientCertificate"], settings["ClientCertificatePassword"]);
            });
        builder.Services.AddOptions<NexusHttpClientOptions>("Issuer")
            .Configure<ICorrelationIdProvider, IConfiguration>((options, correlations, config) =>
            {
                Uri.TryCreate(config["Issuer"], UriKind.Absolute, out var issuer);
                options.TrustOrigin(issuer, () => correlations.Get());
            });
        configure?.Invoke(builder.WebHost);
        var notify = builder.Configuration.GetValue<bool>("Authorization:Notifications:Enabled");
        await builder.AddApplicationAsync<NexusIamHttpApiHostModule>(options =>
        {
            if (notify) options.PlugInSources.AddTypes(typeof(AbpEventBusRabbitMqModule));
        });
        if (notify)
            builder.Services.AddNexusPeriodicWorker<PermissionChangeJob>(options =>
                options.Period = TimeSpan.FromSeconds(5));
        // 监测服务先启动、后停止，覆盖清理任务的首轮执行和停机取消。
        builder.Services.AddNexusPeriodicWorker<AuditCleanupJob>(options =>
        {
            options.RunOnStart = true;
            options.Period = TimeSpan.FromDays(1);
            options.UseTransactionalUnitOfWork = true;
        });
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.MapControllers();
        app.MapGatewayDecisions();
        return app;
    }
}
