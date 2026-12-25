using Microsoft.EntityFrameworkCore;
using Nexus.Application.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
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

    internal async Task<Nexus.Iam.Pagination.PageResultDto<ProductCard>> CardsAsync(int skip, int take, CancellationToken ct)
    {
        var query = Query("List");
        var count = await query.CountAsync(ct);
        var page = query.OrderBy(p => p.Name).Skip(Math.Max(0, skip)).Take(take is > 0 and <= 100 ? take : 20);
        return new Nexus.Iam.Pagination.PageResultDto<ProductCard>(count, await ProjectAsync(page, "List", ct));
    }

    internal async Task<ProductCard?> CardAsync(string name, CancellationToken ct) =>
        (await ProjectAsync(Query("Detail").Where(p => p.Name == name), "Detail", ct)).SingleOrDefault();

    private async Task<ProductCard[]> ProjectAsync(IQueryable<Product> query, string purpose, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var values = await query.Select(p => new { p.OrganizationId, p.OwnerId, p.Level, p.Name, p.CustomerPhone, p.CostAmount })
            .ToArrayAsync(ct);
        return values.Select(p =>
        {
            var (fields, actions) = rows.Project(actor.Id, tenant.Id, ("Product", "Read", purpose), p.OrganizationId,
                p.OwnerId, new() { ["name"] = p.Name, ["costAmount"] = p.CostAmount, ["customerPhone"] = p.CustomerPhone },
                (p.OrganizationId, p.Level));
            return new ProductCard(fields, actions);
        }).ToArray();
    }

    internal IQueryable<Product> Query(string? purpose = null)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        return rows.Filter(database.Set<Product>().AsNoTracking(), actor.Id, tenant.Id,
            "Product", p => p.OrganizationId, p => p.OwnerId, purpose: purpose,
            company: p => p.OrganizationId, level: p => p.Level);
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

    internal async Task CreateAsync(ProductInput input, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var target = rows.Create(actor.Id, tenant.Id, "Product", input.Fields.Keys, org => (org, 0));
        database.Add(new Product(input.Name(), target.Organization, target.Owner, input.Quantity(), tenant.Id));
        await database.SaveChangesAsync(ct);
    }

    internal Task UpdateAsync(string name, ProductInput input, CancellationToken ct) =>
        ChangeAsync(name, "Edit", input, product => product.SetQuantity(input.Quantity()), ct);

    internal Task TransferAsync(string name, ProductInput input, CancellationToken ct) =>
        ChangeAsync(name, "Transfer", input, product => product.Transfer(input.Destination()), ct);

    internal async Task DeleteAsync(string name, CancellationToken ct)
    {
        var product = await OriginalAsync(name, "Delete", ct);
        database.Remove(product);
        await database.SaveChangesAsync(ct);
    }

    private async Task ChangeAsync(string name, string action, ProductInput input, Action<Product> change, CancellationToken ct)
    {
        var product = await OriginalAsync(name, action, ct);
        Change(product, action, input, change);
        await database.SaveChangesAsync(ct);
    }

    private void Change(Product product, string action, ProductInput input, Action<Product> change)
    {
        var organization = product.OrganizationId;
        var owner = product.OwnerId;
        var level = product.Level;
        change(product);

        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var modified = database.Entry(product).Properties.Where(p => p.IsModified)
            .Select(p => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(p.Metadata.Name));
        rows.RequireChange(actor.Id, tenant.Id, "Product", action, organization, owner,
            product.OrganizationId, product.OwnerId, input.Fields.Keys.Union(modified),
            (organization, level), (product.OrganizationId, product.Level));
    }

    private IQueryable<Product> Originals(string action)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        return rows.Original(database.Set<Product>(), actor.Id, tenant.Id, "Product", action,
            p => p.OrganizationId, p => p.OwnerId, p => p.OrganizationId, p => p.Level);
    }

    private async Task<Product> OriginalAsync(string name, string action, CancellationToken ct)
    {
        var product = await Originals(action).SingleOrDefaultAsync(p => p.Name == name, ct);
        if (product != null) return product;
        if (await Query("Visibility").AnyAsync(p => p.Name == name, ct))
            throw new AbpAuthorizationException();
        throw new BusinessException(IamErrorCodes.Missing);
    }

    internal async Task<int> BatchUpdateAsync(ProductBatchInput input, CancellationToken ct)
    {
        var changes = input.Changes ?? throw new BusinessException(IamErrorCodes.InvalidRequest);
        var quantity = changes.Quantity();
        var selected = await SelectBatchAsync(input, "Edit", ct);
        foreach (var product in selected)
            Change(product, "Edit", changes, p => p.SetQuantity(quantity));
        return await database.SaveChangesAsync(ct);
    }

    internal async Task<int> BatchDeleteAsync(ProductBatchInput input, CancellationToken ct)
    {
        if (input.Changes != null) throw new BusinessException(IamErrorCodes.InvalidRequest);
        var selected = await SelectBatchAsync(input, "Delete", ct);
        database.RemoveRange(selected);
        return await database.SaveChangesAsync(ct);
    }

    private async Task<Product[]> SelectBatchAsync(ProductBatchInput input, string action, CancellationToken ct)
    {
        const int limit = 1000;
        var source = Originals(action);
        if (input.Ids == null)
        {
            var minimum = input.MinQuantity ?? throw new BusinessException(IamErrorCodes.InvalidRequest);
            var selected = await source.Where(p => p.Quantity >= minimum).Take(limit + 1).ToArrayAsync(ct);
            if (selected.Length > limit) throw new BusinessException(IamErrorCodes.InvalidRequest);
            return selected;
        }

        if (input.MinQuantity.HasValue || input.Ids.Length is 0 or > limit || input.Ids.Any(string.IsNullOrWhiteSpace))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        var ids = input.Ids.Distinct(StringComparer.Ordinal).ToArray();
        var products = await source.Where(p => ids.Contains(p.Name)).ToArrayAsync(ct);
        if (products.Length == ids.Length) return products;

        var missing = ids.Except(products.Select(p => p.Name)).ToArray();
        if (await Query("Visibility").CountAsync(p => missing.Contains(p.Name), ct) != missing.Length)
            throw new BusinessException(IamErrorCodes.Missing);
        throw new AbpAuthorizationException();
    }

    internal async Task<ProductFields[]> PartsAsync(string? name, int? id, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var use = ("ProductPart", "Read", "Contents");
        var parents = database.Set<Product>().AsNoTracking();
        var parts = database.Set<ProductPart>().AsNoTracking();
        if (name != null) parents = parents.Where(p => p.Name == name);
        if (id != null) parts = parts.Where(p => p.Id == id);
        var items = await rows.FilterInherited(parts, parents, actor.Id, tenant.Id, use,
                p => p.OrganizationId, p => p.OwnerId,
                (part, product) => new { part.Id, part.Label, product.OrganizationId, product.OwnerId, product.Level },
                p => p.OrganizationId, p => p.Level)
            .OrderBy(p => p.Id).Take(100).ToArrayAsync(ct);
        return items.Select(p => new ProductFields(rows.Project(actor.Id, tenant.Id, use,
            p.OrganizationId, p.OwnerId, new() { ["label"] = p.Label }, (p.OrganizationId, p.Level)).Fields)).ToArray();
    }

    internal async Task<ProductFields> CustomerAsync(int id, string purpose, CancellationToken ct,
        ProductFields? changes = null)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var customer = await rows.Filter(database.Set<OrderingCustomer>().AsNoTracking(), actor.Id, tenant.Id,
                "OrderingCustomer", c => c.OrganizationId, c => c.OwnerId, "Read", purpose)
            .SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new BusinessException(IamErrorCodes.Missing);

        if (changes?.Fields.Count > 0)
            rows.RequireChange(actor.Id, tenant.Id, "OrderingCustomer", "Edit",
                customer.OrganizationId, customer.OwnerId, customer.OrganizationId, customer.OwnerId, changes.Fields.Keys);

        var result = rows.Project(actor.Id, tenant.Id, ("OrderingCustomer", "Read", purpose),
            customer.OrganizationId, customer.OwnerId, new()
            {
                ["name"] = customer.Name, ["address"] = customer.Address,
                ["organizationId"] = customer.OrganizationId, ["ownerId"] = customer.OwnerId
            });
        return new ProductFields(result.Fields);
    }

    internal async Task<ProductFields> OrderAsync(string number, int customerId, ProductFields customer, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var target = rows.Create(actor.Id, tenant.Id, "ProductOrder", ["number", "customerId"]);
        var summary = await CustomerAsync(customerId, "Summary", ct, customer);
        database.Add(new ProductOrder(number, customerId, target.Organization, target.Owner, tenant.Id));
        await database.SaveChangesAsync(ct);
        return summary;
    }
}
