using System.Buffers.Binary;
using Google.Protobuf;
using Google.Protobuf.Collections;
using Nexus.Observability.Configuration;
using Nexus.Observability.Protocol;

namespace Nexus.Observability.Export;

// SDK 生成完整 OTLP 消息后，仅将已知字段重新编码。未知字段（包括事件、链接、
// 异常正文、exemplar 和作用域标签）默认丢弃。解析失败时不发送原始内容。
internal sealed class OtlpHandler : DelegatingHandler
{
    private readonly TelemetryPolicy policy;
    private readonly SignalDiagnostics signal;
    private readonly bool grpc;
    private readonly CancellationToken shutdown;

    public OtlpHandler(TelemetryPolicy policy, SignalDiagnostics signal, bool grpc, CancellationToken shutdown)
        : base(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ActivityHeadersPropagator = null })
    {
        this.policy = policy;
        this.signal = signal;
        this.grpc = grpc;
        this.shutdown = shutdown;
    }

    // OTLP/HTTP 通过 Send 导出，gRPC 通过 SendAsync 导出，两条路径共用同一过滤逻辑。
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken token)
    {
        using var content = request.Content!;
        using var buffer = new MemoryStream();
        content.CopyTo(buffer, null, token);
        var count = Replace(request, buffer.ToArray());
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token, shutdown);
        long? rejected = null;
        HttpResponseMessage? response = null;
        try
        {
            response = base.Send(request, limit.Token);
            // SDK 的同步 HTTP 导出入口也要在同一个取消期限内读完响应。
            rejected = ReadRejectionsAsync(response, limit.Token).GetAwaiter().GetResult();
            return response;
        }
        finally
        {
            if (rejected == null) response?.Dispose();
            signal.Complete(rejected == 0, rejected is >= 0 ? rejected.Value : count);
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        using var content = request.Content!;
        var count = Replace(request, await content.ReadAsByteArrayAsync(token));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token, shutdown);
        long? rejected = null;
        HttpResponseMessage? response = null;
        try
        {
            response = await base.SendAsync(request, limit.Token).ConfigureAwait(false);
            rejected = await ReadRejectionsAsync(response, limit.Token).ConfigureAwait(false);
            return response;
        }
        finally
        {
            if (rejected == null) response?.Dispose();
            signal.Complete(rejected == 0, rejected is >= 0 ? rejected.Value : count);
        }
    }

    private async Task<long> ReadRejectionsAsync(HttpResponseMessage response, CancellationToken token)
    {
        await response.Content.LoadIntoBufferAsync(65536, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || grpc &&
            (!(response.TrailingHeaders.TryGetValues("grpc-status", out var status) ||
               response.Headers.TryGetValues("grpc-status", out status)) || !status.SequenceEqual(["0"])))
            return -1;
        var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        if (grpc && (bytes.Length < 5 || bytes[0] != 0 ||
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(1)) != bytes.Length - 5))
            throw new InvalidDataException();
        var result = ExportResponse.Parser.WithDiscardUnknownFields(true).ParseFrom(bytes.AsSpan(grpc ? 5 : 0));
        return result.PartialSuccess?.Rejected ?? 0;
    }

    private int Replace(HttpRequestMessage request, byte[] bytes)
    {
        var content = request.Content!;
        if (grpc && (bytes.Length < 5 || bytes[0] != 0 ||
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(1)) != bytes.Length - 5))
            throw new InvalidDataException();
        var input = bytes.AsSpan(grpc ? 5 : 0);
        IMessage filtered = signal.Signal switch
        {
            "traces" => Filter(Traces.Parser.WithDiscardUnknownFields(true).ParseFrom(input)),
            "logs" => Filter(Logs.Parser.WithDiscardUnknownFields(true).ParseFrom(input)),
            "metrics" => Filter(MetricsData.Parser.WithDiscardUnknownFields(true).ParseFrom(input)),
            _ => throw new InvalidDataException()
        };
        var length = filtered.CalculateSize();
        var output = new byte[length + (grpc ? 5 : 0)];
        if (grpc) BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(1), length);
        filtered.WriteTo(output.AsSpan(grpc ? 5 : 0));
        request.Content = new ByteArrayContent(output);
        request.Content.Headers.ContentType = content.Headers.ContentType;
        return filtered switch
        {
            Traces traces => traces.Resources.Sum(r => r.Scopes.Sum(s => s.Spans.Count)),
            Logs logs => logs.Resources.Sum(r => r.Scopes.Sum(s => s.Logs.Count)),
            _ => 1
        };
    }

    private Traces Filter(Traces data)
    {
        foreach (var group in data.Resources)
        {
            Filter(group.Resource);
            foreach (var scope in group.Scopes)
            {
                scope.Scope = new Scope { Name = "Nexus" };
                signal.Dequeue(scope.Spans.Count);
                Retain(scope.Spans, span => policy.Operations.Contains(span.Name));
                foreach (var span in scope.Spans) Filter(span.Attributes);
            }
        }
        return data;
    }

    private Logs Filter(Logs data)
    {
        foreach (var group in data.Resources)
        {
            Filter(group.Resource);
            foreach (var scope in group.Scopes)
            {
                scope.Scope = new Scope { Name = "Nexus" };
                signal.Dequeue(scope.Logs.Count);
                Retain(scope.Logs, log => log.Body != null && policy.Templates.Contains(log.Body.Text));
                foreach (var log in scope.Logs) Filter(log.Attributes);
            }
        }
        return data;
    }

    private MetricsData Filter(MetricsData data)
    {
        foreach (var group in data.Resources)
        {
            Filter(group.Resource);
            foreach (var scope in group.Scopes)
            {
                scope.Scope = new Scope { Name = "Nexus" };
                Retain(scope.Metrics, metric => policy.Instruments.ContainsKey(metric.Name));
                foreach (var metric in scope.Metrics)
                {
                    var definition = policy.Instruments[metric.Name];
                    metric.Unit = definition.Unit;
                    if (metric.Sum != null)
                        foreach (var point in metric.Sum.Points) Filter(point.Attributes, definition.Keys);
                    if (metric.Gauge != null)
                        foreach (var point in metric.Gauge.Points) Filter(point.Attributes, definition.Keys);
                    if (metric.Histogram != null)
                        foreach (var point in metric.Histogram.Points) Filter(point.Attributes, definition.Keys);
                }
            }
        }
        return data;
    }

    private static void Filter(Resource resource) => Retain(resource.Attributes, a => a.Key is
        "service.namespace" or "service.name" or "service.version" or "service.instance.id" or "deployment.environment.name");

    private void Filter(RepeatedField<AttributeValue> attributes, string[]? keys = null)
    {
        Retain(attributes, a =>
        {
            if (keys != null && !keys.Contains(a.Key)) return false;
            if (!policy.Attributes.TryGetValue(a.Key, out var accepts)) return false;
            object? scalar = a.Value.ValueCase switch
            {
                Value.ValueOneofCase.Text => a.Value.Text,
                Value.ValueOneofCase.Boolean => a.Value.Boolean,
                Value.ValueOneofCase.Integer => a.Value.Integer,
                Value.ValueOneofCase.Number => a.Value.Number,
                _ => null
            };
            return scalar != null && accepts(scalar);
        });
    }

    private static void Retain<T>(RepeatedField<T> items, Func<T, bool> keep)
    {
        for (var i = items.Count - 1; i >= 0; i--)
            if (!keep(items[i])) items.RemoveAt(i);
    }
}
