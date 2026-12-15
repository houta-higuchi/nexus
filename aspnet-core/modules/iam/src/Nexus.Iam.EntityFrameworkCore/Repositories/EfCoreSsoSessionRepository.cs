using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore.Repositories;

public class EfCoreSsoSessionRepository : EfCoreRepository<IamDbContext, SsoSession, Guid>, ISsoSessionRepository
{
    public EfCoreSsoSessionRepository(IDbContextProvider<IamDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    public async Task<SsoSession?> FindByTokenHashAsync(
        string tokenHash,
        bool includeDetails = false,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet.FirstOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);
    }
}
