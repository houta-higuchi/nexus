using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.Iam.HttpApi.Host;

[DependsOn(typeof(AbpAspNetCoreModule), typeof(AbpAutofacModule), typeof(IamModule))]
public class IamHostModule : AbpModule { }

public static class IamHost
{
    public static async Task Main(string[] args)
    {
        await using var app = await CreateAsync(args);
        await app.RunAsync();
    }

    public static async Task<WebApplication> CreateAsync(string[] args, IConfiguration? configuration = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        if (configuration != null) builder.Configuration.AddConfiguration(configuration);
        builder.Host.UseAutofac();
        await builder.AddApplicationAsync<IamHostModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        return app;
    }
}
