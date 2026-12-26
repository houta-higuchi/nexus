# Nexus.HttpApi

将显式控制器或主动选择的标准服务接入 ABP MVC。引用本项目并依赖 [NexusHttpApiModule](NexusHttpApiModule.cs)。普通宿主另加载 [NexusAspNetCoreModule](../Nexus.AspNetCore/README.md)，提供认证方案和业务授权。两种入口都在 ConfigureServices 调用[注册扩展](Registration/NexusControllerExtensions.cs)。没有必填配置键，加载模块本身不会开启应用服务扫描。

## 显式控制器

业务 HttpApi 模块引用自己的契约项目。使用 `context.Services.AddNexusControllers<NexusIamHttpApiModule>();` 加入控制器所在程序集。普通控制器实现并注入同一服务接口。特殊路由、绑定、文件、响应头或事务继续使用专用适配器。参见 [IAM 模块](../../../modules/iam/src/Nexus.Iam.HttpApi/NexusIamHttpApiModule.cs)。

## 标准只读与 CRUD

1. 按[应用服务说明](../Nexus.Application/README.md)定义具名接口，同时继承 IApplicationService 和 INexusReadOnlyAppService 或 INexusCrudAppService。业务实现继续检查每个操作的权限和数据范围。HTTP 和直接调用使用同一套业务判断。
2. 在具体实现类上写 `[RemoteService(true)]`。继承的标记无效。本地接口与实现均写 `[RemoteService(false)]`。同一契约不能再注册手写控制器。
3. 宿主引用应用实现并加载其模块。引入命名空间 `Nexus.HttpApi.Registration`，每个应用程序集调用一次 `context.Services.AddNexusCrudControllers<CatalogApplicationModule>();`，类型参数指向该程序集的模块。宿主只需调用普通启动器。

[可编译的测试模块](../../test/Nexus.HttpApi.Tests/NexusHttpApiTestsModule.cs) 使用同一程序集。ABP 生成默认 `/api/app` 路由，只发布标准契约的方法。即使只读实现另有公开删除方法，也不会生成删除端点。使用 `GET /api/abp/api-definition?includeTypes=true` 核对客户端清单。

| 服务 | 路由 | 请求 |
|---|---|---|
| Topic 只读 | GET /api/app/topic，GET /api/app/topic/{id} | 列表用查询参数，如 page=2&pageSize=10。详情从路径取 id |
| Note CRUD | GET /api/app/note，GET /api/app/note/{id} | 同上 |
| Note 写入 | POST /api/app/note，PUT /api/app/note/{id} | JSON 请求体分别使用 CreateNoteInput 的 quantity 与 UpdateNoteInput 的 adjustment |
| Note 删除 | DELETE /api/app/note/{id} | 成功返回空 204 |

## 错误与兼容

成功直接返回 DTO。普通 MVC 异常沿用 ABP 的 error 结构。校验失败 400，缺失资源 404，并发冲突 409，未知异常默认脱敏 500，依赖请求异常和超时 503。与普通宿主共享 [Nexus.HttpClients 故障判断](../Nexus.HttpClients/Requests/DependencyFailure.cs)，识别 HttpClient.Timeout 产生的内层超时，排除请求方取消。模块用 ABP 的 AbpExceptionHttpStatusCodeOptions 指定业务码含义，避免把全部业务错误都当作冲突。配置见[测试模块](../../test/Nexus.HttpApi.Tests/NexusHttpApiTestsModule.cs)。

```csharp
Configure<AbpExceptionHttpStatusCodeOptions>(options =>
    options.Map("Nexus.Catalog:Duplicate", HttpStatusCode.Conflict));
```

[状态码映射](Errors/NexusHttpStatusCodeFinder.cs)将转换为 5xx 的异常留给 [Web 宿主统一记录](../Nexus.AspNetCore/README.md#关联与日志)，避免重复打印 MVC 异常原文。ABP 错误结构、状态与本地化沿用原有规则。

宿主须配置默认认证方案。应用服务拒绝访问时抛出 AbpAuthorizationException，沿用认证方案的 Challenge 和 Forbid。未开始输出且未指定长度的 401、403 补充 ABP 错误体。已有协议优先。IAM 的 AdminFilter 保留裸状态、业务码和管理端 409，个人资料接口保留空 412。OAuth 与下载协议不在此组件内处理。

验证见[独立 HTTP 测试](../../test/Nexus.HttpApi.Tests/README.md)及[架构检查](../../../docs/testing.md)。

## 权限清单发现

在宿主完成路由注册后调用 [PermissionManifest.Discover](Authorization/PermissionManifest.cs)。典型输入是模块路径前缀、模块版本、基线、功能编码到名称的字典、模块内所有实体及其已映射属性。宿主可从 EF Core 模型生成最后一项，HTTP 项目无需依赖 EF。

```csharp
var mappings = db.Model.GetEntityTypes().Select(e =>
    (e.ClrType, e.GetProperties().Select(p => p.Name)));
var manifest = PermissionManifest.Discover(app, "/api/app", "1.0.0", "0",
    new Dictionary<string, string> { ["Product.View"] = "查看商品" }, mappings);
```

使用模块独占的路径段和完整模块模型。只传已标注的端点或实体会漏掉未登记项。显式控制器使用应用契约的方法声明，Minimal API 使用实际端点元数据。示例见[商品契约](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/GoodsController.cs)和[模型映射检查](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/MetadataDiscoveryTests.cs)。继承资源须按[逻辑资源声明](../Nexus.Domain.Shared/README.md#逻辑资源声明)指定关联键。发现时检查两侧属性都已映射且类型匹配，清单仅传递逻辑父资源编码。发现只生成声明，不启用访问权限。发布及身份限制见[注册说明](../../../../docs/iam/authorization/registration.md)。
