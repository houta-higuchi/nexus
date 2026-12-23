using Nexus.Iam.Applications;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using static Nexus.Iam.Errors.IamErrorCodes;

namespace Nexus.Iam.Registration;

public class RegistrationAppService : ApplicationService, IRegistrationAppService
{
    private readonly ApplicationManager registration;
    private readonly IAdminAccess authorization;
    private readonly IApplicationRepository applications;
    private readonly IOpenIddictApplicationManager clients;
    private readonly IdentitySecurityLogManager audit;

    public RegistrationAppService(
        ApplicationManager registration,
        IAdminAccess authorization,
        IApplicationRepository applications,
        IOpenIddictApplicationManager clients,
        IdentitySecurityLogManager audit)
    {
        this.registration = registration;
        this.authorization = authorization;
        this.applications = applications;
        this.clients = clients;
        this.audit = audit;
    }

    public virtual async Task<List<ApplicationInput>> GetApplicationsAsync(int? page, CancellationToken ct)
    {
        if (page is < 1 or > 40000000)
            throw new BusinessException(InvalidRequest);
        return await ApplicationsAsync(page ?? 1, ct);
    }

    public virtual async Task CreateApplicationAsync(ApplicationInput input, CancellationToken ct)
    {
        await SaveApplicationAsync(null, input, ct);
    }

    public virtual async Task UpdateApplicationAsync(string code, ApplicationInput input, CancellationToken ct)
    {
        await SaveApplicationAsync(code, input, ct);
    }

    public virtual async Task<List<ClientInput>> GetClientsAsync(int? page, CancellationToken ct)
    {
        if (page is < 1 or > 40000000)
            throw new BusinessException(InvalidRequest);
        return await ClientsAsync(page ?? 1, ct);
    }

    public virtual async Task<ClientSecretDto> CreateClientAsync(ClientInput input, CancellationToken ct)
    {
        var secret = await SaveClientAsync(null, input, ct);
        return new ClientSecretDto(secret!);
    }

    public virtual async Task<ClientSecretDto> RotateAsync(string id, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Clients");
        var rotation = await registration.RotateAsync(id, ct) ?? throw new BusinessException(Missing);
        await RecordAsync("ClientSecretRotated", rotation.Application, id, rotation.Enabled);
        return new ClientSecretDto(rotation.Secret);
    }

    public virtual async Task UpdateClientAsync(string id, ClientInput input, CancellationToken ct)
    {
        await SaveClientAsync(id, input, ct);
    }

    private async Task SaveApplicationAsync(string? code, ApplicationInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Applications");
        var application = new BusinessApplication(input.Code, input.Name, input.Home, input.Enabled, input.Icon);
        (await registration.SaveAsync(code, application, ct)).Check(InvalidRegistration, DuplicateIdentifier);
        await RecordAsync(code == null ? "ApplicationCreated" : "ApplicationUpdated", input.Code, null, input.Enabled);
    }

    private async Task<string?> SaveClientAsync(string? id, ClientInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Clients");
        var client = new ClientRegistration(input.ClientId, input.Application, input.Name, input.Callback,
            input.Logout, input.Scope, input.Enabled);
        var (result, secret) = await registration.SaveClientAsync(id, client, ct);
        result.Check(InvalidRegistration, DuplicateIdentifier);
        await RecordAsync(id == null ? "ClientCreated" : "ClientUpdated", input.Application, input.ClientId, input.Enabled);
        return secret;
    }

    private async Task<List<ApplicationInput>> ApplicationsAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Applications");
        return (await applications.ListAsync(page, ct))
            .Select(a => new ApplicationInput(a.Code, a.Name, a.Home, a.Icon, a.Enabled)).ToList();
    }

    private Task RecordAsync(string action, string application, string? id, bool enabled) =>
        audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = action, ClientId = application,
            ExtraProperties = { ["TargetClient"] = id ?? "", ["Enabled"] = enabled }
        });

    private async Task<List<ClientInput>> ClientsAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Clients");
        var items = new List<ClientInput>();
        await foreach (var client in clients.ListAsync(50, (page - 1) * 50, ct))
        {
            var descriptor = new OpenIddictApplicationDescriptor();
            await clients.PopulateAsync(descriptor, client, ct);
            items.Add(new ClientInput(descriptor.ClientId!, descriptor.Properties["application"].GetString()!,
                descriptor.DisplayName!, descriptor.RedirectUris.Single().AbsoluteUri,
                descriptor.PostLogoutRedirectUris.Single().AbsoluteUri, ApplicationManager.Scope,
                !descriptor.Properties.TryGetValue("enabled", out var enabled) || enabled.GetBoolean()));
        }
        return items;
    }
}
