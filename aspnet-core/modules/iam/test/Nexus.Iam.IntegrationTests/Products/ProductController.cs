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

    [HttpGet]
    public Task<ProductPage> ListAsync(int skip, int take, CancellationToken ct) =>
        service.ListAsync(skip, take, ct);

    [HttpGet("detail/{name}")]
    public async Task<string?> DetailAsync(string name, CancellationToken ct) =>
        await service.DetailAsync(name, ct) ?? throw new Volo.Abp.BusinessException(Errors.IamErrorCodes.Missing);

    [HttpGet("edit/{name}")]
    public async Task<string?> EditAsync(string name, CancellationToken ct) =>
        await service.EditAsync(name, ct) ?? throw new Volo.Abp.BusinessException(Errors.IamErrorCodes.Missing);

    [HttpGet("export")]
    public Task<string[]> ExportAsync(CancellationToken ct) => service.ExportAsync(ct);

    [HttpGet("combined")]
    public Task<ProductPage> CombinedAsync(CancellationToken ct) => service.CombinedAsync(ct);
}
