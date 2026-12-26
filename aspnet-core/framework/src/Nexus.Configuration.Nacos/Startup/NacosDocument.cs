using System.Text.Json;

namespace Nexus.Configuration.Nacos.Startup;

internal static class NacosDocument
{
    private static readonly HashSet<string> LocalSettings = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Nacos", "Site", "Issuer", "Home", "Api", "ClientId", "ClientSecret", "ConnectionStrings",
        "DataProtection", "KeyDirectory", "WebRoot", "ContentRoot", "Kestrel", "Urls", "Environment",
        "DiskRoot", "AccessKey", "PrivateKey", "ApiKey", "Credentials", "SigningKey", "EncryptionKey"
    };

    private static bool IsLocalSetting(string name)
    {
        var normalized = name.Replace("-", "").Replace(".", "").Replace("_", "");
        return LocalSettings.Contains(normalized) ||
            normalized.StartsWith("ASPNETCORE", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("DOTNET", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("Certificate", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("Password", StringComparison.OrdinalIgnoreCase) ||
            normalized.EndsWith("Secret", StringComparison.OrdinalIgnoreCase) ||
            normalized.EndsWith("Token", StringComparison.OrdinalIgnoreCase);
    }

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
                        !names.Add(name) || IsLocalSetting(name))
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
