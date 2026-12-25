using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Yarp.ReverseProxy.Forwarder;

namespace Nexus.Bff.Middleware;

internal sealed class GatewayAuthorizationMiddleware
{
    private readonly RequestDelegate next;
    private readonly Uri origin;
    private readonly string application;
    private readonly bool machine;
    private readonly IConfiguration configuration;
    private readonly HttpMessageInvoker client;
    private volatile DirectorySnapshot? directory;

    private sealed class DirectorySnapshot
    {
        public readonly string Revision;
        public readonly JsonElement Apis;

        public DirectorySnapshot(string revision, JsonElement apis)
        {
            Revision = revision;
            Apis = apis;
        }
    }

    public GatewayAuthorizationMiddleware(RequestDelegate next, Uri origin, IConfiguration configuration,
        IForwarderHttpClientFactory factory, IHostApplicationLifetime lifetime, string application, bool machine)
    {
        this.next = next;
        this.origin = origin;
        this.application = application;
        this.machine = machine;
        this.configuration = configuration;
        client = factory.CreateClient(new ForwarderHttpClientContext { ClusterId = "authorization", NewConfig = new() });
        lifetime.ApplicationStopped.Register(client.Dispose);
    }

    public async Task InvokeAsync(HttpContext http)
    {
        var request = http.Request;
        if (!request.Path.StartsWithSegments("/api"))
        {
            await next(http);
            return;
        }
        if (machine)
        {
            http.Response.Headers.CacheControl = "no-store";
            request.Headers.Remove("Cookie");
            if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var token) ||
                !token.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || token.Parameter == null)
            {
                http.Response.StatusCode = 401;
                return;
            }
        }
        request.Headers.Remove("X-Nexus-Subject-Proof");
        request.Headers.Remove("X-Nexus-Operation");
        request.Headers.Remove("X-Nexus-Permissions");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        int status;
        try
        {
            status = await CheckAsync(request, deadline.Token);
        }
        catch (Exception error) when (error is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            status = 503;
        }
        if (status != 200)
        {
            http.Response.StatusCode = status;
            return;
        }
        await next(http);
    }

    private async Task<int> CheckAsync(HttpRequest request, CancellationToken ct)
    {
        if (configuration[application + ":GatewayCredential"] is not { Length: >= 32 } credential) return 503;
        var caller = new AuthenticationHeaderValue("Bearer", credential);
        var cached = directory;
        if (cached != null)
        {
            var status = await DecideAsync(request, caller, cached, ct);
            if (status is not (404 or 409)) return status;
        }

        // A miss or revision conflict must be matched again against a fresh directory.
        using var lookup = new HttpRequestMessage(HttpMethod.Get, new Uri(origin, $"authorization/v1/applications/{application}/routes"));
        lookup.Headers.Authorization = caller;
        using var catalog = await client.SendAsync(lookup, ct);
        if (catalog.StatusCode != HttpStatusCode.OK) return 503;
        var body = await catalog.Content.ReadFromJsonAsync<JsonElement>(ct);
        var revision = body.GetProperty("revision").GetString();
        var apis = body.GetProperty("apis");
        if (string.IsNullOrWhiteSpace(revision) || apis.ValueKind != JsonValueKind.Array) return 503;
        var fresh = new DirectorySnapshot(revision, apis);
        var result = await DecideAsync(request, caller, fresh, ct);
        if (result == 409) return 503;
        if (result != 503) directory = fresh;
        return result;
    }

    private async Task<int> DecideAsync(HttpRequest request, AuthenticationHeaderValue caller,
        DirectorySnapshot snapshot, CancellationToken ct)
    {
        var revision = snapshot.Revision;
        var matches = snapshot.Apis.EnumerateArray().Where(api =>
            api.GetProperty("routes").EnumerateArray().Any(route => Matches(route, request))).Take(2).ToArray();
        if (matches.Length == 0) return 404;
        if (matches.Length > 1) return 503;
        var entry = matches[0];
        if (!entry.GetProperty("enabled").GetBoolean()) return 403;
        var api = entry.GetProperty("code").GetString();
        var operation = entry.GetProperty("operation").GetString();
        using var decision = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, "authorization/v1/decisions"));
        decision.Headers.Authorization = caller;
        decision.Headers.Add("X-Nexus-Subject-Proof", AuthenticationHeaderValue.Parse(request.Headers.Authorization!).Parameter);
        decision.Content = JsonContent.Create(new
        {
            schemaVersion = "1.0", application, stage = "gateway", api, operation,
            revision, mode = machine ? "machine" : "user", capabilities = Array.Empty<string>()
        });
        using var response = await client.SendAsync(decision, ct);
        if (response.StatusCode == HttpStatusCode.Conflict) return 409;
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
        {
            // A service credential failure must not invalidate the user's site ticket.
            var failure = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return (response.StatusCode, failure.GetProperty("code").GetString()) switch
            {
                (HttpStatusCode.Unauthorized, "Subject") => 401,
                (HttpStatusCode.Forbidden, "Subject" or "Operation") => 403,
                _ => 503
            };
        }
        if (response.StatusCode != HttpStatusCode.OK) return 503;
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (result.GetProperty("schemaVersion").GetString() != "1.0" || result.GetProperty("stage").GetString() != "gateway"
            || result.GetProperty("revision").GetString() != revision || result.GetProperty("api").GetString() != api
            || result.GetProperty("operation").GetString() != operation || string.IsNullOrWhiteSpace(operation)
            || string.IsNullOrWhiteSpace(result.GetProperty("decisionId").GetString())
            || string.IsNullOrWhiteSpace(result.GetProperty("snapshot").GetString())
            || result.GetProperty("plans").GetArrayLength() != 0) return 503;
        request.Headers["X-Nexus-Operation"] = operation;
        return 200;
    }

    private static bool Matches(JsonElement route, HttpRequest request)
    {
        if (route.GetProperty("method").GetString() != request.Method || route.TryGetProperty("selector", out _))
            return false;
        if (route.GetProperty("path").GetString() is not { Length: > 0 } path) throw new JsonException();
        var template = path.Split('/');
        var segments = request.Path.Value!.Split('/');
        if (template.Length != segments.Length) return false;
        for (var i = 0; i < template.Length; i++)
        {
            var part = template[i];
            if (!part.StartsWith('{'))
            {
                if (!string.Equals(part, segments[i], StringComparison.OrdinalIgnoreCase)) return false;
                continue;
            }
            var type = route.GetProperty("parameterTypes").GetProperty(part[1..^1]).GetString();
            if (type switch
            {
                "uuid" => !Guid.TryParseExact(segments[i], "D", out _),
                "segment" => segments[i].Length == 0 || segments[i].Contains('%'),
                _ => true
            }) return false;
        }
        return true;
    }
}
