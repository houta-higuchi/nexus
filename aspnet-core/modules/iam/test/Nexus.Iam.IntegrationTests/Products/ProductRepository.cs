using Microsoft.EntityFrameworkCore;
using Nexus.Application.Authorization;
using Volo.Abp.Authorization;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductRepository
{
    private readonly ProductDatabase database;
    private readonly AuthorizationExecution<RowAuthorization> execution;
    private readonly ICurrentUser actor;
    private readonly ICurrentTenant tenant;

    public ProductRepository(ProductDatabase database, AuthorizationExecution<RowAuthorization> execution,
        ICurrentUser actor, ICurrentTenant tenant)
    {
        this.database = database;
        this.execution = execution;
        this.actor = actor;
        this.tenant = tenant;
    }

    internal IQueryable<Product> Query(string? purpose = null)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        return rows.Filter(database.Set<Product>().AsNoTracking(), actor.Id, tenant.Id,
            "Product", p => p.OrganizationId, p => p.OwnerId, purpose: purpose);
    }

    internal async Task<string?> FindAsync(string name, CancellationToken ct)
    {
        var edit = execution.Current?.Operation == "IAM.Product.Edit";
        var item = await Query(edit ? "Load" : "Detail").Where(p => p.Name == name)
            .Select(p => p.Name).SingleOrDefaultAsync(ct);
        if (item == null && edit && await Query("Visibility").AnyAsync(p => p.Name == name, ct))
            throw new AbpAuthorizationException();
        return item;
    }
}
