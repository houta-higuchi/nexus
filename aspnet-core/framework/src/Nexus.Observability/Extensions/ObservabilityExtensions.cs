using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Observability.Configuration;
using Nexus.Observability.Export;
using Nexus.Observability.PostgreSql;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Nexus.Observability.Extensions;

public static class ObservabilityExtensions
{
    public static IServiceCollection ConfigureNexusTelemetry(this IServiceCollection services,
        Action<TelemetryPolicy> configure)
    {
        configure(Policy(services));
        return services;
    }

    private static TelemetryPolicy Policy(IServiceCollection services)
    {
        var descriptor = services.FirstOrDefault(item => item.ServiceType == typeof(TelemetryPolicy));
        if (descriptor?.ImplementationInstance is TelemetryPolicy existing) return existing;
        var policy = new TelemetryPolicy();
        services.AddSingleton(policy);
        return policy;
    }

    public static IServiceCollection AddNexusObservability(this IServiceCollection services,
        IConfiguration configuration, string? environmentName = null)
    {
        if (services.Any(item => item.ServiceType == typeof(IOptions<ObservabilityOptions>))) return services;
        var options = new ObservabilityOptions(configuration);
        services.AddSingleton(Options.Create(options));
        var host = new TelemetryHost();
        services.AddSingleton(host);
        services.Configure<LoggerFilterOptions>(filters =>
        {
            // 同一类别的显式配置优先。SQL 即使在命令失败时也可能包含参数或原文。
            filters.Rules.Insert(0, new LoggerFilterRule(null, "Microsoft", LogLevel.Warning, null));
            filters.Rules.Insert(0, new LoggerFilterRule(null, "Volo.Abp", LogLevel.Warning, null));
            filters.Rules.Add(new LoggerFilterRule(null, "Npgsql.Command", LogLevel.None, null));
            filters.Rules.Add(new LoggerFilterRule(null, "Microsoft.EntityFrameworkCore.Database.Command", LogLevel.None, null));
        });
        if (!options.Enabled) return services;

        var diagnostics = new ExportDiagnostics(options.ServiceName);
        services.AddSingleton(diagnostics);
        services.AddSingleton<IHostedService>(_ => diagnostics);
        services.AddSingleton<IHostedService>(_ => host);
        var policy = Policy(services);
        PostgreSqlCommands.Configure(policy);
        RedisPolicy.Configure(policy, options.Redis);
        environmentName ??= services.LastOrDefault(s => s.ServiceType == typeof(IHostEnvironment))
            ?.ImplementationInstance is IHostEnvironment environment
                ? environment.EnvironmentName
                : configuration[HostDefaults.EnvironmentKey] ?? Environments.Production;
        var instance = Guid.NewGuid().ToString("N");
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown";
        var builder = services.AddOpenTelemetry().ConfigureResource(resource => resource
            .AddService(options.ServiceName, "nexus", version, serviceInstanceId: instance)
            .AddAttributes([new("deployment.environment.name", environmentName)]));
        if (options.Tracing)
        {
            builder.WithTracing(tracing =>
            {
                var exporter = new OtlpExporterOptions();
                Configure(exporter, diagnostics.Traces);
                if (options.PostgreSql) tracing.AddSource("Npgsql");
                tracing.AddSource("Nexus.*")
                    .SetSampler(new HostSampler(host, options.SamplingRatio))
                    .AddProcessor(new HostActivityProcessor(host, new OtlpTraceExporter(exporter), diagnostics.Traces));
            });
        }
        if (options.Metrics)
        {
            RuntimeMetrics.Configure(policy);
            var meter = "nexus-host-" + instance;
            services.AddSingleton<IHostedService>(_ => new HostMetrics(host, policy, meter, diagnostics));
            services.AddSingleton<IHostedService>(_ => new PostgreSqlCommands(host));
            services.AddSingleton<IHostedService>(_ =>
                new RuntimeMetrics(host, TimeSpan.FromSeconds(options.ExportIntervalSeconds)));
            builder.WithMetrics(metrics => metrics.AddMeter(meter).AddView(policy.View)
                .AddOtlpExporter("metrics", (exporter, reader) =>
                {
                    Configure(exporter, diagnostics.Metrics);
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds =
                        options.ExportIntervalSeconds * 1000;
                }));
        }
        if (options.Logging)
        {
            var frameworkLevel = options.MinimumLevel < LogLevel.Warning ? LogLevel.Warning : options.MinimumLevel;
            services.AddLogging(log => log
                .AddFilter<OpenTelemetryLoggerProvider>(null, options.MinimumLevel)
                .AddFilter<OpenTelemetryLoggerProvider>("Microsoft", frameworkLevel)
                .AddFilter<OpenTelemetryLoggerProvider>("Volo.Abp", frameworkLevel)
                .AddFilter<OpenTelemetryLoggerProvider>("Npgsql.Command", LogLevel.None)
                .AddFilter<OpenTelemetryLoggerProvider>("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.None));
            builder.WithLogging(log =>
            {
                var exporter = new OtlpExporterOptions();
                Configure(exporter, diagnostics.Logs);
                log.AddProcessor(new HostLogProcessor(new OtlpLogExporter(exporter), diagnostics.Logs));
            });
        }
        return services;

        void Configure(OtlpExporterOptions exporter, SignalDiagnostics signal)
        {
            var grpc = options.Protocol == OtlpExportProtocol.Grpc;
            exporter.Protocol = options.Protocol;
            exporter.Endpoint = grpc ? options.Endpoint! :
                new Uri(options.Endpoint!.AbsoluteUri.TrimEnd('/') + "/v1/" + signal.Signal);
            exporter.Compression = OtlpExportCompression.None;
            exporter.TimeoutMilliseconds = ExportDiagnostics.TimeoutMilliseconds;
            exporter.HttpClientFactory = () => new HttpClient(new OtlpHandler(policy, signal, grpc, diagnostics.Shutdown))
            {
                Timeout = TimeSpan.FromMilliseconds(ExportDiagnostics.TimeoutMilliseconds)
            };
        }
    }
}
