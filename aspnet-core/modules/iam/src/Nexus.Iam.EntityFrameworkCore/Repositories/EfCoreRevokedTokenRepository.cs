using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore.Repositories;

public class EfCoreRevokedTokenRepository : EfCoreRepository<IamDbContext, RevokedToken, Guid>, IRevokedTokenRepository
{
    public EfCoreRevokedTokenRepository(IDbContextProvider<IamDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    public async Task<RevokedToken?> FindByJtiHashAsync(
        string jtiHash,
        bool includeDetails = false,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet.FirstOrDefaultAsync(x => x.JtiHash == jtiHash, cancellationToken);
    }

    public async Task<bool> IsJtiRevokedAsync(
        string jtiHash,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet.AnyAsync(x => x.JtiHash == jtiHash, cancellationToken);
    }

    public async Task DeleteExpiredAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        await dbSet
            .Where(x => x.ExpiresAt <= utcNow)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
