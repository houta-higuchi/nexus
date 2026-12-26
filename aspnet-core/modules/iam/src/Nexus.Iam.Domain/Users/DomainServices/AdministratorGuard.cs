using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Volo.Abp;
using Volo.Abp.Uow;
using Volo.Abp.Timing;

namespace Nexus.Iam.Users;

public sealed class AdministratorGuard : Volo.Abp.Domain.Services.DomainService
{
    private readonly IUserDirectoryRepository directory;
    private readonly IClock clock;

    private readonly IManifestRepository manifests;
    private readonly IUnitOfWorkManager units;

    public AdministratorGuard(IUserDirectoryRepository directory, IClock clock, IManifestRepository manifests,
        IUnitOfWorkManager units)
    {
        this.directory = directory;
        this.clock = clock;
        this.manifests = manifests;
        this.units = units;
    }

    public const string Role = "系统管理员";

    public Task LockAsync(CancellationToken ct) => directory.LockAdministratorsAsync(ct);

    public async Task<bool> IsPlatformAsync(Guid userId, CancellationToken ct) =>
        (await directory.AdministratorsAsync(userId, new DateTimeOffset(clock.Now), ct)).IsAdministrator;

    // Check the pending write under the same administrator lock. Failure rolls the entire unit back.
    public async Task RequireManagementAsync(CancellationToken ct, PermissionManifest? replacement = null)
    {
        var management = replacement ?? (await manifests.CurrentAsync("IAM", ct))
            .SingleOrDefault(m => m.Module == IamMigration.Management);
        if (management == null || !IamMigration.IsActive(management)) return;
        // Rollback can deliberately close unproven operations in the published contract.
        // An online override cannot turn off an operation the contract still requires.
        var required = management.Read().GetProperty("apis").EnumerateArray()
            .Where(api => api.GetProperty("enabled").GetBoolean())
            .Select(api => api.GetProperty("code").GetString()!).ToHashSet(StringComparer.Ordinal);
        var apis = management.Effective().GetProperty("apis").EnumerateArray()
            .Where(api => required.Contains(api.GetProperty("code").GetString()!)).ToArray();
        await units.Current!.SaveChangesAsync(ct);
        var now = new DateTimeOffset(clock.Now);
        const int size = 50;
        for (var offset = 0; ; offset += size)
        {
            var candidates = await directory.AdministratorFeaturesAsync(now, offset, size, ct);
            foreach (var candidate in candidates)
            {
                var features = candidate.ToHashSet(StringComparer.Ordinal);
                if (apis.All(api => FeatureRule.Allows(api, api.GetProperty("operation").GetString()!, features)))
                    return;
            }
            if (candidates.Count < size) throw new BusinessException(UserErrorCodes.LastAdministrator);
        }
    }

    public async Task<bool> CanRemoveAsync(Guid userId, CancellationToken ct)
    {
        var status = await directory.AdministratorsAsync(userId, new DateTimeOffset(clock.Now), ct);
        return !status.IsAdministrator || status.HasOtherActiveAdministrator;
    }
}
