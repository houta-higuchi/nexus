namespace Nexus.Application.Contracts.Authorization;

// Local provider contract. Identity and delegation come from IAM, never from the editor.
public interface IPermissionOptionProvider
{
    bool Matches(string application, string module, string resource, string field, string provider);

    Task<PermissionOptionsDto> SearchAsync(Guid? tenant, Guid manager, Guid[]? organizations,
        PermissionOptionInput input, CancellationToken ct);

    Task<bool> IsActiveAsync(Guid? tenant, string field, Guid code, CancellationToken ct);

    Task<bool> CanAssignAsync(Guid? tenant, Guid manager, Guid[]? organizations,
        string field, Guid code, CancellationToken ct);
}
