using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore.Repositories;

public class EfCoreAuthorizationCodeRepository : EfCoreRepository<IamDbContext, AuthorizationCode, Guid>, IAuthorizationCodeRepository
{
    public EfCoreAuthorizationCodeRepository(IDbContextProvider<IamDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    public async Task<AuthorizationCode?> FindByCodeHashAsync(
        string codeHash,
        bool includeDetails = false,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet.FirstOrDefaultAsync(x => x.CodeHash == codeHash, cancellationToken);
    }
}
