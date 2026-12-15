using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore.Repositories;

public class EfCoreIamUserRepository : EfCoreRepository<IamDbContext, IamUser, Guid>, IIamUserRepository
{
    public EfCoreIamUserRepository(IDbContextProvider<IamDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    public async Task<IamUser?> FindByUsernameAsync(
        string username,
        bool includeDetails = false,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet.FirstOrDefaultAsync(x => x.Username == username, cancellationToken);
    }

    public async Task<bool> UsernameExistsAsync(
        string username,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet.AnyAsync(x => x.Username == username, cancellationToken);
    }
}
