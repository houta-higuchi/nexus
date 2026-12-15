using Nexus.Iam.Entities;
using Volo.Abp.Domain.Repositories;

namespace Nexus.Iam.Repositories;

public interface IIamUserRepository : IRepository<IamUser, Guid>
{
    Task<IamUser?> FindByUsernameAsync(
        string username,
        bool includeDetails = false,
        CancellationToken cancellationToken = default);

    Task<bool> UsernameExistsAsync(
        string username,
        CancellationToken cancellationToken = default);
}
