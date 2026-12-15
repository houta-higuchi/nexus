using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore.Repositories;

public class EfCoreIamAppRepository : EfCoreRepository<IamDbContext, IamApp, Guid>, IIamAppRepository
{
    public EfCoreIamAppRepository(IDbContextProvider<IamDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    public async Task<IamApp?> FindByCodeAsync(
        string code,
        bool includeDetails = false,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet.FirstOrDefaultAsync(x => x.Code == code, cancellationToken);
    }

    public async Task<bool> CodeExistsAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet.AnyAsync(x => x.Code == code, cancellationToken);
    }
}
