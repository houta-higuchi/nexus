using System.Text.Json;

namespace Nexus.Configuration.Nacos.Startup;

internal static class NacosDocument
{
    internal static Dictionary<string, string?> Parse(string content)
    {
        using var document = JsonDocument.Parse(content);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        Visit(document.RootElement, null, values);
        return values;
    }

    private static void Visit(JsonElement element, string? path, Dictionary<string, string?> values)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                // 只允许嵌套对象表示层级，同名的非叶子节点也会产生歧义。
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in element.EnumerateObject())
                {
                    var name = property.Name;
                    if (string.IsNullOrWhiteSpace(name) || name.Contains(':') || name.Contains("__") ||
                        !names.Add(name) || path == null && name.Equals("Nacos", StringComparison.OrdinalIgnoreCase))
                        throw new JsonException();
                    Visit(property.Value, path == null ? name : $"{path}:{name}", values);
                }
                if (path != null && names.Count == 0) values.Add(path, null);
                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                    Visit(item, $"{path}:{index++}", values);
                if (index == 0) values.Add(path!, string.Empty);
                break;
            default:
                values.Add(path!, element.ValueKind == JsonValueKind.Null ? null : element.ToString());
                break;
        }
    }
}
