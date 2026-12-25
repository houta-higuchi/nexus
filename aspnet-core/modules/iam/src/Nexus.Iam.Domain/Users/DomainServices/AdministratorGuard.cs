using Volo.Abp.DependencyInjection;
using Volo.Abp.Timing;

namespace Nexus.Iam.Users;

public sealed class AdministratorGuard : Volo.Abp.Domain.Services.DomainService
{
    private readonly IUserDirectoryRepository directory;
    private readonly IClock clock;

    public AdministratorGuard(IUserDirectoryRepository directory, IClock clock)
    {
        this.directory = directory;
        this.clock = clock;
    }

    public const string Role = "系统管理员";

    public Task LockAsync(CancellationToken ct) => directory.LockAdministratorsAsync(ct);

    public async Task<bool> IsPlatformAsync(Guid userId, CancellationToken ct) =>
        (await directory.AdministratorsAsync(userId, new DateTimeOffset(clock.Now), ct)).IsAdministrator;

    public async Task<bool> CanRemoveAsync(Guid userId, CancellationToken ct)
    {
        var status = await directory.AdministratorsAsync(userId, new DateTimeOffset(clock.Now), ct);
        return !status.IsAdministrator || status.HasOtherActiveAdministrator;
    }
}
