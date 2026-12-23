using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Nexus.Redis.Connections;
using Nexus.Redis.HealthChecks;
using Nexus.Redis.Options;
using Volo.Abp.Modularity;

namespace Nexus.Redis;

public class NexusRedisModule : AbpModule
{
    public NexusRedisModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var services = context.Services;
        services.AddOptions<RedisOptions>()
            .Configure<IConfiguration>((options, configuration) =>
                options.ConnectionString = configuration.GetConnectionString("Redis"))
            .Validate(options => options.IsValid(), "Missing or invalid ConnectionStrings:Redis.")
            .ValidateOnStart();
        services.AddSingleton<RedisConnection>();
        if (services.GetConfiguration().GetValue<bool>("Nexus:Redis:HealthCheckEnabled"))
            services.AddHealthChecks().AddCheck<RedisHealthCheck>("redis", HealthStatus.Unhealthy, ["ready"]);
    }
}
