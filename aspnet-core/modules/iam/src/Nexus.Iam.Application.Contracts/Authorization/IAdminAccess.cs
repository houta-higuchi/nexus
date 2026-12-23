using Nexus.Iam.Registration;

namespace Nexus.Iam.Authorization;

public interface IAdminAccess
{
    Task RequireAsync(CancellationToken ct, params string[] operations);
    Task RecordDenialAsync(string action, string? target);
    void RequireOwner(Guid? id);
    Task<List<ApplicationInput>> ApplicationsAsync(Guid userId, int page, CancellationToken ct);
    Task<HashSet<string>> PermissionsAsync(Guid userId, string code, CancellationToken ct = default);
}
