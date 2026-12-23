using OpenIddict.Abstractions;
using Volo.Abp.Domain.Services;

namespace Nexus.Iam.Applications;

public class ClientAccessManager : DomainService
{
    private readonly IOpenIddictApplicationManager clients;
    private readonly IApplicationRepository applications;

    public ClientAccessManager(IOpenIddictApplicationManager clients, IApplicationRepository applications)
    {
        this.clients = clients;
        this.applications = applications;
    }

    public async Task<BusinessApplication?> ResolveAsync(string id, string callback, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(callback)) return null;
        var client = await clients.FindByClientIdAsync(id, ct);
        if (client == null || !(await clients.GetRedirectUrisAsync(client, ct)).Contains(callback, StringComparer.Ordinal))
            return null;
        var properties = await clients.GetPropertiesAsync(client, ct);
        if (!properties.TryGetValue("application", out var code)) return null;
        var target = await applications.FindAsync(code.GetString(), ct);
        return target != null && properties.TryGetValue("enabled", out var enabled) && !enabled.GetBoolean()
            ? new BusinessApplication(target.Code, target.Name, target.Home, false, target.Icon) : target;
    }

    public async Task<bool> ClientEnabledAsync(string? id, string application, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || await clients.FindByClientIdAsync(id, ct) is not { } client)
            return false;
        var properties = await clients.GetPropertiesAsync(client, ct);
        return properties.TryGetValue("application", out var code) && code.GetString() == application
            && (!properties.TryGetValue("enabled", out var enabled) || enabled.GetBoolean());
    }
}
