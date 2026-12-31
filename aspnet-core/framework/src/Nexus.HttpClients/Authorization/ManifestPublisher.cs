using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexus.HttpClients.Authorization;

public static class ManifestPublisher
{
    public static async Task<(string Revision, string ModuleVersion)> PublishAsync(HttpClient client,
        string application, string module, string token, JsonElement manifest, CancellationToken ct = default)
    {
        if (client.BaseAddress is not { Scheme: "https", UserInfo.Length: 0 })
            throw new InvalidOperationException("清单发布必须指定受信任的 HTTPS 目标");
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        var path = $"/authorization/v1/applications/{Segment(application)}/modules/{Segment(module)}/manifest";
        using var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = JsonContent.Create(manifest),
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) }
        };
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var receipt = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        var revision = receipt.GetProperty("revision").GetString();
        var version = receipt.GetProperty("moduleVersion").GetString();
        if (string.IsNullOrWhiteSpace(revision) || string.IsNullOrWhiteSpace(version) ||
            version != manifest.GetProperty("moduleVersion").GetString())
            throw new InvalidDataException("清单发布响应版本不匹配");
        return (revision, version);
    }

    private static string Segment(string code)
    {
        if (string.IsNullOrWhiteSpace(code) || code is "." or ".." || code.Contains('/') || code.Contains('\\'))
            throw new ArgumentException("清单归属编码无效", nameof(code));
        return Uri.EscapeDataString(code);
    }
}
