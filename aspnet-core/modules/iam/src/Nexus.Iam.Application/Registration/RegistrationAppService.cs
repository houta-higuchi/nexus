using Nexus.Iam.Applications;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Pagination;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using static Nexus.Iam.Errors.IamErrorCodes;
using static Nexus.Iam.Errors.RegistrationErrorCodes;

namespace Nexus.Iam.Registration;

public class RegistrationAppService : ApplicationService, IRegistrationAppService
{
    private readonly ApplicationManager registration;
    private readonly IAdminOperationAccess authorization;
    private readonly IApplicationRepository applications;
    private readonly IOpenIddictApplicationManager clients;
    private readonly IdentitySecurityLogManager audit;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;

    public RegistrationAppService(
        ApplicationManager registration,
        IAdminOperationAccess authorization,
        IApplicationRepository applications,
        IOpenIddictApplicationManager clients,
        IdentitySecurityLogManager audit,
        IObjectMapper<NexusIamApplicationModule> mapper)
    {
        this.registration = registration;
        this.authorization = authorization;
        this.applications = applications;
        this.clients = clients;
        this.audit = audit;
        this.mapper = mapper;
    }

    public virtual async Task<List<ApplicationSummaryDto>> GetApplicationsAsync(int? page, CancellationToken ct)
    {
        var number = PageLimits.Registration(page);
        await authorization.RequireOperationAsync<IRegistrationAppService>(ct);
        return await ApplicationsAsync(number, ct);
    }

    public virtual async Task CreateApplicationAsync(CreateApplicationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRegistrationAppService>(ct);
        await SaveApplicationAsync(null, new BusinessApplication(
            code: input.Code, name: input.Name, home: input.Home, enabled: input.Enabled, icon: input.Icon), ct);
    }

    public virtual async Task UpdateApplicationAsync(string code, UpdateApplicationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRegistrationAppService>(ct);
        await SaveApplicationAsync(code, new BusinessApplication(
            code: input.Code, name: input.Name, home: input.Home, enabled: input.Enabled, icon: input.Icon), ct);
    }

    public virtual async Task<List<ClientSummaryDto>> GetClientsAsync(int? page, CancellationToken ct)
    {
        var number = PageLimits.Registration(page);
        await authorization.RequireOperationAsync<IRegistrationAppService>(ct);
        return await ClientsAsync(number, ct);
    }

    public virtual async Task<ClientSecretDto> CreateClientAsync(CreateClientInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRegistrationAppService>(ct);
        var secret = await SaveClientAsync(null, new ClientRegistration(
            clientId: input.ClientId, application: input.Application, name: input.Name,
            callback: input.Callback, logout: input.Logout, scope: input.Scope, enabled: input.Enabled), ct);
        return new ClientSecretDto(secret!);
    }

    public virtual async Task<ClientSecretDto> RotateAsync(string id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRegistrationAppService>(ct);
        var rotation = await registration.RotateAsync(id, ct) ?? throw new BusinessException(Missing);
        await RecordAsync("ClientSecretRotated", rotation.Application, id, rotation.Enabled);
        return new ClientSecretDto(rotation.Secret);
    }

    public virtual async Task UpdateClientAsync(string id, UpdateClientInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRegistrationAppService>(ct);
        await SaveClientAsync(id, new ClientRegistration(
            clientId: input.ClientId, application: input.Application, name: input.Name,
            callback: input.Callback, logout: input.Logout, scope: input.Scope, enabled: input.Enabled), ct);
    }

    private async Task SaveApplicationAsync(string? code, BusinessApplication application, CancellationToken ct)
    {
        (await registration.SaveAsync(code, application, ct)).ThrowIfFailed(InvalidRegistration, DuplicateIdentifier);
        await RecordAsync(code == null ? "ApplicationCreated" : "ApplicationUpdated", application.Code, null, application.Enabled);
    }

    private async Task<string?> SaveClientAsync(string? id, ClientRegistration client, CancellationToken ct)
    {
        var (result, secret) = await registration.SaveClientAsync(id, client, ct);
        result.ThrowIfFailed(InvalidRegistration, DuplicateIdentifier);
        await RecordAsync(id == null ? "ClientCreated" : "ClientUpdated", client.Application, client.ClientId, client.Enabled);
        return secret;
    }

    private async Task<List<ApplicationSummaryDto>> ApplicationsAsync(int page, CancellationToken ct)
    {
        return (await applications.ListAsync(page, ct))
            .Select(mapper.Map<BusinessApplication, ApplicationSummaryDto>).ToList();
    }

    private Task RecordAsync(string action, string application, string? id, bool enabled) =>
        audit.SaveAsync(new AdminSecurityLogContext
        {
            Action = action, ClientId = application,
            ExtraProperties = { ["TargetClient"] = id ?? "", ["Enabled"] = enabled }
        });

    private async Task<List<ClientSummaryDto>> ClientsAsync(int page, CancellationToken ct)
    {
        var items = new List<ClientSummaryDto>();
        await foreach (var client in clients.ListAsync(PageLimits.CatalogPageSize, (page - 1) * PageLimits.CatalogPageSize, ct))
        {
            var descriptor = new OpenIddictApplicationDescriptor();
            await clients.PopulateAsync(descriptor, client, ct);
            items.Add(new ClientSummaryDto(descriptor.ClientId!, descriptor.Properties["application"].GetString()!,
                descriptor.DisplayName!, descriptor.RedirectUris.Single().AbsoluteUri,
                descriptor.PostLogoutRedirectUris.Single().AbsoluteUri, ApplicationManager.Scope,
                !descriptor.Properties.TryGetValue("enabled", out var enabled) || enabled.GetBoolean()));
        }
        return items;
    }
}
