using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Authorization;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.IntegrationTests.Manifests;

internal interface IGoodsAppService : IApplicationService
{
    [OperationPermission("Product.View")]
    [PermissionApi("Product.GetList", "商品列表", "Product.List")]
    [ResourceUse("Product", "Read", "List", new[] { "name" }, "Product.View")]
    Task<string[]> ListAsync();
}

public sealed class GoodsController : ControllerBase, IGoodsAppService
{
    public GoodsController()
    {
    }

    [HttpGet("api/app/product")]
    public Task<string[]> ListAsync() => Task.FromResult(Array.Empty<string>());
}
