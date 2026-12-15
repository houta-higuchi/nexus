using Nexus.Iam.Entities;
using Volo.Abp.Domain.Repositories;

namespace Nexus.Iam.Repositories;

public interface IAuthorizationCodeRepository : IRepository<AuthorizationCode, Guid>
{
    Task<AuthorizationCode?> FindByCodeHashAsync(
        string codeHash,
        bool includeDetails = false,
        CancellationToken cancellationToken = default);
}
