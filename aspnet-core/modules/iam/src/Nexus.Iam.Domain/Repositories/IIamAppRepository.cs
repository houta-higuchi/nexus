using Nexus.Iam.Entities;
using Volo.Abp.Domain.Repositories;

namespace Nexus.Iam.Repositories;

public interface IIamAppRepository : IRepository<IamApp, Guid>
{
    Task<IamApp?> FindByCodeAsync(
        string code,
        bool includeDetails = false,
        CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(
        string code,
        CancellationToken cancellationToken = default);
}
