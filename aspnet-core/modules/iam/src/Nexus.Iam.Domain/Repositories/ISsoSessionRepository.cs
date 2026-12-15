using Nexus.Iam.Entities;
using Volo.Abp.Domain.Repositories;

namespace Nexus.Iam.Repositories;

public interface ISsoSessionRepository : IRepository<SsoSession, Guid>
{
    Task<SsoSession?> FindByTokenHashAsync(
        string tokenHash,
        bool includeDetails = false,
        CancellationToken cancellationToken = default);
}
