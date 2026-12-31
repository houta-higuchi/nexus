using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nexus.Application.Authorization;
using Nexus.BackgroundWorkers.Scheduling;
using Nexus.File.Assistant;
using Nexus.File.Permissions;
using Volo.Abp.Uow;

namespace Nexus.File.Worker.BackgroundServices;

public sealed class AssistantExpiryJob : IPeriodicJob
{
    private readonly IConfiguration settings;
    private readonly IHttpClientFactory clients;
    private readonly IUnitOfWorkManager units;
    private readonly IAssistantFileRepository files;
    private readonly TimeProvider clock;
    private readonly IHostEnvironment host;
    private readonly ILogger<AssistantExpiryJob> log;

    public AssistantExpiryJob(IConfiguration settings, IHttpClientFactory clients, IUnitOfWorkManager units,
        IAssistantFileRepository files, TimeProvider clock, IHostEnvironment host, ILogger<AssistantExpiryJob> log)
    {
        this.settings = settings;
        this.clients = clients;
        this.units = units;
        this.files = files;
        this.clock = clock;
        this.host = host;
        this.log = log;
    }

    public async Task RunAsync(DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        if (!host.IsEnvironment("Testing") || !FileCutover.IsRetired(settings)) throw new InvalidOperationException();
        var failed = false;
        foreach (var kind in new[] { "Attachment", "Statistics" })
        {
            var config = settings.GetSection("File:Authorization:" + kind);
            if (config["ExpireEnabled"] != "true") continue;
            try
            {
                await ExpireAsync(kind, config, cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                log.LogWarning("File {Kind} expiry failed, retry at next scan", kind);
                failed = true;
            }
        }
        if (failed) throw new InvalidOperationException("File expiry unavailable");
    }

    private async Task ExpireAsync(string kind, IConfiguration config, CancellationToken ct)
    {
        if (!Guid.TryParseExact(config["TenantId"], "D", out var tenant) || tenant == Guid.Empty ||
            config["Revision"] is not { Length: > 0 } revision ||
            config["ExpireExecutor"] is not { Length: >= 32 } executor ||
            config["ExpireClientId"] is not { Length: > 0 } client ||
            config["ExpireSecret"] is not { Length: >= 32 } secret ||
            client == config["OnlineClientId"] || client == config["WorkerClientId"] ||
            !Uri.TryCreate(settings["Issuer"], UriKind.Absolute, out var issuer) || issuer.Scheme != "https" ||
            issuer.UserInfo.Length != 0) throw new InvalidOperationException();

        using var auth = clients.CreateClient("ExpiryIssuer");
        using var response = await auth.PostAsync(new Uri(issuer, "/connect/token"), new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials", ["client_id"] = client,
                ["client_secret"] = secret, ["target_application"] = "File"
            }), ct);
        var result = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(
            new JsonSerializerOptions { AllowDuplicateProperties = false }, ct);
        if (!string.Equals(result.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException();
        var operation = "File" + kind + ".Expire";
        using var authority = clients.CreateClient("FileAuthorization");
        var guard = new TaskAuthorization(authority, executor, "File", operation, operation, revision);
        var task = Guid.NewGuid();
        await guard.RunSystemAsync(task, result.GetProperty("access_token").GetString()!, async () =>
        {
            using var unit = units.Begin(isTransactional: true, requiresNew: true);
            var removed = await files.ExpireAsync(tenant, kind, clock.GetUtcNow().ToUnixTimeMilliseconds(), ct);
            await unit.CompleteAsync(ct);
            log.LogInformation("File {Operation} actor {Actor} task {Task} decision {Decision} removed {Count} targets {Targets}",
                operation, guard.Current!.Actor, task, guard.Current.DecisionId, removed.Length, string.Join(",", removed));
        }, ct);
    }
}
