using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.HttpApi;

namespace Nexus.Iam.IntegrationTests.Products;

[Route("api/iam/products")]
[IamEndpoint]
[IgnoreAntiforgeryToken]
public class ProductController : ControllerBase, IProductAppService
{
    private readonly ProductService service;

    public ProductController(ProductService service)
    {
        this.service = service;
    }

    [HttpGet("retrieval")]
    public Task<ProductFields> RetrieveAsync([FromQuery] string[]? ids, CancellationToken ct) =>
        service.RetrieveAsync(ids, ct);

    [HttpGet("cards")]
    public Task<ProductCardPage> CardsAsync(int skip, int take, decimal? minCost, string? sort,
        string? aggregate, string? group, CancellationToken ct)
    {
        if (!ModelState.IsValid || Request.Query.Any(pair =>
                pair.Key is not ("skip" or "take" or "minCost" or "sort" or "aggregate" or "group") ||
                pair.Value.Count != 1 || string.IsNullOrWhiteSpace(pair.Value[0])))
            throw new Volo.Abp.Authorization.AbpAuthorizationException();
        return service.CardsAsync(skip, take, minCost, sort, aggregate, group, ct);
    }

    [HttpGet("cards/{name}")]
    public async Task<ProductCard?> CardAsync(string name, CancellationToken ct) =>
        await service.CardAsync(name, ct) ?? throw new Volo.Abp.BusinessException(Errors.IamErrorCodes.Missing);

    [HttpGet]
    public Task<ProductPage> ListAsync(int skip, int take, string? term, [FromQuery] string[]? command, CancellationToken ct) =>
        service.ListAsync(skip, take, term, command, ct);

    [HttpGet("detail/{name}")]
    public async Task<string?> DetailAsync(string name, CancellationToken ct) =>
        await service.DetailAsync(name, ct) ?? throw new Volo.Abp.BusinessException(Errors.IamErrorCodes.Missing);

    [HttpGet("edit/{name}")]
    public async Task<string?> EditAsync(string name, CancellationToken ct) =>
        await service.EditAsync(name, ct) ?? throw new Volo.Abp.BusinessException(Errors.IamErrorCodes.Missing);

    [HttpGet("export")]
    public Task<ProductExport> ExportAsync([FromQuery] string[]? field, bool options, Guid? result, CancellationToken ct) =>
        service.ExportAsync(field, options, result, ct);

    [HttpGet("combined")]
    public Task<ProductPage> CombinedAsync(CancellationToken ct) => service.CombinedAsync(ct);

    [HttpPost]
    public Task CreateAsync([FromBody] ProductInput input, CancellationToken ct) => service.CreateAsync(input, ct);

    [HttpPut("{name}")]
    public Task UpdateAsync(string name, [FromBody] ProductInput input, CancellationToken ct) =>
        service.UpdateAsync(name, input, ct);

    [HttpPost("{name}/transfer")]
    public Task TransferAsync(string name, [FromBody] ProductInput input, CancellationToken ct) =>
        service.TransferAsync(name, input, ct);

    [HttpDelete("{name}")]
    public Task DeleteAsync(string name, CancellationToken ct) => service.DeleteAsync(name, ct);

    [HttpPost("batch/update")]
    public Task<int> BatchUpdateAsync([FromBody] ProductBatchInput input, CancellationToken ct) =>
        service.BatchUpdateAsync(input, ct);

    [HttpPost("batch/delete")]
    public Task<int> BatchDeleteAsync([FromBody] ProductBatchInput input, CancellationToken ct) =>
        service.BatchDeleteAsync(input, ct);

    [HttpGet("contents/by-product/{name}")]
    public Task<ProductFields[]> PartsAsync(string name, CancellationToken ct) => service.PartsAsync(name, ct);

    [HttpGet("parts/{id:int}")]
    public async Task<ProductFields?> PartAsync(int id, CancellationToken ct) =>
        await service.PartAsync(id, ct) ?? throw new Volo.Abp.BusinessException(Errors.IamErrorCodes.Missing);

    [HttpPost("customers")]
    [Volo.Abp.Auditing.DisableAuditing]
    public Task CreateCustomerAsync([FromBody] ProductInput input, CancellationToken ct) =>
        service.CreateCustomerAsync(input, ct);

    [HttpDelete("customers/{id:int}")]
    public Task DeleteCustomerAsync(int id, CancellationToken ct) => service.DeleteCustomerAsync(id, ct);

    [HttpGet("customers/{id:int}")]
    public Task<ProductFields> CustomerAsync(int id, CancellationToken ct) => service.CustomerAsync(id, ct);

    [HttpPost("orders/{number}/{customerId:int}")]
    [Volo.Abp.Auditing.DisableAuditing]
    public Task<ProductFields> OrderAsync(string number, int customerId, [FromBody] ProductFields customer, CancellationToken ct) =>
        service.OrderAsync(number, customerId, customer, ct);
}
