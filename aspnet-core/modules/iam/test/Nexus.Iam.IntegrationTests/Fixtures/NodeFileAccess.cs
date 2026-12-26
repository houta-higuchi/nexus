using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

// 每次调用启动独立的 Node 进程。标准输入输出只用于传送一次 HTTP 交互，不回显凭据。
internal static class NodeFileAccess
{
    public static async Task<JsonElement> CallAsync(HttpClient host, string operation, object config, object input,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "Nexus.slnx"))) root = root.Parent;
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.Combine(root!.Parent!.FullName, "nodejs", "packages", "file-access"),
            ArgumentList = { "test/iam-host.mjs" },
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        using var child = Process.Start(start)!;
        try
        {
            var origin = host.BaseAddress!.GetLeftPart(UriPartial.Authority);
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { origin, operation, config, input }));
            var frame = await ReadAsync();
            var path = operation == "machineToken" ? "/connect/token" : "/authorization/v1/decisions";
            Assert.Equal(origin + path, frame.GetProperty("url").GetString());
            Assert.Equal("POST", frame.GetProperty("method").GetString());
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            request.Content = new ByteArrayContent(Convert.FromBase64String(frame.GetProperty("body").GetString()!));
            foreach (var header in frame.GetProperty("headers").EnumerateObject())
                if (!request.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString()))
                    request.Content.Headers.Add(header.Name, header.Value.GetString());
            using var response = await host.SendAsync(request, ct);
            Assert.Equal(expected, response.StatusCode);
            var headers = response.Headers.Concat(response.Content.Headers)
                .ToDictionary(h => h.Key, h => string.Join(", ", h.Value));
            var body = await response.Content.ReadAsByteArrayAsync(ct);
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { status = (int)response.StatusCode, headers, body }));
            child.StandardInput.Close();
            var result = await ReadAsync();
            await child.WaitForExitAsync(ct);
            Assert.Equal(0, child.ExitCode);
            return result.GetProperty("value");
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }

        async Task<JsonElement> ReadAsync()
        {
            var line = await child.StandardOutput.ReadLineAsync(ct);
            return JsonSerializer.Deserialize<JsonElement>(line ?? throw new IOException("Node 联调进程未返回预期数据"));
        }
    }
}
