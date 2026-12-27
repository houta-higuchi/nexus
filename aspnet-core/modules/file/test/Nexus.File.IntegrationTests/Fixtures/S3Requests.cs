using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Xunit;

namespace Nexus.File.IntegrationTests.Fixtures;

// 观察回环 S3 服务的 HTTP 出站协议，不记录授权头、签名、URL 查询值或凭据。
internal sealed class S3Requests : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly IDisposable? _listener;
    private readonly string? _authority;
    private IDisposable? _http;
    private readonly ConcurrentQueue<(string Method, string Path, string? Range, HttpStatusCode Status, long? Size)> _calls =
        new ConcurrentQueue<(string, string, string?, HttpStatusCode, long?)>();

    public S3Requests()
    {
        if (!TransferStorage.UsesS3) return;
        var endpoint = new UriBuilder(Environment.GetEnvironmentVariable("S3_URL")!);
        if (TransferStorage.UsesVirtualHost)
            endpoint.Host = Environment.GetEnvironmentVariable("S3_BUCKET") + "." + endpoint.Host;
        _authority = endpoint.Uri.GetLeftPart(UriPartial.Authority);
        _listener = DiagnosticListener.AllListeners.Subscribe(this);
    }

    public void OnNext(DiagnosticListener value)
    {
        if (value.Name == "HttpHandlerDiagnosticListener")
            _http = value.Subscribe(this, name => name.StartsWith("System.Net.Http.HttpRequestOut", StringComparison.Ordinal));
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Value?.GetType().GetProperty("Response")?.GetValue(value.Value) is not HttpResponseMessage response ||
            response.RequestMessage is not { RequestUri: { } uri } request ||
            uri.GetLeftPart(UriPartial.Authority) != _authority) return;
        _calls.Enqueue((request.Method.Method, uri.AbsolutePath + (uri.Query.Contains("uploadId=") ? "?uploadId" : ""), request.Headers.Range?.ToString(),
            response.StatusCode, response.Content.Headers.ContentLength));
    }

    public void AssertProbeAborted()
    {
        var prefix = TransferStorage.UsesVirtualHost ? "/blobs/" : "/" + Environment.GetEnvironmentVariable("S3_BUCKET") + "/blobs/";
        Assert.Contains(_calls, created => created.Method == "POST" && created.Status == HttpStatusCode.OK &&
            created.Path.StartsWith(prefix, StringComparison.Ordinal) && _calls.Any(aborted =>
                aborted.Method == "DELETE" && aborted.Status == HttpStatusCode.NoContent && aborted.Path == created.Path + "?uploadId"));
    }

    public void AssertWriteConflict(string key, bool multipart)
    {
        var suffix = "/" + key + (multipart ? "?uploadId" : "");
        Assert.Contains(_calls, c => c.Method == (multipart ? "POST" : "PUT") &&
            c.Path.EndsWith(suffix, StringComparison.Ordinal) && c.Status == HttpStatusCode.PreconditionFailed);
    }

    public void AssertRange(string range, long size)
    {
        if (TransferStorage.UsesS3)
            Assert.Contains(_calls, c => c.Method == "GET" && c.Range == range &&
                c.Status == HttpStatusCode.PartialContent && c.Size == size);
    }

    public void AssertPartDeleted(Guid id)
    {
        Assert.Contains(_calls, c => c.Method == "DELETE" && c.Path.Contains($"/parts/{id:N}/") &&
            c.Status == HttpStatusCode.NoContent);
    }

    public void AssertAborted(Guid id)
    {
        Assert.Contains(_calls, c => c.Method == "DELETE" && c.Path.EndsWith($"/{id:N}?uploadId") &&
            c.Status == HttpStatusCode.NoContent);
    }

    public void OnCompleted() { }

    public void OnError(Exception error) => throw error;

    public void Dispose()
    {
        _listener?.Dispose();
        _http?.Dispose();
    }
}
