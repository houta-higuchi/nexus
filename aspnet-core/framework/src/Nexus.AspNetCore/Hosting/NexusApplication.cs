using Volo.Abp.Modularity;

namespace Nexus.AspNetCore.Hosting;

public static class NexusApplication
{
    public static async Task RunAsync<TModule>(string[] args) where TModule : AbpModule
    {
        var app = await CreateAsync<TModule>(args);
        await app.RunAsync();
    }

    public static async Task<WebApplication> CreateAsync<TModule>(string[] args,
        IConfiguration? settings = null, Action<IWebHostBuilder>? configure = null) where TModule : AbpModule
    {
        var builder = WebApplication.CreateBuilder(args);
        if (settings != null) builder.Configuration.AddConfiguration(settings);
        configure?.Invoke(builder.WebHost);
        builder.Host.UseAutofac();
        await builder.AddApplicationAsync<TModule>();
        var app = builder.Build();
        try
        {
            await app.InitializeApplicationAsync();
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }
}
