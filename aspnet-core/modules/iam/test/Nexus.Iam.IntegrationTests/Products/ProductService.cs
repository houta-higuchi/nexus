using Microsoft.EntityFrameworkCore;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.IntegrationTests.Products;

public class ProductService : ApplicationService, IProductAppService
{
    private readonly ProductRepository products;

    public ProductService(ProductRepository products)
    {
        this.products = products;
    }

    public virtual Task<ProductFields> RetrieveAsync(string[]? ids, CancellationToken ct) =>
        products.RetrieveAsync(ids, ct);

    public virtual Task<ProductCardPage> CardsAsync(int skip, int take, decimal? minCost, string? sort,
        string? aggregate, string? group, CancellationToken ct) =>
        products.CardsAsync(skip, take, minCost, sort, aggregate, group, ct);

    public virtual Task<ProductCard?> CardAsync(string name, CancellationToken ct) =>
        products.CardAsync(name, ct);

    public virtual Task<ProductPage> ListAsync(int skip, int take, string? term, string[]? command, CancellationToken ct) =>
        PageAsync(products.Search(term, command), skip, take, ct);

    public virtual Task<ProductPage> CombinedAsync(CancellationToken ct) =>
        PageAsync(products.Query(), 0, 20, ct);

    private static async Task<ProductPage> PageAsync(IQueryable<Product> rows, int skip, int take, CancellationToken ct)
    {
        var total = await rows.CountAsync(ct);
        var sum = await rows.SumAsync(p => p.Quantity, ct);
        var items = await rows.OrderBy(p => p.Name).Skip(Math.Max(0, skip))
            .Take(take is > 0 and <= 100 ? take : 20).Select(p => p.Name).ToArrayAsync(ct);
        return new ProductPage(total, sum, items);
    }

    public virtual Task<string?> DetailAsync(string name, CancellationToken ct) => products.FindNameAsync(name, ct);

    public virtual Task<string?> EditAsync(string name, CancellationToken ct) => products.FindNameAsync(name, ct);

    public virtual async Task<ProductExport> ExportAsync(string[]? field, bool options, Guid? result, CancellationToken ct) =>
        result is Guid id ? await products.DownloadAsync(id, ct) : (await products.ExportAsync(field, options, ct)).File;

    public virtual Task CreateAsync(ProductInput input, CancellationToken ct) => products.CreateAsync(input, ct);

    public virtual Task UpdateAsync(string name, ProductInput input, CancellationToken ct) =>
        products.UpdateAsync(name, input, ct);

    public virtual Task TransferAsync(string name, ProductInput input, CancellationToken ct) =>
        products.TransferAsync(name, input, ct);

    public virtual Task DeleteAsync(string name, CancellationToken ct) => products.DeleteAsync(name, ct);

    public virtual Task<int> BatchUpdateAsync(ProductBatchInput input, CancellationToken ct) =>
        products.BatchUpdateAsync(input, ct);

    public virtual Task<int> BatchDeleteAsync(ProductBatchInput input, CancellationToken ct) =>
        products.BatchDeleteAsync(input, ct);

    public virtual Task<ProductFields[]> PartsAsync(string name, CancellationToken ct) =>
        products.PartsAsync(name, null, ct);

    public virtual async Task<ProductFields?> PartAsync(int id, CancellationToken ct) =>
        (await products.PartsAsync(null, id, ct)).SingleOrDefault();

    [Volo.Abp.Auditing.DisableAuditing]
    public virtual Task CreateCustomerAsync(ProductInput input, CancellationToken ct) =>
        products.CreateCustomerAsync(input, ct);

    public virtual Task DeleteCustomerAsync(int id, CancellationToken ct) => products.DeleteCustomerAsync(id, ct);

    public virtual Task<ProductFields> CustomerAsync(int id, CancellationToken ct) =>
        products.CustomerAsync(id, "Detail", ct);

    [Volo.Abp.Auditing.DisableAuditing]
    public virtual Task<ProductFields> OrderAsync(string number, int customerId, ProductFields customer, CancellationToken ct) =>
        products.OrderAsync(number, customerId, customer, ct);
}
