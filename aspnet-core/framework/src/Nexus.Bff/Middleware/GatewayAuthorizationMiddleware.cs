using Nexus.HttpClients.Authorization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Yarp.ReverseProxy.Forwarder;

namespace Nexus.Bff.Middleware;

internal sealed class GatewayAuthorizationMiddleware
{
    internal const string Upload = "Attachment.Upload";
    internal const string Current = "File.Qa.Current";
    internal const string Versions = "File.Qa.Versions";
    internal const string GrantSources = "File.VersionGrant.Sources";
    internal const string VersionGrantList = "File.VersionGrant.List";
    private readonly RequestDelegate next;
    private readonly Uri origin;
    private readonly string application;
    private readonly bool machine;
    private readonly IConfiguration configuration;
    private readonly HttpMessageInvoker client;
    private volatile DirectorySnapshot? directory;
    private readonly string? fileRevision;
    private readonly string? featureOnlyRevisionKey;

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
        IForwarderHttpClientFactory factory, IHostApplicationLifetime lifetime, string application, bool machine,
        string? featureOnlyRevisionKey = null)
    {
        this.next = next;
        this.origin = origin;
        this.application = application;
        this.machine = machine;
        this.featureOnlyRevisionKey = featureOnlyRevisionKey;
        this.configuration = configuration;
        if (application == "File")
        {
            fileRevision = configuration["File:Authorization:Revision"];
        }
        client = factory.CreateClient(new ForwarderHttpClientContext { ClusterId = "authorization", NewConfig = new() });
        lifetime.ApplicationStopped.Register(client.Dispose);
    }

    public async Task InvokeAsync(HttpContext http)
    {
        var request = http.Request;
        var path = request.Path.Value?.TrimEnd('/');
        var fileBatch = http.Items["File.Cutover"] as string;
        var profile = fileBatch != null && string.Equals(path, "/bff/user", StringComparison.OrdinalIgnoreCase);
        var workbench = fileBatch != null && string.Equals(path, "/bff/user/workbench", StringComparison.OrdinalIgnoreCase);
        if (application == "Assistant" && !machine && HttpMethods.IsGet(request.Method) &&
            string.Equals(path, "/bff/user", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(configuration["Assistant:Authorization:PrivateAttachments"], "true", StringComparison.OrdinalIgnoreCase))
        {
            await CheckUploadAsync(request);
        }
        if (!profile && !workbench && !request.Path.StartsWithSegments("/api"))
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
        request.Headers.Remove("X-Nexus-Upstream-Proof");
        request.Headers.Remove("X-Nexus-Delegation-Proof");
        if (application == "Assistant")
        {
            request.Headers.Remove("X-Nexus-Call-Id");
            request.Headers.Remove("X-Nexus-Task-Id");
            request.Headers.Remove("X-Nexus-Task-Actor");
            request.Headers.Remove("X-Nexus-Task-Proof");
            request.Headers.Remove("X-Nexus-Purpose");
            request.Headers.Remove("X-Nexus-User");
            request.Headers.Remove("X-Nexus-Role");
            request.Headers.Remove("X-Nexus-Roles");
            request.Headers.Remove("X-Nexus-Organization");
        }
        request.Headers.Remove("X-Nexus-Record-Id");
        request.Headers.Remove("X-Nexus-Operation");
        request.Headers.Remove("X-Nexus-Permissions");
        if (application == "File")
        {
            request.Headers.Remove("X-Nexus-Role");
            request.Headers.Remove("X-Nexus-Roles");
            request.Headers.Remove("X-Nexus-Organization");
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        int status;
        try
        {
            if (profile || workbench)
            {
                status = configuration["File:GatewayCredential"] is { Length: >= 32 } credential &&
                    !string.IsNullOrWhiteSpace(fileRevision)
                    ? await DecideOperationAsync(request, new AuthenticationHeaderValue("Bearer", credential),
                        fileRevision, "File.Workbench", "File.Workbench", deadline.Token) : 503;
                if (status == 409) status = 503;
                if (profile && status is 200 or 403)
                {
                    http.Items["File.Workbench"] = status == 200;
                    status = fileBatch == "Transfer"
                        ? await CheckAsync(request, deadline.Token, fileProfile: true) : 200;
                }
            }
            else status = await CheckAsync(request, deadline.Token);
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

    // A missing or unavailable feature hides the optional control without disabling personal chat.
    private async Task CheckUploadAsync(HttpRequest request)
    {
        if (configuration["Assistant:GatewayCredential"] is not { Length: >= 32 } credential ||
            configuration["Assistant:Authorization:Revision"] is not { Length: > 0 } revision) return;
        var context = request.HttpContext;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var status = await DecideOperationAsync(request, new AuthenticationHeaderValue("Bearer", credential),
                revision, Upload, Upload, deadline.Token);
            context.Items[Upload] = status == 200;
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or KeyNotFoundException
            or InvalidOperationException or FormatException or OperationCanceledException)
        {
            context.RequestAborted.ThrowIfCancellationRequested();
            context.Items[Upload] = false;
        }
    }

    private async Task<int> CheckAsync(HttpRequest request, CancellationToken ct, bool fileProfile = false)
    {
        if (configuration[application + ":GatewayCredential"] is not { Length: >= 32 } credential) return 503;
        var caller = new AuthenticationHeaderValue("Bearer", credential);
        var cached = directory;
        if (cached != null)
        {
            var status = await DecideAsync(request, caller, cached, fileProfile, ct);
            if (status is not (400 or 404 or 409)) return status;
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
        var result = await DecideAsync(request, caller, fresh, fileProfile, ct);
        if (result == 409) return 503;
        if (result != 503) directory = fresh;
        return result;
    }

    private async Task<int> DecideAsync(HttpRequest request, AuthenticationHeaderValue caller,
        DirectorySnapshot snapshot, bool fileProfile, CancellationToken ct)
    {
        var fileBatch = request.HttpContext.Items["File.Cutover"] as string;
        var revision = snapshot.Revision;
        if (fileBatch != null && revision != fileRevision) return 503;
        if (featureOnlyRevisionKey != null && revision != configuration[featureOnlyRevisionKey]) return 503;
        if (fileProfile)
        {
            foreach (var code in new[] { VersionGrantList, GrantSources, Current, Versions })
            {
                var list = snapshot.Apis.EnumerateArray().SingleOrDefault(a => a.GetProperty("code").GetString() == code);
                if (list.ValueKind == JsonValueKind.Undefined || !list.GetProperty("enabled").GetBoolean()) continue;
                if (list.GetProperty("operation").GetString() != code) return 503;
                var result = await DecideOperationAsync(request, caller, revision, code, code, ct);
                if (result == 200) request.HttpContext.Items[code] = true;
                else if (result != 403) return result;
            }
            return 200;
        }
        var (status, entry) = await OperationRoutes.MatchAsync(request, snapshot.Apis, ct);
        if (status != 200) return status;
        var api = entry.GetProperty("code").GetString();
        var operation = entry.GetProperty("operation").GetString();
        // The Base64 envelope for one 1 MiB TXT must fit. Streaming bodies are
        // limited by Kestrel and decoded length is checked again by the services.
        if (application == "Assistant" && operation == Upload)
        {
            const long limit = 1_500_000;
            if (request.ContentLength > limit) return 400;
            var size = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = limit;
        }
        if (application == "File" && machine && revision != fileRevision &&
            operation is "File.Eligibility.Index" or "FileRead.IndexMetadata" or "FileRead.IndexContent")
            return 503;
        if (fileBatch == "Workbench" && !request.Path.StartsWithSegments("/api/file/tasks/batch")) return 403;
        return await DecideOperationAsync(request, caller, revision, api, operation, ct);
    }

    private async Task<int> DecideOperationAsync(HttpRequest request, AuthenticationHeaderValue caller,
        string revision, string? api, string? operation, CancellationToken ct)
    {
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
        var versionDecision = application == "File" && (operation?.StartsWith("File.VersionGrant.", StringComparison.Ordinal) == true
            || operation?.StartsWith("File.Qa.", StringComparison.Ordinal) == true
            || operation?.StartsWith("File.Eligibility.", StringComparison.Ordinal) == true
            || operation is "FileRead.IndexMetadata" or "FileRead.IndexContent");
        if (result.GetProperty("schemaVersion").GetString() != "1.0" || result.GetProperty("stage").GetString() != "gateway"
            || result.GetProperty("revision").GetString() != revision || result.GetProperty("api").GetString() != api
            || result.GetProperty("operation").GetString() != operation || string.IsNullOrWhiteSpace(operation)
            || string.IsNullOrWhiteSpace(result.GetProperty("decisionId").GetString())
            || string.IsNullOrWhiteSpace(result.GetProperty("snapshot").GetString())
            || versionDecision && result.EnumerateObject().Count() != 8
            || featureOnlyRevisionKey != null && result.EnumerateObject().Any(field => field.Name is not
                ("schemaVersion" or "stage" or "revision" or "api" or "operation" or "decisionId" or "snapshot" or "plans"))
            || result.GetProperty("plans").GetArrayLength() != 0) return 503;
        if (operation == "File.Workbench" && request.HttpContext.Items.ContainsKey("File.Cutover"))
            request.HttpContext.Items["File.Workbench"] = true;
        request.Headers["X-Nexus-Operation"] = operation;
        return 200;
    }
}
