using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Nexus.File.IntegrationTests.Cos;

// 独立测试进程内采集。仅保留冲突键、创建键摘要、脱敏对端和响应状态，不保存查询或请求头。
internal sealed class CosNetwork : EventListener, IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
{
    private const string SamplePath = @"\A/(blobs/[0-9a-f]{2}/[0-9a-f]{2}/[0-9a-f]{32}|parts/[0-9a-f]{32}/[0-9]+-[0-9a-f]{32})\z";
    private readonly CosTarget _target;
    private readonly ConcurrentDictionary<long, string> _connections = new ConcurrentDictionary<long, string>();
    private readonly ConcurrentDictionary<string, int> _requests = new ConcurrentDictionary<string, int>();
    private readonly ConcurrentDictionary<string, byte> _created = new ConcurrentDictionary<string, byte>();
    private volatile bool _unexpected;
    private readonly IDisposable _listeners;
    private readonly ConcurrentBag<IDisposable> _subscriptions = new ConcurrentBag<IDisposable>();
    private readonly ConcurrentDictionary<(string Key, bool Multipart), byte> _conflicts =
        new ConcurrentDictionary<(string, bool), byte>();
    private readonly bool _cleanup;

    public CosNetwork(CosTarget target, bool cleanup = false)
    {
        _target = target;
        _cleanup = cleanup;
        _listeners = DiagnosticListener.AllListeners.Subscribe(this);
    }

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "System.Net.Http") EnableEvents(source, EventLevel.Informational);
    }

    protected override void OnEventWritten(EventWrittenEventArgs args)
    {
        if (_target == null || args.Payload == null) return;
        object? Field(string name) => args.Payload[args.PayloadNames!.IndexOf(name)];
        try
        {
            switch (args.EventName)
            {
                case "RequestStart":
                    // TestServer 和测试会话处理器不建立网络连接。
                    if (Field("host") as string is "localhost" or "auth.example.test") break;
                    if (Field("host") as string != _target.Host || Field("scheme") as string != "https" ||
                        (int)Field("port")! != 443)
                        _unexpected = true;
                    var path = ((string)Field("pathAndQuery")!).Split('?')[0];
                    if (_cleanup && path == "/") break; // Worker 对专用桶分页列举
                    if (!Regex.IsMatch(path, SamplePath)) _unexpected = true;
                    break;
                case "ConnectionEstablished":
                    if (Field("host") as string != _target.Host || Field("scheme") as string != "https" ||
                        (int)Field("port")! != 443 || !IPAddress.TryParse(Field("remoteAddress") as string, out var ip) ||
                        !_target.Approved(ip))
                    {
                        _unexpected = true;
                        break;
                    }
                    var bytes = ip.MapToIPv4().GetAddressBytes();
                    _connections[(long)Field("connectionId")!] = $"{bytes[0]}.{bytes[1]}.x.x";
                    break;
                case "RequestHeadersStart":
                    if (_connections.TryGetValue((long)Field("connectionId")!, out var peer))
                        _requests.AddOrUpdate(peer, 1, (_, count) => count + 1);
                    else
                        _unexpected = true;
                    break;
            }
        }
        catch
        {
            _unexpected = true;
        }
    }

    private static string Digest(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public bool Created(string key) => _created.ContainsKey(Digest(key));

    // 只在本次启动的独立 Worker 和父进程之间传递摘要，原始对象键不进入报告。
    public string CreatedDigests() => string.Join(',', _created.Keys);

    public void IncludeWorkerCreations(string digests)
    {
        if (digests.Length == 0) return;
        foreach (var digest in digests.Split(','))
        {
            if (digest.Length != 64 || !digest.All(char.IsAsciiHexDigitUpper)) throw new InvalidOperationException();
            _created.TryAdd(digest, 0);
        }
    }

    public bool Conflict(string key, bool multipart) => _conflicts.ContainsKey((key, multipart));

    public void OnNext(DiagnosticListener listener)
    {
        if (listener.Name == "HttpHandlerDiagnosticListener")
            _subscriptions.Add(listener.Subscribe(this, name =>
                name.StartsWith("System.Net.Http.HttpRequestOut", StringComparison.Ordinal)));
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Key != "System.Net.Http.HttpRequestOut.Stop" ||
            value.Value?.GetType().GetProperty("Response")?.GetValue(value.Value) is not HttpResponseMessage response ||
            response.RequestMessage is not { RequestUri: { } uri } request ||
            uri.GetLeftPart(UriPartial.Authority) != "https://" + _target.Host ||
            !Regex.IsMatch(uri.AbsolutePath, SamplePath) || !request.Headers.IfNoneMatch.Any(tag => tag.Tag == "*")) return;

        var multipart = request.Method == HttpMethod.Post;
        if (multipart ? !Regex.IsMatch(uri.Query, @"\A\?uploadId=[^&]+\z") :
            request.Method != HttpMethod.Put || uri.Query is not ("" or "?x-id=PutObject")) return;
        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
            _conflicts.TryAdd((uri.AbsolutePath[1..], multipart), 0);
        else if (response.StatusCode == HttpStatusCode.OK)
            _created.TryAdd(Digest(uri.AbsolutePath[1..]), 0);
    }

    public void OnError(Exception error) => _unexpected = true;
    public void OnCompleted() { }

    public override void Dispose()
    {
        _listeners.Dispose();
        foreach (var subscription in _subscriptions) subscription.Dispose();
        base.Dispose();
    }

    public string Evidence()
    {
        if (_unexpected || _requests.IsEmpty) throw new InvalidOperationException();
        return "nexus-files-test-***." + CosTarget.Domain + " direct " +
            string.Join(", ", _requests.Select(pair => $"{pair.Key} requests={pair.Value}"));
    }
}
