using Nexus.Application.Contracts.Authorization;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.IntegrationTests.Products;

public interface IProductAppService : IApplicationService
{
    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.List", "商品列表", "IAM.Product.List")]
    [ResourceUse("Product", "Read", "List", new[] { "name", "quantity" }, "Browse")]
    Task<ProductPage> ListAsync(int skip, int take, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Detail", "商品详情", "IAM.Product.Detail")]
    [ResourceUse("Product", "Read", "Detail", new[] { "name" }, "Browse")]
    Task<string?> DetailAsync(string name, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Edit", "编辑前加载", "IAM.Product.Edit")]
    [ResourceUse("Product", "Edit", "Load", new[] { "name" }, "Browse")]
    [ResourceUse("Product", "Read", "Visibility", new string[0], "Browse")]
    Task<string?> EditAsync(string name, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Export", "导出商品", "IAM.Product.Export")]
    [ResourceUse("Product", "Export", "Download", new[] { "name" }, "Browse")]
    Task<string[]> ExportAsync(CancellationToken ct);

    [OperationPermission("Browse", "Inspect", "Gate")]
    [PermissionApi("IAM.Product.Combined", "组合查询", "IAM.Product.Combined")]
    [ResourceUse("Product", "Read", "List", new[] { "name", "quantity" }, "Browse", "Inspect")]
    Task<ProductPage> CombinedAsync(CancellationToken ct);
}
