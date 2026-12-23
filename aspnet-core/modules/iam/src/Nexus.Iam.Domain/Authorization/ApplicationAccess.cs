using Nexus.Iam.Roles;
using Volo.Abp.Domain.Services;

namespace Nexus.Iam.Authorization;

public class ApplicationAccess : DomainService
{
    private readonly IRoleRepository roles;

    public ApplicationAccess(IRoleRepository roles)
    {
        this.roles = roles;
    }

    public async Task<HashSet<string>> PermissionsAsync(Guid userId, string code, CancellationToken ct)
    {
        return ForApplication(code, await roles.GrantsAsync(userId, code, ct));
    }

    public static HashSet<string> ForApplication(string code, IEnumerable<string> grants)
    {
        var access = code + ApplicationGrants.AccessSuffix;
        var prefix = code + ".";
        var effective = grants.Where(name => name == access ||
            (name.StartsWith(prefix, StringComparison.Ordinal) && ApplicationGrants.Features.Contains(name)))
            .ToHashSet(StringComparer.Ordinal);
        return effective.Contains(access) ? effective : [];
    }
}
