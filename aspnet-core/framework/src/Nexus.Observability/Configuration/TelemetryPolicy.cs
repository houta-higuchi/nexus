using System.Diagnostics.Metrics;
using OpenTelemetry.Metrics;

namespace Nexus.Observability.Configuration;

// 仅由宿主在构建容器前登记代码中已知的名称、单位与值域。
public sealed class TelemetryPolicy
{
    private readonly Dictionary<string, HashSet<string>> values = new Dictionary<string, HashSet<string>>();
    internal readonly HashSet<string> Operations = new HashSet<string>(StringComparer.Ordinal);
    internal readonly HashSet<string> Templates = new HashSet<string>(StringComparer.Ordinal);
    internal readonly Dictionary<string, Func<object, bool>> Attributes = new Dictionary<string, Func<object, bool>>();
    internal readonly Dictionary<string, (string Unit, string[] Keys, double[]? Bounds)> Instruments =
        new Dictionary<string, (string, string[], double[]?)>();

    public TelemetryPolicy()
    {
    }

    public void AllowOperation(string name) => Operations.Add(name);

    public void AllowLog(string template) => Templates.Add(template);

    public void AllowAttribute(string key, Func<object, bool> accepts) => Attributes[key] = accepts;

    public void AllowAttributeValue(string key, string value)
    {
        if (!values.TryGetValue(key, out var allowed))
        {
            allowed = new HashSet<string>(StringComparer.Ordinal);
            values.Add(key, allowed);
            AllowAttribute(key, item => item is string text && allowed.Contains(text));
        }
        allowed.Add(value);
    }

    public void AllowMetric(string name, string unit, string[] keys, double[]? bounds = null) =>
        Instruments[name] = (unit, keys, bounds);

    internal MetricStreamConfiguration View(Instrument instrument)
    {
        if (!Instruments.TryGetValue(instrument.Name, out var definition))
            return MetricStreamConfiguration.Drop;
        MetricStreamConfiguration view = definition.Bounds == null
            ? new MetricStreamConfiguration()
            : new ExplicitBucketHistogramConfiguration { Boundaries = definition.Bounds };
        view.TagKeys = definition.Keys;
        view.CardinalityLimit = 512;
        return view;
    }
}
