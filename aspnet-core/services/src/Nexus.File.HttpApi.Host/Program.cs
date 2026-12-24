using Nexus.Configuration.Nacos.Extensions;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;

namespace Nexus.File.HttpApi.Host;

public static class FileHost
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
        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("File")))
            throw new InvalidOperationException("Required setting ConnectionStrings:File");
        builder.Host.UseAutofac();
        configure?.Invoke(builder.WebHost);
        await builder.AddApplicationAsync<NexusFileHttpApiHostModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        return app;
    }
}
