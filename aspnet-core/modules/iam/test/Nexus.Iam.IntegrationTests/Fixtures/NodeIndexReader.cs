using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal static class NodeIndexReader
{
    public static async Task<JsonElement> ReadAsync(HttpClient auth, HttpClient gateway, string secret, Guid fileId,
        Guid versionId, Func<Task>? beforeContent = null)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "Nexus.slnx"))) root = root.Parent;
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.Combine(root!.Parent!.FullName, "nodejs", "modules", "knowledge", "core"),
            ArgumentList = { "test/index-machine-host.mjs" },
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        using var child = Process.Start(start)!;
        try
        {
            var origin = gateway.BaseAddress!.GetLeftPart(UriPartial.Authority);
            var issuer = auth.BaseAddress!.GetLeftPart(UriPartial.Authority);
            var config = new { origin, issuer, clientId = "version-index", secret, maxBytes = 1024 };
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { config, target = new { fileId, versionId } }));
            var path = $"/api/file/files/{fileId}/versions/{versionId}/index/";
            foreach (var url in new[] { issuer + "/connect/token", origin + path + "metadata", origin + path + "content" })
            {
                var frame = await ReadAsync();
                var token = url.StartsWith(issuer, StringComparison.Ordinal);
                Assert.Equal(url, frame.GetProperty("url").GetString());
                Assert.Equal(token ? "POST" : "GET", frame.GetProperty("method").GetString());
                using var request = new HttpRequestMessage(token ? HttpMethod.Post : HttpMethod.Get, url);
                if (token) request.Content = new ByteArrayContent(Convert.FromBase64String(frame.GetProperty("body").GetString()!));
                foreach (var header in frame.GetProperty("headers").EnumerateObject())
                    if (!request.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString()))
                        request.Content!.Headers.Add(header.Name, header.Value.GetString());
                if (!token) Assert.True(request.Headers.Authorization?.Scheme == "Bearer");
                if (url.EndsWith("/content", StringComparison.Ordinal) && beforeContent != null) await beforeContent();
                using var response = await (token ? auth : gateway).SendAsync(request, ct);
                var headers = response.Headers.Concat(response.Content.Headers)
                    .ToDictionary(h => h.Key, h => string.Join(", ", h.Value));
                var body = await response.Content.ReadAsByteArrayAsync(ct);
                await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { status = (int)response.StatusCode, headers, body }));
            }
            child.StandardInput.Close();
            var result = await ReadAsync();
            await child.WaitForExitAsync(ct);
            Assert.Equal(0, child.ExitCode);
            return result;
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }

        async Task<JsonElement> ReadAsync()
        {
            var line = await child.StandardOutput.ReadLineAsync(ct);
            return JsonSerializer.Deserialize<JsonElement>(line ?? throw new IOException("Node 索引联调进程未返回预期数据"));
        }
    }
}
