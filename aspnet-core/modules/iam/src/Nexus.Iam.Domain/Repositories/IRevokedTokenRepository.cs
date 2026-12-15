using Nexus.Iam.Entities;
using Volo.Abp.Domain.Repositories;

namespace Nexus.Iam.Repositories;

public interface IRevokedTokenRepository : IRepository<RevokedToken, Guid>
{
    Task<RevokedToken?> FindByJtiHashAsync(
        string jtiHash,
        bool includeDetails = false,
        CancellationToken cancellationToken = default);

    Task<bool> IsJtiRevokedAsync(
        string jtiHash,
        CancellationToken cancellationToken = default);

    Task DeleteExpiredAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}
