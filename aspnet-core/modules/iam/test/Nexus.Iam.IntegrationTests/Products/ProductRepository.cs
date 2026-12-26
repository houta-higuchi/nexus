using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nexus.Application.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;
using Coverage = Nexus.Application.Authorization.ExportScope<(string Name, uint Version)>;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductRepository
{
    private readonly ProductExports exports;
    private readonly SyntheticIndex index;
    private readonly MemoryCache costs;
    private readonly ProductOptions options;
    private readonly ProductDatabase database;
    private readonly AuthorizationExecution<RowAuthorization> execution;
    private readonly ICurrentUser actor;
    private readonly ICurrentTenant tenant;

    public ProductRepository(ProductOptions options, ProductDatabase database, AuthorizationExecution<RowAuthorization> execution,
        ICurrentUser actor, ICurrentTenant tenant, MemoryCache costs, SyntheticIndex index, ProductExports exports)
    {
        this.exports = exports;
        this.index = index;
        this.costs = costs;
        this.database = database;
        this.options = options;
        this.execution = execution;
        this.actor = actor;
        this.tenant = tenant;
    }

    internal async Task<ProductFields> RetrieveAsync(string[]? ids, CancellationToken ct)
    {
        const string purpose = "Retrieval";
        var indexed = index.DocumentIds;
        var query = Query(purpose).Where(p => indexed.Contains(p.Name));
        if (ids is { Length: > 0 }) query = query.Where(p => ids.Contains(p.Name));

        return index.Answer(tenant.Id, actor.Id, await ProjectAsync(query, purpose, ct));
    }

    internal async Task<ProductCardPage> CardsAsync(int skip, int take, decimal? minCost, string? sort,
        string? aggregate, string? group, CancellationToken ct)
    {
        // Keep the proof and SQL operations on the same data snapshot, including project membership.
        await using var transaction = await database.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.RepeatableRead, ct);
        var query = Query("List");
        var capabilities = await CostQueriesAsync(query, ct);
        if (minCost.HasValue && !capabilities.Contains("filter") ||
            sort != null && (sort != "costAmount" || !capabilities.Contains("sort")) ||
            aggregate != null && (aggregate != "costAmount" || !capabilities.Contains("aggregate")) ||
            group != null && (group != "costAmount" || !capabilities.Contains("aggregate")))
            throw new AbpAuthorizationException();

        if (minCost.HasValue) query = query.Where(p => p.CostAmount >= minCost.Value);
        var count = await query.CountAsync(ct);
        decimal? sum = aggregate == null ? null : await query.SumAsync(p => p.CostAmount, ct);
        int? groups = group == null ? null : await query.GroupBy(p => p.CostAmount).CountAsync(ct);
        var ordered = sort == null ? query.OrderBy(p => p.Name) : query.OrderBy(p => p.CostAmount).ThenBy(p => p.Name);
        var page = ordered.Skip(Math.Max(0, skip)).Take(take is > 0 and <= 100 ? take : 20);
        var items = await ProjectAsync(page, "List", ct);
        await transaction.CommitAsync(ct);
        return new ProductCardPage(count, items, capabilities, sum, groups);
    }

    private async Task<string[]> CostQueriesAsync(IQueryable<Product> query, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var projects = ProjectIds();
        var facts = query.Select(p => new
        {
            p.OrganizationId, p.OwnerId, p.Level, p.ProjectId, Member = projects.Contains(p.ProjectId)
        }).Distinct();
        var capabilities = new List<string> { "filter", "sort", "aggregate" };
        var any = false;
        await foreach (var item in facts.AsAsyncEnumerable().WithCancellation(ct))
        {
            any = true;
            capabilities.RemoveAll(permission => !rows.CanQuery(actor.Id, tenant.Id, ("Product", "Read", "List"),
                item.OrganizationId, item.OwnerId, "costAmount", permission,
                (item.OrganizationId, item.Level), (item.ProjectId, item.Member)));
            if (capabilities.Count == 0) break;
        }
        return any ? capabilities.ToArray() : [];
    }

    internal async Task<ProductCard?> CardAsync(string name, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var query = Query("Detail").Where(p => p.Name == name);
        var projects = ProjectIds();
        var item = await query.Select(p => new
        {
            p.Name, p.OrganizationId, p.OwnerId, p.Level, p.CustomerPhone, p.ProjectId,
            Member = projects.Contains(p.ProjectId), Version = EF.Property<uint>(p, "Version")
        }).SingleOrDefaultAsync(ct);
        if (item == null) return null;

        var use = ("Product", "Read", "Detail");
        ProductCard Project(decimal? cost)
        {
            var (fields, actions) = rows.Project(actor.Id, tenant.Id, use, item.OrganizationId, item.OwnerId,
                new() { ["name"] = item.Name, ["customerPhone"] = item.CustomerPhone, ["costAmount"] = cost },
                (item.OrganizationId, item.Level), (item.ProjectId, item.Member));
            return new ProductCard(fields, actions);
        }

        // A visible null keeps its key. Hidden costs must never open the cache.
        var preview = Project(null);
        if (!preview.Fields.ContainsKey("costAmount")) return preview;

        var key = (tenant.Id, actor.Id, rows.Operation, use, item.Name, item.Version);
        if (costs.TryGetValue(key, out decimal? cached)) return Project(cached);

        // On a miss read only the same authorized version. Never cache the card or phone.
        var current = await query.Where(p => EF.Property<uint>(p, "Version") == item.Version)
            .Select(p => new { p.CostAmount }).SingleOrDefaultAsync(ct);
        if (current == null) return null;
        var card = Project(current.CostAmount);
        if (card.Fields.TryGetValue("costAmount", out var value))
            costs.Set(key, (decimal?)value, new MemoryCacheEntryOptions().SetSize(1)
                .SetAbsoluteExpiration(TimeSpan.FromMinutes(5)));
        return card;
    }

    private IQueryable<Guid> ProjectIds() => options.Memberships(database, tenant.Id, actor.Id) ??
        database.Set<ProjectMembership>().Where(_ => false).Select(m => m.ProjectId);

    private async Task<ProductCard[]> ProjectAsync(IQueryable<Product> query, string purpose, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var projects = ProjectIds();
        var values = await query.Select(p => new
            {
                p.OrganizationId, p.OwnerId, p.Level, p.Name, p.CustomerPhone, p.CostAmount, p.ProjectId,
                Member = projects.Contains(p.ProjectId)
            })
            .ToArrayAsync(ct);
        return values.Select(p =>
        {
            var (fields, actions) = rows.Project(actor.Id, tenant.Id, ("Product", "Read", purpose), p.OrganizationId,
                p.OwnerId, new() { ["name"] = p.Name, ["costAmount"] = p.CostAmount, ["customerPhone"] = p.CustomerPhone },
                (p.OrganizationId, p.Level), (p.ProjectId, p.Member));
            return new ProductCard(fields, actions);
        }).ToArray();
    }

    internal Task<ProductExport> DownloadAsync(Guid id, CancellationToken ct) =>
        exports.DownloadAsync(id, actor.Id, async columns =>
            (await ExportAsync(columns, false, ct, capture: true, checkOnly: true)).Scope!);

    internal async Task<(ProductExport File, Coverage? Scope)> ExportAsync(string[]? field, bool options,
        CancellationToken ct, bool capture = false, bool checkOnly = false)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        string[] columns = ["name", "costAmount", "customerPhone"];
        string[] selected = options ? columns : field is { Length: > 0 } ? field : ["name"];
        if (selected.Length > columns.Length || selected.Intersect(columns).Count() != selected.Length)
            throw new AbpAuthorizationException();

        // Selectors and download checks do not need the current sensitive values.
        var name = !options && !checkOnly && selected.Contains("name");
        var cost = !options && !checkOnly && selected.Contains("costAmount");
        var phone = !options && !checkOnly && selected.Contains("customerPhone");
        var cells = capture ? new List<((string, uint), string, string?)>() : null;
        var projects = ProjectIds();
        var query = Query("Download").OrderBy(p => p.Name).Select(p => new
        {
            p.OrganizationId, p.OwnerId, p.Level, p.ProjectId, Member = projects.Contains(p.ProjectId),
            Key = capture ? p.Name : null, Version = capture ? EF.Property<uint>(p, "Version") : 0,
            Name = name ? p.Name : null, Cost = cost ? p.CostAmount : null, Phone = phone ? p.CustomerPhone : null
        });
        var available = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<ProductFields>();
        await foreach (var item in query.AsAsyncEnumerable().WithCancellation(ct))
        {
            var masks = capture ? new Dictionary<string, string?>() : null;
            var (fields, _) = rows.Project(actor.Id, tenant.Id, ("Product", "Export", "Download"),
                item.OrganizationId, item.OwnerId, new()
                {
                    ["name"] = item.Name, ["costAmount"] = item.Cost, ["customerPhone"] = item.Phone
                }, (item.OrganizationId, item.Level), (item.ProjectId, item.Member), exportMasks: masks);
            available.UnionWith(fields.Keys);
            if (options) continue;
            var values = fields.Where(pair => selected.Contains(pair.Key)).ToDictionary();
            if (cells != null)
                foreach (var key in values.Keys)
                    cells.Add(((item.Key!, item.Version), key, masks![key]));
            if (!checkOnly && values.Count != 0) items.Add(new ProductFields(values));
        }
        if (options) return (new ProductExport(columns.Where(available.Contains).ToArray(), []), null);
        if (!available.IsSupersetOf(selected)) throw new AbpAuthorizationException();
        var scope = cells == null ? null : new Coverage(actor.Id!.Value, tenant.Id, rows.Operation,
            "Product", "Download", cells);
        return (new ProductExport(selected, items.ToArray()), scope);
    }

    internal IQueryable<Product> Search(string? term, string[]? command)
    {
        var source = Query("List");
        if (command is null or [])
            return string.IsNullOrEmpty(term) ? source : source.Where(p => p.Name.Contains(term));

        if (command is not ["search"]) throw new AbpAuthorizationException();
        var escaped = (term ?? "").Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
        var pattern = "%" + escaped + "%";
        return source.Where(p => EF.Functions.Like(p.Name, pattern, "!"));
    }

    internal IQueryable<Product> Query(string? purpose = null)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var projects = options.Memberships(database, tenant.Id, actor.Id);
        return rows.Filter(database.Set<Product>().AsNoTracking(), actor.Id, tenant.Id,
            "Product", p => p.OrganizationId, p => p.OwnerId, purpose: purpose,
            company: p => p.OrganizationId, level: p => p.Level,
            project: p => p.ProjectId, projectMember: projects == null ? null : p => projects.Contains(p.ProjectId));
    }

    internal async Task<string?> FindNameAsync(string name, CancellationToken ct)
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

    internal async Task CreateCustomerAsync(ProductInput input, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var target = rows.Create(actor.Id, tenant.Id, "OrderingCustomer", input.Fields.Keys);
        database.Add(new OrderingCustomer(0, input.Code(), input.Name(), "", target.Organization, target.Owner, tenant.Id));
        try
        {
            await database.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is System.Data.Common.DbException { SqlState: "23505" })
        {
            throw new BusinessException(IamErrorCodes.DuplicateRecord);
        }
    }

    internal async Task DeleteCustomerAsync(int id, CancellationToken ct)
    {
        var rows = execution.Current ?? throw new AbpAuthorizationException();
        var customer = await rows.Original(database.Set<OrderingCustomer>(), actor.Id, tenant.Id,
                "OrderingCustomer", "Delete", c => c.OrganizationId, c => c.OwnerId)
            .SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new BusinessException(IamErrorCodes.Missing);

        database.Remove(customer);
        try
        {
            await database.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is System.Data.Common.DbException { SqlState: "23503" })
        {
            throw new BusinessException(IamErrorCodes.RecordInUse);
        }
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
