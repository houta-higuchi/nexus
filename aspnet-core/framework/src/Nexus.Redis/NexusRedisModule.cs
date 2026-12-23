using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Redis.HealthChecks;
using Nexus.Redis.Options;
using StackExchange.Redis;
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
        services.AddSingleton<IConnectionMultiplexer>(provider =>
            Connect(provider.GetRequiredService<IOptions<RedisOptions>>().Value,
                provider.GetRequiredService<ILogger<NexusRedisModule>>()));

        if (services.GetConfiguration().GetValue<bool>("Nexus:Redis:HealthCheckEnabled"))
        {
            services.AddHealthChecks().Add(new HealthCheckRegistration("redis",
                provider => new RedisHealthCheck(provider.GetRequiredService<IConnectionMultiplexer>),
                HealthStatus.Unhealthy, ["ready"]));
        }
    }

    private static IConnectionMultiplexer Connect(RedisOptions options, ILogger logger)
    {
        var configuration = ConfigurationOptions.Parse(options.ConnectionString!);
        configuration.IncludeDetailInExceptions = false;
        try
        {
            var connection = ConnectionMultiplexer.Connect(configuration);
            connection.ConnectionFailed += (_, failure) =>
                logger.LogWarning("Redis connection failed ({FailureType})", failure.FailureType);
            connection.ConnectionRestored += (_, _) =>
                logger.LogInformation("Redis connection restored");
            return connection;
        }
        catch (Exception error) when (error is RedisException or TimeoutException)
        {
            logger.LogWarning("Redis connection could not be established ({FailureType})", error.GetType().Name);
            throw;
        }
    }
}
