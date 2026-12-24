using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexus.BackgroundWorkers.Scheduling;
using Nexus.Observability.Extensions;

namespace Nexus.BackgroundWorkers.Configuration;

public static class PeriodicWorkerServiceCollectionExtensions
{
    public static IServiceCollection AddNexusPeriodicWorker<TJob>(this IServiceCollection services,
        Action<PeriodicWorkerOptions<TJob>>? configure = null)
        where TJob : class, IPeriodicJob
    {
        var section = $"Nexus:BackgroundWorkers:{typeof(TJob).Name}";
        var options = services.AddOptions<PeriodicWorkerOptions<TJob>>().BindConfiguration(section);
        if (configure != null) options.Configure(configure);
        options.Validate(value => value.Period.TotalMilliseconds is >= 1 and <= uint.MaxValue - 1,
            $"{section}:Period must be between 1 and {uint.MaxValue - 1} milliseconds.")
            .ValidateOnStart();

        services.ConfigureNexusTelemetry(policy => WorkerTelemetry.Configure(policy, typeof(TJob).Name));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<TJob>();
        services.AddScoped<PeriodicJobRunner<TJob>>();
        return services.AddHostedService<PeriodicWorker<TJob>>();
    }
}
