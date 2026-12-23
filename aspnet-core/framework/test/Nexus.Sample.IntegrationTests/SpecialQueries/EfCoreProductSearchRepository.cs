using Microsoft.EntityFrameworkCore;
using Nexus.Sample.IntegrationTests.Data;
using Nexus.Sample.IntegrationTests.Products;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Sample.IntegrationTests.SpecialQueries;

[ExposeServices(typeof(IProductSearchRepository))]
public class EfCoreProductSearchRepository : EfCoreRepository<CatalogDbContext, Product, Guid>,
    IProductSearchRepository, ITransientDependency
{
    public EfCoreProductSearchRepository(IDbContextProvider<CatalogDbContext> contexts) : base(contexts)
    {
    }

    public virtual async Task<Guid?> FindFirstIdAsync(string pattern, CancellationToken cancellationToken = default)
    {
        var query = await GetQueryableAsync();
        return await query.Where(product => EF.Functions.ILike(product.Name, pattern))
            .OrderBy(product => product.Id)
            .Select(product => (Guid?)product.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
