using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nexus.Application.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;

namespace Nexus.File.FileReads;

public sealed class SourceDispatch : ITransientDependency
{
    private readonly IConfiguration settings;
    private readonly ISourceRepository sources;
    private readonly ISourceTransport clients;
    private readonly IUnitOfWorkManager units;
    private static readonly JsonSerializerOptions strict = new JsonSerializerOptions { AllowDuplicateProperties = false };

    public SourceDispatch(IConfiguration settings, ISourceRepository sources, ISourceTransport clients, IUnitOfWorkManager units)
    {
        this.settings = settings;
        this.sources = sources;
        this.clients = clients;
        this.units = units;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var config = settings.GetSection("File:Source");
        if (config["Enabled"] != "true" || !Guid.TryParse(config["ScopeId"], out var scope) || scope == Guid.Empty ||
            config["Tenant"] is not { Length: > 0 and <= 128 } tenant ||
            config["ClientId"] is not { Length: > 0 } client || config["Secret"] is not { Length: >= 32 } secret ||
            config["Admission"] is not { Length: >= 32 } admission || config["Data"] is not { Length: >= 32 } data ||
            settings["File:Authorization:Revision"] is not { Length: > 0 } revision ||
            settings["File:Authorization:IndexClientId"] is not { Length: > 0 } index || index == client ||
            !Uri.TryCreate(settings["Issuer"], UriKind.Absolute, out var issuer) || issuer.Scheme != "https" ||
            issuer.UserInfo.Length != 0) throw new InvalidOperationException();
        Guid? pending;
        using (var read = units.Begin(isTransactional: false))
        {
            pending = await sources.PendingAsync(scope, tenant, index, ct);
            await read.CompleteAsync(ct);
        }
        if (pending is not Guid id) return;
        using var authority = clients.CreateClient("FileAuthorization");
        using var auth = clients.CreateClient("SourceIssuer");
        using var response = await auth.PostAsync(new Uri(issuer, "/connect/token"), new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials", ["client_id"] = client, ["client_secret"] = secret,
                ["target_application"] = "File"
            }), ct);
        var result = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(strict, ct);
        if (!string.Equals(result.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new JsonException();
        var token = result.GetProperty("access_token").GetString()!;
        const string task = "FileSource.Dispatch";
        var guard = new TaskAuthorization(authority, admission, "File", task, task, revision);
        await guard.RunSystemAsync(id, token, async () =>
        {
            await RequireAsync(authority, data, token, revision, guard.Current!.Actor, client, id, ct);
            byte[] body;
            using (var read = units.Begin(isTransactional: false))
            {
                if (await sources.NoticeAsync(id, scope, tenant, index, ct) is not { } notice) return;
                body = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    id, tenant, scopeId = scope, kind = notice.Kind, revision = notice.Revision
                });
                await read.CompleteAsync(ct);
            }
            await clients.PublishAsync(scope, body, ct);
            using var write = units.Begin(isTransactional: true);
            await sources.ConfirmAsync(id, ct);
            await write.CompleteAsync(ct);
        }, ct);
    }

    private static async Task RequireAsync(HttpClient authority, string credential, string token, string revision,
        Guid subjectId, string clientId, Guid taskId, CancellationToken ct)
    {
        const string operation = "FileSource.Send";
        var entry = new { application = "File", api = operation, operation, revision };
        using var message = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/file-qa-decisions");
        message.Headers.Authorization = new("Bearer", credential);
        message.Headers.Add("X-Nexus-Subject-Proof", token);
        message.Content = JsonContent.Create(new
        {
            schemaVersion = "1.0", stage = "task", mode = "machine", taskId, entry, capabilities = new[] { "fileQaAssignment" }
        });
        using var response = await authority.SendAsync(message, ct);
        var decision = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(strict, ct);
        var row = decision.GetProperty("subject").GetProperty("assignments").EnumerateArray().Single();
        var roleId = row.GetProperty("roleId").GetGuid();
        var sourceId = row.GetProperty("sourceId").GetString();
        var decisionId = decision.GetProperty("decisionId").GetString();
        var snapshot = decision.GetProperty("snapshot").GetString();
        var fields = new[] { "id", "tenant", "scopeId", "kind", "revision" }
            .ToDictionary(key => key, _ => new { read = "plain", permissions = Array.Empty<string>() });
        var assignments = new[] { new
        {
            source = "machine", sourceId, roleId, organizationId = (Guid?)null, feature = operation,
            resource = "SourceScope", action = "Read", purpose = operation, boundary = "global",
            mandatory = new { type = "all" }, fields
        }};
        if (roleId == Guid.Empty || string.IsNullOrWhiteSpace(sourceId) || string.IsNullOrWhiteSpace(decisionId) ||
            string.IsNullOrWhiteSpace(snapshot) || !JsonElement.DeepEquals(decision, JsonSerializer.SerializeToElement(new
            {
                schemaVersion = "1.0", stage = "task", mode = "machine", taskId, entry, decisionId, snapshot,
                subject = new { subjectId, kind = "service", clientId, assignments }
            }))) throw new JsonException();
    }
}
