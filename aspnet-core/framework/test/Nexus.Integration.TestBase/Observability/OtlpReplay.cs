using Google.Protobuf;
using Nexus.Observability.Protocol;

namespace Nexus.Integration.TestBase.Observability;

// 仅由检查过载荷的测试显式调用。复制追踪和指标，保留原始接收端证据。
public static class OtlpReplay
{
    public static async Task SendAsync(OtlpReceiver receiver, string? scenario = null)
    {
        var port = Environment.GetEnvironmentVariable("NEXUS_TEST_OTLP_PORT");
        if (port == null) return;
        var run = Environment.GetEnvironmentVariable("NEXUS_TEST_OTLP_RUN");
        if (!Guid.TryParseExact(run, "N", out _)) throw new InvalidOperationException("Missing test run ID");
        var spans = new Traces { Resources = { receiver.Traces.Select(r => r.Clone()) } };
        var metrics = new MetricsData { Resources = { receiver.Metrics.Select(r => r.Clone()) } };
        foreach (var resource in spans.Resources.Select(r => r.Resource).Concat(metrics.Resources.Select(r => r.Resource)))
        {
            var attribute = resource.Attributes.Single(a => a.Key == "service.name").Value;
            var service = scenario == null ? attribute.Text : $"nexus-{scenario}";
            attribute.Text = $"{service}-{run}";
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
        client.BaseAddress = new Uri($"http://127.0.0.1:{ushort.Parse(port)}/v1/");
        await SendSignalAsync(client, "traces", spans, timeout.Token);
        await SendSignalAsync(client, "metrics", metrics, timeout.Token);
    }

    private static async Task SendSignalAsync(HttpClient client, string path, IMessage message, CancellationToken token)
    {
        using var content = new ByteArrayContent(message.ToByteArray());
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-protobuf");
        using var response = await client.PostAsync(path, content, token);
        response.EnsureSuccessStatusCode();
    }
}
