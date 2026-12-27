using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Net;
using System.Text.RegularExpressions;

namespace Nexus.File.IntegrationTests.Cos;

// 独立测试进程内采集。只保存精确样本键、脱敏对端和响应状态，不保存查询或请求头。
internal sealed class CosNetwork : EventListener
{
    private readonly CosTarget _target;
    private readonly ConcurrentDictionary<long, string> _connections = new ConcurrentDictionary<long, string>();
    private readonly ConcurrentDictionary<string, int> _requests = new ConcurrentDictionary<string, int>();
    private readonly ConcurrentDictionary<string, byte> _keys = new ConcurrentDictionary<string, byte>();
    private volatile bool _unexpected;
    private int _conflicts;
    private readonly bool _cleanup;

    public CosNetwork(CosTarget target, bool cleanup = false)
    {
        _target = target;
        _cleanup = cleanup;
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
                    if (!Regex.IsMatch(path, @"\A/(blobs/[0-9a-f]{2}/[0-9a-f]{2}/[0-9a-f]{32}|parts/[0-9a-f]{32}/[0-9]+-[0-9a-f]{32})\z"))
                        _unexpected = true;
                    else
                        _keys.TryAdd(path[1..], 0);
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
                case "RequestStop":
                    if ((int)Field("statusCode")! == 412) Interlocked.Increment(ref _conflicts);
                    break;
            }
        }
        catch
        {
            _unexpected = true;
        }
    }

    public bool Observed(string key) => _keys.ContainsKey(key);
    public int Conflicts()
    {
        return Volatile.Read(ref _conflicts);
    }

    public string Evidence()
    {
        if (_unexpected || _requests.IsEmpty) throw new InvalidOperationException();
        return "nexus-files-test-***." + CosTarget.Domain + " direct " +
            string.Join(", ", _requests.Select(pair => $"{pair.Key} requests={pair.Value}"));
    }
}
