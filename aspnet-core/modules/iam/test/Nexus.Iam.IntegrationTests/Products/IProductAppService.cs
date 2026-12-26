using Nexus.Application.Contracts.Authorization;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.IntegrationTests.Products;

public interface IProductAppService : IApplicationService
{
    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Retrieve", "检索商品说明", "IAM.Product.Retrieve")]
    [ResourceUse("Product", "Read", "Retrieval", new[] { "name", "costAmount" }, "Browse")]
    Task<ProductFields> RetrieveAsync(string[]? ids, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Cards", "商品字段列表", "IAM.Product.Cards")]
    [ResourceUse("Product", "Read", "List", new[] { "name", "costAmount", "customerPhone" }, "Browse",
        FilterFields = new[] { "costAmount" }, SortFields = new[] { "costAmount" },
        AggregateFields = new[] { "costAmount" },
        PreviewOperations = new[] { "IAM.Product.Card", "IAM.Product.Edit" })]
    Task<ProductCardPage> CardsAsync(int skip, int take, decimal? minCost, string? sort,
        string? aggregate, string? group, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Card", "商品字段详情", "IAM.Product.Card")]
    [ResourceUse("Product", "Read", "Detail", new[] { "name", "costAmount", "customerPhone" }, "Browse")]
    Task<ProductCard?> CardAsync(string name, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.List", "商品列表", "IAM.Product.List")]
    [ResourceUse("Product", "Read", "List", new[] { "name", "quantity" }, "Browse")]
    Task<ProductPage> ListAsync(int skip, int take, string? term, string[]? command, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Detail", "商品详情", "IAM.Product.Detail")]
    [ResourceUse("Product", "Read", "Detail", new[] { "name" }, "Browse")]
    Task<string?> DetailAsync(string name, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Edit", "编辑前加载", "IAM.Product.Edit")]
    [ResourceUse("Product", "Edit", "Load", new[] { "name" }, "Browse")]
    [ResourceUse("Product", "Read", "Visibility", new string[0], "Browse")]
    Task<string?> EditAsync(string name, CancellationToken ct);

    [OperationPermission("Export")]
    [PermissionApi("IAM.Product.Export", "导出商品", "IAM.Product.Export")]
    [ResourceUse("Product", "Export", "Download", new[] { "name", "costAmount", "customerPhone" }, "Export",
        ExportFields = new[] { "name", "costAmount", "customerPhone" })]
    Task<ProductExport> ExportAsync(string[]? field, bool options, Guid? result, CancellationToken ct);

    [OperationPermission("Browse", "Inspect", "Gate")]
    [PermissionApi("IAM.Product.Combined", "组合查询", "IAM.Product.Combined")]
    [ResourceUse("Product", "Read", "List", new[] { "name", "quantity" }, "Browse", "Inspect")]
    Task<ProductPage> CombinedAsync(CancellationToken ct);

    [OperationPermission("Create")]
    [PermissionApi("IAM.Product.Create", "新增商品", "IAM.Product.Create")]
    [ResourceUse("Product", "Create", "Target", new string[0], "Create", WriteFields = new[] { "name", "quantity" })]
    Task CreateAsync(ProductInput input, CancellationToken ct);

    [OperationPermission("Update")]
    [PermissionApi("IAM.Product.Update", "修改商品", "IAM.Product.Update")]
    [ResourceUse("Product", "Edit", "Save", new string[0], "Update", WriteFields = new[] { "quantity" })]
    [ResourceUse("Product", "Read", "Visibility", new string[0], "Update")]
    Task UpdateAsync(string name, ProductInput input, CancellationToken ct);

    [OperationPermission("Transfer")]
    [PermissionApi("IAM.Product.Transfer", "转移商品", "IAM.Product.Transfer")]
    [ResourceUse("Product", "Transfer", "Source", new string[0], "Transfer")]
    [ResourceUse("Product", "Transfer", "Target", new string[0], "Transfer", WriteFields = new[] { "organizationId" })]
    [ResourceUse("Product", "Read", "Visibility", new string[0], "Transfer")]
    Task TransferAsync(string name, ProductInput input, CancellationToken ct);

    [OperationPermission("Delete")]
    [PermissionApi("IAM.Product.Delete", "删除商品", "IAM.Product.Delete")]
    [ResourceUse("Product", "Delete", "Original", new string[0], "Delete")]
    [ResourceUse("Product", "Read", "Visibility", new string[0], "Delete")]
    Task DeleteAsync(string name, CancellationToken ct);

    [OperationPermission("Update")]
    [PermissionApi("IAM.Product.BatchUpdate", "批量修改商品", "IAM.Product.BatchUpdate")]
    [ResourceUse("Product", "Edit", "Save", new[] { "quantity" }, "Update", WriteFields = new[] { "quantity" })]
    [ResourceUse("Product", "Read", "Visibility", new string[0], "Update")]
    Task<int> BatchUpdateAsync(ProductBatchInput input, CancellationToken ct);

    [OperationPermission("Delete")]
    [PermissionApi("IAM.Product.BatchDelete", "批量删除商品", "IAM.Product.BatchDelete")]
    [ResourceUse("Product", "Delete", "Original", new[] { "quantity" }, "Delete")]
    [ResourceUse("Product", "Read", "Visibility", new string[0], "Delete")]
    Task<int> BatchDeleteAsync(ProductBatchInput input, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Parts", "商品关联明细", "IAM.Product.Parts")]
    [ResourceUse("Product", "Read", "Contents", new string[0], "Browse")]
    [ResourceUse("ProductPart", "Read", "Contents", new[] { "label" }, "Browse")]
    Task<ProductFields[]> PartsAsync(string name, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Part", "商品明细直查", "IAM.Product.Part")]
    [ResourceUse("Product", "Read", "Contents", new string[0], "Browse")]
    [ResourceUse("ProductPart", "Read", "Contents", new[] { "label" }, "Browse")]
    Task<ProductFields?> PartAsync(int id, CancellationToken ct);

    [OperationPermission("Create")]
    [PermissionApi("IAM.Product.CustomerCreate", "新增下单客户", "IAM.Product.CustomerCreate")]
    [ResourceUse("OrderingCustomer", "Create", "Target", new string[0], "Create", WriteFields = new[] { "code", "name" })]
    Task CreateCustomerAsync(ProductInput input, CancellationToken ct);

    [OperationPermission("Delete")]
    [PermissionApi("IAM.Product.CustomerDelete", "删除下单客户", "IAM.Product.CustomerDelete")]
    [ResourceUse("OrderingCustomer", "Delete", "Original", new string[0], "Delete")]
    Task DeleteCustomerAsync(int id, CancellationToken ct);

    [OperationPermission("Browse")]
    [PermissionApi("IAM.Product.Customer", "下单客户详情", "IAM.Product.Customer")]
    [ResourceUse("OrderingCustomer", "Read", "Detail", new[] { "name", "address" }, "Browse")]
    Task<ProductFields> CustomerAsync(int id, CancellationToken ct);

    [OperationPermission("Create")]
    [PermissionApi("IAM.Product.Order", "创建商品订单", "IAM.Product.Order")]
    [ResourceUse("ProductOrder", "Create", "Target", new string[0], "Create", WriteFields = new[] { "number", "customerId" })]
    [ResourceUse("OrderingCustomer", "Read", "Summary", new[] { "name" }, "Create")]
    Task<ProductFields> OrderAsync(string number, int customerId, ProductFields customer, CancellationToken ct);
}
