using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Exporter;

namespace Nexus.Observability.Configuration;

public sealed class ObservabilityOptions
{
    private const string Prefix = "Nexus:Observability:";
    private readonly bool enabled;
    private readonly string serviceName = "";
    private readonly Uri? endpoint;
    private readonly OtlpExportProtocol protocol;
    private readonly bool tracing;
    private readonly bool metrics;
    private readonly bool logging;
    private readonly double samplingRatio;
    private readonly LogLevel minimumLevel;
    private readonly int exportIntervalSeconds;
    private readonly bool applicationServices;
    private readonly bool postgreSql;
    private readonly bool redis;
    private readonly bool backgroundWorkers;

    internal ObservabilityOptions(IConfiguration configuration)
    {
        enabled = Switch("Enabled", false);
        if (!enabled) return;
        serviceName = Read("ServiceName") ?? "";
        if (!Regex.IsMatch(serviceName, @"\Anexus-[a-z0-9][a-z0-9-]{0,119}\z"))
            throw Invalid("ServiceName");

        if (!Uri.TryCreate(Read("Otlp:Endpoint"), UriKind.Absolute, out endpoint)
            || endpoint.Scheme is not ("http" or "https")
            || endpoint.UserInfo + endpoint.Query + endpoint.Fragment != string.Empty)
            throw Invalid("Otlp:Endpoint");
        protocol = Choice("Otlp:Protocol", OtlpExportProtocol.Grpc);
        tracing = Switch("Tracing:Enabled");
        metrics = Switch("Metrics:Enabled");
        logging = Switch("Logging:Enabled");
        applicationServices = Switch("Tracing:ApplicationServices");
        postgreSql = Switch("Tracing:PostgreSql");
        redis = Switch("Tracing:Redis");
        backgroundWorkers = Switch("Tracing:BackgroundWorkers");
        minimumLevel = Choice("Logging:MinimumLevel", LogLevel.Information);
        if (!double.TryParse(Read("Tracing:SamplingRatio") ?? "1", NumberStyles.Float, CultureInfo.InvariantCulture,
                out samplingRatio) || !double.IsFinite(samplingRatio) || samplingRatio is < 0 or > 1)
            throw Invalid("Tracing:SamplingRatio");
        if (!int.TryParse(Read("Metrics:ExportIntervalSeconds") ?? "15", NumberStyles.None,
                CultureInfo.InvariantCulture, out exportIntervalSeconds)
            || exportIntervalSeconds is < 1 or > int.MaxValue / 1000)
            throw Invalid("Metrics:ExportIntervalSeconds");

        string? Read(string key) => configuration[Prefix + key];
        bool Switch(string key, bool fallback = true) => Read(key) is not { } value ? fallback :
            bool.TryParse(value, out var result) ? result : throw Invalid(key);
        T Choice<T>(string key, T fallback) where T : struct, Enum => Read(key) is not { } value ? fallback :
            Enum.GetNames<T>().Contains(value, StringComparer.OrdinalIgnoreCase)
                ? Enum.Parse<T>(value, true) : throw Invalid(key);
        static InvalidOperationException Invalid(string key) => new InvalidOperationException(Prefix + key);
    }

    public bool Enabled { get { return enabled; } }
    public string ServiceName { get { return serviceName; } }
    public Uri? Endpoint { get { return endpoint; } }
    public OtlpExportProtocol Protocol { get { return protocol; } }
    public bool Tracing { get { return tracing; } }
    public bool Metrics { get { return metrics; } }
    public bool Logging { get { return logging; } }
    public double SamplingRatio { get { return samplingRatio; } }
    public LogLevel MinimumLevel { get { return minimumLevel; } }
    public int ExportIntervalSeconds { get { return exportIntervalSeconds; } }
    public bool ApplicationServices { get { return applicationServices; } }
    public bool PostgreSql { get { return postgreSql; } }
    public bool Redis { get { return redis; } }
    public bool BackgroundWorkers { get { return backgroundWorkers; } }
}
