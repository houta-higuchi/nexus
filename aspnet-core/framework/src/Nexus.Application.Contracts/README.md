# Nexus.Application.Contracts

纯 .NET 类库，业务契约项目通过 ProjectReference 引用，无 ABP 模块入口、外部配置、EF Core 或 HTTP 依赖。ABP 的分页 DTO 使用 SkipCount、MaxResultCount、TotalCount。需要按页码查询并返回 total/items 时，使用本组件。

## 列表输入

[PageInput](Pagination/PageInput.cs) 默认 Page 为 1、PageSize 为 20，Sorting 为 null。页码从 1 开始，每页 1 至 100 条。页码与页大小的乘积最多为 Int32.MaxValue，先做除法比较，再计算偏移量。以每页 100 条为例，最后允许的页码是 21,474,836。

HTTP 模型或 ABP 使用 Data Annotations 的 IValidatableObject 入口校验。应用层在查询前调用 `input.GetOffset()`，直接调用也会校验。无效时抛出 ValidationException。协议层负责映射到参数错误。分页与排序的校验消息通过 [Nexus.Domain.Shared](../Nexus.Domain.Shared/README.md) 读取嵌入资源，按 CurrentUICulture 选择英文或默认中文。

排序默认关闭。每种查询在具名输入内声明允许的完整排序值，区分大小写。缺省使用 null。以下输入只允许 Name 或 Name desc，其他值和拼接的表达式均拒绝。白名单是受保护的成员，客户端不能提交。

```csharp
using Nexus.Application.Contracts.Pagination;

namespace Example.Products;

public sealed class GetProductListInput : PageInput
{
    public GetProductListInput()
    {
    }

    protected override IReadOnlyList<string> AllowedSortings
    {
        get { return ["Name", "Name desc"]; }
    }
}
```

应用服务先调用 `var offset = input.GetOffset();`，再按过滤条件计数。按白名单将排序值映射到强类型表达式，如 Name desc 使用 `OrderByDescending(p => p.Name).ThenBy(p => p.Id)`，其余按名称升序并用 Id 兜底。执行数据库端分页与投影，异步查询传递 CancellationToken。不要把请求字符串直接传给动态查询。

## 返回结果和旧接口

新列表返回 [PageResultDto&lt;T&gt;](Pagination/PageResultDto.cs)，例如 `new PageResultDto<string>(1, ["Desk"])` 按 Web JSON 选项输出 `{"total":1,"items":["Desk"]}`。Total 为 long，表示过滤后的总数。空页返回空数组并保留总数。

已有模块可复用 `PageInput.IsValidPage(page, pageSize)`，自行补齐缺省值和更严格的业务上限。[IAM 适配](../../../modules/iam/src/Nexus.Iam.Application/Pagination/PageLimits.cs) 保留原接口和 [IAM 的 PageResultDto](../../../modules/iam/src/Nexus.Iam.Application.Contracts/Pagination/PageResultDto.cs)，不将本项目的输入或输出发布到旧 API。

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.Application.Contracts.Tests`，参考[可编译查询示例](../../test/Nexus.Application.Contracts.Tests/Pagination/PageInputTests.cs)。IAM 端按[测试环境](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)准备 Docker，执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter FullyQualifiedName~PaginationTests`。

## 服务契约

业务接口在自身契约层继承 IApplicationService，并选择 [INexusReadOnlyAppService](Services/INexusReadOnlyAppService.cs) 或 [INexusCrudAppService](Services/INexusCrudAppService.cs)。只读接口提供 GetAsync 和 GetListAsync，可写接口另有 CreateAsync、UpdateAsync 和 DeleteAsync。最后一个参数均为可选取消令牌。类型参数使用具名 DTO、主键和 PageInput 派生类，写入时另传创建与更新输入类型。契约本身不加载 ABP 或发布路由，装配和行为见 [Nexus.Application](../Nexus.Application/README.md)。

## 操作权限

将 [OperationPermission](Authorization/OperationPermissionAttribute.cs) 放在应用服务接口方法上。参数为全部必需的权限名，按区分大小写的完整名称匹配。可选 DeniedAction 标明需要独立记录的拒绝事件。

```csharp
[OperationPermission("Directory.Users", "Directory.Roles")]
Task AssignRolesAsync(Guid userId, AssignRolesInput input, CancellationToken ct = default);
```

- 显式控制器调用 `OperationPermissionAttribute.FindForImplementation<IApplicationService>(action)`，通过接口映射找到契约方法。实现方法无法唯一匹配契约时返回 null。
- 应用服务调用 `OperationPermissionAttribute.Find<IUserAppService>(nameof(AssignRolesAsync))`。只查找接口本身声明的唯一同名方法。新增操作应使用独立方法名，避免重载。
- 两个入口都须拒绝缺失、空白或空列表定义。用 `requirement?.IsGranted(effectivePermissions) == true` 校验。有效权限由业务系统根据可信用户、应用准入和授权计算，资源范围另行验证。

特性提供元数据，消费者须显式执行授权。参考 [IAM 契约](../../../modules/iam/src/Nexus.Iam.Application.Contracts/Users/IUserAppService.cs) 和 [IAM 授权](../../../modules/iam/src/Nexus.Iam.Application/Authorization/AdminAccess.cs)。权限名仍由业务模块向权限系统注册。

## 权限清单声明

在同一应用契约上用 [PermissionApi](Authorization/PermissionApiAttribute.cs) 声明独立于路由和方法名的 API 编码、显示名和业务操作。用 [ResourceUse](Authorization/ResourceUseAttribute.cs) 逐项声明资源、操作、用途、可读字段和参与行级范围的功能。示例见[隔离商品接口](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/GoodsController.cs)。同一操作要求的所有功能仍由 OperationPermission 指定。纯准入门槛不加入用途贡献功能。模块宿主负责提供功能名称并[发现清单](../Nexus.HttpApi/README.md#权限清单发现)。

## 业务选项

[IPermissionOptionProvider](Authorization/IPermissionOptionProvider.cs) 供业务模块实现受限搜索、可委派引用复核和执行时有效性检查。宿主按应用、模块、资源、字段、提供者编码匹配已注册实现。组织数组为空表示没有可委派组织，null 表示没有附加的组织委派限制。业务提供者仍需核验租户、主体和本模块的管理边界。参见[接入规则](../../../../docs/iam/authorization/data-permission.md#业务选项与项目成员)。

## 记录权限解释

[IExplanationResource](Authorization/IExplanationResource.cs) 仅供宿主登记受信适配器。GetVisibility 指向管理员实际读取该资源的契约，GetOperations 限定可解释的契约。ResolveAsync 在租户内按记录标识读取[最小行属性](Authorization/ExplanationRow.cs)。不得从外部输入绑定方法、条件或成员资格，不存在时返回 null。参见[有效权限解释](../../../../docs/iam/authorization/effective-permissions.md)。
