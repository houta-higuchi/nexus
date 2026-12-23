using Nexus.AspNetCore.Middleware;
using Nexus.AspNetCore.Options;
using Volo.Abp;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.AspNetCore;

[DependsOn(typeof(AbpAspNetCoreModule), typeof(AbpAutofacModule))]
public class NexusAspNetCoreModule : AbpModule
{
    public NexusAspNetCoreModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var services = context.Services;
        var options = services.ExecutePreConfiguredActions<NexusWebOptions>();
        services.AddSingleton(options);
        services.AddLogging(log => log
            .AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning)
            .AddFilter("Microsoft.AspNetCore.Http.Result.RedirectResult", LogLevel.Warning)
            .AddFilter("Yarp.ReverseProxy.Forwarder.HttpForwarder", LogLevel.Warning)
            .AddFilter("Volo.Abp.Auditing.SimpleLogAuditingStore", LogLevel.None));
        services.AddScoped<RequestContextMiddleware>();
        if (!options.OrdinaryApi) return;

        services.AddAuthentication();
        services.AddAuthorization();
        services.AddControllers();
        services.AddHealthChecks();
        if (services.GetHostingEnvironment().IsDevelopment()) services.AddOpenApi();
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var app = (WebApplication)context.GetApplicationBuilder();
        var options = context.ServiceProvider.GetRequiredService<NexusWebOptions>();
        app.UseMiddleware<RequestContextMiddleware>();
        app.UseMiddleware<RequestExceptionMiddleware>(options.OrdinaryApi);
        if (!options.OrdinaryApi) return;

        app.UseAbpRequestLocalization();
        app.UseRouting();
        if (options.CorsPolicy != null) app.UseCors(options.CorsPolicy);
        app.UseAuthentication();
        options.ConfigureTenant?.Invoke(app);
        app.UseAuthorization();
        app.UseAuditing();
        app.UseUnitOfWork();
        app.MapControllers();
        app.MapHealthChecks("/health");
        if (app.Environment.IsDevelopment()) app.MapOpenApi();
    }
}
