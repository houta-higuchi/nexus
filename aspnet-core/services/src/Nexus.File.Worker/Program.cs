using Nexus.Observability.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nexus.Configuration.Nacos.Extensions;
using Volo.Abp;

namespace Nexus.File.Worker;

public static class FileWorker
{
    public static async Task Main(string[] args)
    {
        using var host = await CreateAsync(args);
        await host.RunAsync();
    }

    public static async Task<IHost> CreateAsync(string[] args, IConfiguration? configuration = null,
        CancellationToken cancellationToken = default, Action<IServiceCollection>? configure = null)
    {
        var builder = Host.CreateApplicationBuilder(args);
        if (configuration != null) builder.Configuration.AddConfiguration(configuration);
        await builder.Configuration.AddNacosAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("File")))
            throw new InvalidOperationException("Required setting ConnectionStrings:File");
        builder.Services.AddNexusObservability(builder.Configuration, builder.Environment.EnvironmentName);
        builder.ConfigureContainer(builder.Services.AddAutofacServiceProviderFactory());
        await builder.Services.AddApplicationAsync<NexusFileWorkerModule>();
        configure?.Invoke(builder.Services);
        var host = builder.Build();
        await host.InitializeAsync();
        return host;
    }
}
