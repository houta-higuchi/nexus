using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexus.AspNetCore.Tracing;
using Nexus.Observability.Extensions;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Nexus.AspNetCore.Middleware;
using Nexus.AspNetCore.Options;
using Volo.Abp;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;
using Volo.Abp.Localization;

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
        services.AddNexusObservability(services.GetConfiguration(), services.GetHostingEnvironment().EnvironmentName);
        ApplicationServiceInterceptor.Register(services);
        services.TryAddSingleton(TimeProvider.System);
        services.ConfigureNexusTelemetry(HttpMetrics.Configure);
        var requestLog = new RequestLog();
        services.AddSingleton(requestLog);
        services.ConfigureNexusTelemetry(requestLog.Configure);
        services.ConfigureNexusTelemetry(policy =>
        {
            policy.AllowOperation("http.server");
            policy.AllowOperation("http.client");
            policy.AllowOperation("http.logout");
            policy.AllowOperation("http.oidc");
            policy.AllowOperation("http.proxy");
            policy.AllowAttribute("http.request.method", value =>
                value is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "OPTIONS" or "HEAD" or "TRACE" or "CONNECT");
            policy.AllowAttribute("http.response.status_code", value => value is long code && code is >= 100 and <= 599);
        });
        services.AddLogging(log => log
            .AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning)
            .AddFilter("Microsoft.AspNetCore.Http.Result.RedirectResult", LogLevel.Warning)
            .AddFilter("Yarp.ReverseProxy.Forwarder.HttpForwarder", LogLevel.Warning)
            .AddFilter("Volo.Abp.AspNetCore.Mvc.ExceptionHandling.AbpExceptionFilter", LogLevel.None)
            .AddFilter("Volo.Abp.Auditing.SimpleLogAuditingStore", LogLevel.None));
        services.AddOptions<TrustedClientOptions>()
            .Configure<IConfiguration>((client, config) =>
            {
                client.Fingerprint = config[TrustedClientOptions.Key];
                client.TracePeers = config.GetSection(TrustedClientOptions.TraceKey).Get<string[]>() ?? [];
            })
            .Validate(client => client.TracePeers.All(pin => pin is { Length: 64 } && pin.All(char.IsAsciiHexDigit)),
                TrustedClientOptions.TraceKey)
            .Validate(client => client.Fingerprint is null ||
                client.Fingerprint is { Length: 64 } value && value.All(char.IsAsciiHexDigit), TrustedClientOptions.Key)
            .ValidateOnStart();
        services.AddScoped<RequestContextMiddleware>();
        services.AddScoped<RequestTenantMiddleware>();
        if (!options.OrdinaryApi) return;

        services.PostConfigure<AbpLocalizationOptions>(localization =>
        {
            if (localization.Languages.Count != 0) return;
            localization.Languages.Add(new LanguageInfo("en", "en", "English"));
            localization.Languages.Add(new LanguageInfo("zh-CN", "zh-CN", "简体中文"));
        });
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
        if (options.ConfigureTenant != null)
        {
            options.ConfigureTenant(app);
            app.UseMiddleware<RequestTenantMiddleware>();
        }
        app.UseAuthorization();
        app.UseAuditing();
        app.UseUnitOfWork();
        app.MapControllers();
        app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
        if (app.Environment.IsDevelopment()) app.MapOpenApi();
    }
}
