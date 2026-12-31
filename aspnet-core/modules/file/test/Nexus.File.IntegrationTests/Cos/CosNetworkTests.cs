using System.Diagnostics;
using System.Net;
using Xunit;

namespace Nexus.File.IntegrationTests.Cos;

public sealed class CosNetworkTests
{
    public CosNetworkTests()
    {
    }

    [Fact]
    public void Requires_an_actual_request_on_an_approved_connection()
    {
        var target = new CosTarget("isolated-shanghai", "nexus-files-test-1234567890", "10.0.1.2", false);
        using var network = new CosNetwork(target);
        Assert.Throws<InvalidOperationException>(network.Evidence);
    }

    [Fact]
    public void Conflict_requires_a_conditional_write_on_the_exact_key_host_and_operation()
    {
        var target = new CosTarget("isolated-shanghai", "nexus-files-test-1234567890", "10.0.1.2", false);
        using var network = new CosNetwork(target);
        using var listener = new DiagnosticListener("HttpHandlerDiagnosticListener");
        const string key = "blobs/aa/bb/aabbccddaabbccddaabbccddaabbccdd";
        var url = $"https://{target.Host}/{key}";
        Observe(listener, HttpMethod.Post, url + "?uploads");
        Observe(listener, HttpMethod.Put, url + "?uploadId=one&partNumber=1");
        Observe(listener, HttpMethod.Post, url + "?uploadId=");
        Observe(listener, HttpMethod.Post, url + "?uploadId=one&partNumber=2");
        Observe(listener, HttpMethod.Post, url[..^1] + "e?uploadId=one");
        Observe(listener, HttpMethod.Get, url);
        Observe(listener, HttpMethod.Put, $"https://other.invalid/{key}");
        Observe(listener, HttpMethod.Put, url, conditional: false);
        Observe(listener, HttpMethod.Put, url + "?x-id=UploadPart");
        Assert.False(network.Conflict(key, multipart: false));
        Assert.False(network.Conflict(key, multipart: true));

        Observe(listener, HttpMethod.Put, url + "?x-id=PutObject");
        Assert.True(network.Conflict(key, multipart: false));
        Assert.False(network.Conflict(key, multipart: true));
        Observe(listener, HttpMethod.Post, url + "?uploadId=one");
        Assert.True(network.Conflict(key, multipart: true));
    }

    [Fact]
    public void Cleanup_requires_confirmed_creations_and_no_unattributed_uploads()
    {
        var target = new CosTarget("isolated-shanghai", "nexus-files-test-1234567890", "10.0.1.2", false);
        var host = $"https://{target.Host}/";
        const string apiKey = "blobs/aa/bb/aabbccddaabbccddaabbccddaabbccdd";
        const string workerKey = "blobs/cc/dd/ccddaabbccddaabbccddaabbccddaabb";
        using var listener = new DiagnosticListener("HttpHandlerDiagnosticListener");
        string evidence;
        using (var worker = new CosNetwork(target))
        {
            Observe(listener, HttpMethod.Post, host + workerKey + "?uploadId=one", HttpStatusCode.OK);
            evidence = worker.CreatedDigests();
            Assert.DoesNotContain(workerKey, evidence);
        }

        using var api = new CosNetwork(target);
        Observe(listener, HttpMethod.Get, host + apiKey, HttpStatusCode.OK);
        Observe(listener, HttpMethod.Put, host + apiKey, HttpStatusCode.Forbidden);
        Observe(listener, HttpMethod.Put, host + apiKey + "?uploadId=one&partNumber=1", HttpStatusCode.OK);
        Assert.Throws<InvalidOperationException>(() => CosInventory.RequireOwned(api, [apiKey], false));
        Observe(listener, HttpMethod.Put, host + apiKey, HttpStatusCode.OK);
        Assert.Throws<InvalidOperationException>(() => CosInventory.RequireOwned(api, [apiKey, workerKey], false));
        api.IncludeWorkerCreations(evidence);
        Assert.Throws<InvalidOperationException>(() => CosInventory.RequireOwned(api, [apiKey, workerKey], true));
        CosInventory.RequireOwned(api, [apiKey, workerKey], false);
    }

    private static void Observe(DiagnosticListener listener, HttpMethod method, string url,
        HttpStatusCode status = HttpStatusCode.PreconditionFailed, bool conditional = true)
    {
        using var request = new HttpRequestMessage(method, url);
        if (conditional) request.Headers.IfNoneMatch.ParseAdd("*");
        using var response = new HttpResponseMessage(status) { RequestMessage = request };
        listener.Write("System.Net.Http.HttpRequestOut.Stop", new { Response = response });
    }
}
