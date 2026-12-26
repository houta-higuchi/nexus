using System.Globalization;
using System.Text.Json;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Manifests;

internal sealed class ManifestRoute
{
    private readonly string _method;
    private readonly (string Type, string Value)[] _segments;
    private readonly string? _source;
    private readonly string? _name;
    private readonly string? _value;

    private ManifestRoute(JsonElement route)
    {
        _method = route.GetProperty("method").GetString()!;
        var path = route.GetProperty("path").GetString()!;
        if (path.IndexOfAny(['\\', '#', '?', '%']) >= 0) Invalid();
        var parts = path == "/" ? Array.Empty<string>() : path[1..].Split('/');
        _segments = new (string, string)[parts.Length];
        var parameters = new Dictionary<string, int>();
        var typed = route.TryGetProperty("parameterTypes", out var types);
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part is "" or "." or ".." || part.Any(char.IsWhiteSpace)) Invalid();
            if (!part.StartsWith('{') || !part.EndsWith('}'))
            {
                if (part.Contains('{') || part.Contains('}')) Invalid();
                _segments[i] = ("literal", part);
                continue;
            }

            var tokens = part[1..^1].Split(':');
            var key = tokens[0];
            if (tokens.Length > 2 || key.Length == 0 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')
                || !parameters.TryAdd(key, i)) Invalid();
            var declared = typed && types.TryGetProperty(key, out var type) ? type.GetString() : null;
            var constraint = tokens.Length == 1 ? declared ?? "segment" : tokens[1] switch
            {
                "guid" or "uuid" => "uuid",
                "int" or "long" or "integer" => "integer",
                _ => throw new BusinessException(IamErrorCodes.InvalidRequest)
            };
            if (declared != null && declared != constraint) Invalid();
            _segments[i] = (constraint, key);
        }
        if (typed && types.EnumerateObject().Any(p => !parameters.ContainsKey(p.Name))) Invalid();
        if (!route.TryGetProperty("selector", out var selector)) return;
        _source = selector.GetProperty("source").GetString();
        _name = selector.GetProperty("name").GetString()!;
        _value = selector.GetProperty("value").GetString()!;
        if (_source == "path")
        {
            if (!parameters.TryGetValue(_name, out var index) || _value.Contains('/') ||
                !Matches(_segments[index], _value)) Invalid();
            _segments[index] = ("literal", _value);
        }
    }

    public static void Check(IEnumerable<JsonElement> modules)
    {
        var routes = new List<ManifestRoute>();
        foreach (var manifest in modules)
        {
            if (manifest.ValueKind != JsonValueKind.Object || !manifest.TryGetProperty("apis", out var apis)
                || apis.ValueKind != JsonValueKind.Array) throw new BusinessException(IamErrorCodes.InvalidRequest);
            foreach (var api in apis.EnumerateArray())
            {
                if (api.ValueKind != JsonValueKind.Object) Invalid();
                ManifestPolicy.Routes(api);
                foreach (var route in api.GetProperty("routes").EnumerateArray())
                {
                    var next = new ManifestRoute(route);
                    if (routes.Any(next.Overlaps)) throw new BusinessException(ManifestErrorCodes.Route);
                    routes.Add(next);
                }
            }
        }
    }

    private bool Overlaps(ManifestRoute other)
    {
        if (_method != other._method || _segments.Length != other._segments.Length) return false;
        if (_source is "query" or "json" && _source == other._source && _name == other._name &&
            !string.Equals(_value, other._value, StringComparison.OrdinalIgnoreCase)) return false;
        for (var i = 0; i < _segments.Length; i++)
        {
            var left = _segments[i];
            var right = other._segments[i];
            if (left.Type == "literal" ? !Matches(right, left.Value) :
                right.Type == "literal" ? !Matches(left, right.Value) :
                left.Type != right.Type && left.Type != "segment" && right.Type != "segment") return false;
        }
        return true;
    }

    private static bool Matches((string Type, string Value) segment, string value) => segment.Type switch
    {
        "literal" => string.Equals(segment.Value, value, StringComparison.OrdinalIgnoreCase),
        "uuid" => Guid.TryParseExact(value, "D", out _),
        "integer" => long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
        _ => true
    };

    private static void Invalid() => throw new BusinessException(IamErrorCodes.InvalidRequest);
}
