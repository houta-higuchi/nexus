using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nexus.Iam.Applications;
using Nexus.Iam.Errors;
using Nexus.Iam.Roles;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Nexus.Iam.Machines;

public sealed class MachineManager : DomainService
{
    private readonly IOpenIddictApplicationManager clients;
    private readonly IApplicationRepository applications;
    private readonly IMachineRepository machines;

    public MachineManager(IOpenIddictApplicationManager clients, IApplicationRepository applications, IMachineRepository machines)
    {
        this.clients = clients;
        this.applications = applications;
        this.machines = machines;
    }

    private async Task<bool> HasValidBindingAsync(MachineIdentity identity, CancellationToken ct) =>
        identity.RequiresFactory()
            ? identity.OrganizationId is Guid id && await machines.IsFactoryAsync(id, ct)
            : identity.OrganizationId == null;

    public async Task<string> RegisterAsync(MachineIdentity identity, Guid[] roleIds, bool enabled, CancellationToken ct)
    {
        if (identity.ClientId == null || !Regex.IsMatch(identity.ClientId, @"\A[A-Za-z0-9_-]{1,100}\z")
            || !await HasValidBindingAsync(identity, ct)
            || string.IsNullOrEmpty(identity.Application) || await applications.FindAsync(identity.Application, ct) == null)
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        if (await clients.FindByClientIdAsync(identity.ClientId, ct) != null)
            throw new BusinessException(RegistrationErrorCodes.DuplicateIdentifier);
        await UpdateAsync(identity, 0, roleIds, enabled, ct);
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await clients.CreateAsync(new OpenIddictApplicationDescriptor
        {
            DisplayName = identity.Name, ClientId = identity.ClientId, ClientSecret = secret,
            ClientType = ClientTypes.Confidential,
            Permissions = { Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials },
            Properties =
            {
                ["application"] = JsonSerializer.SerializeToElement(identity.Application),
                ["machineId"] = JsonSerializer.SerializeToElement(identity.Id)
            }
        }, ct);
        await machines.AddAsync(identity);
        return secret;
    }

    public async Task UpdateAsync(MachineIdentity identity, long version, Guid[] roleIds, bool enabled, CancellationToken ct)
    {
        if (roleIds == null || roleIds.Length > 100 ||
            roleIds.Length > 0 && !await machines.EligibleAsync(identity.Kind, roleIds, ct))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        identity.Update(version, enabled, roleIds);
    }

    public async Task<(MachineIdentity Identity, List<RoleFeatures> Roles)?> ResolveAsync(
        string clientId, string application, CancellationToken ct)
    {
        if (await machines.ByClientAsync(clientId, ct) is not { } identity ||
            !await HasValidBindingAsync(identity, ct) ||
            await applications.FindAsync(identity.Application, ct) is not { Enabled: true } ||
            await applications.FindAsync(application, ct) is not { Enabled: true } ||
            await clients.FindByClientIdAsync(clientId, ct) is not { } client)
            return null;
        var properties = await clients.GetPropertiesAsync(client, ct);
        if (!properties.TryGetValue("machineId", out var id) || id.GetGuid() != identity.Id ||
            !properties.TryGetValue("application", out var owner) || owner.GetString() != identity.Application ||
            properties.TryGetValue("enabled", out var enabled) && !enabled.GetBoolean()) return null;
        var roles = await machines.AuthorizedRolesAsync(identity, application, ct);
        return roles.Count == 0 ? null : (identity, roles);
    }
}
