# Nexus.Iam.HttpApi

## 管理 HTTP 接口

[控制器](Controllers/) 按 Users、[Organizations](Controllers/Organizations/OrganizationController.cs)、Roles、Registration、Sessions、Manifests 和 Auditing 分组，分别实现并注入对应的[应用服务契约](../Nexus.Iam.Application.Contracts/README.md)。例如 [UserController](Controllers/Users/UserController.cs) 将 `/api/iam/users` 下的请求转交 `IUserAppService`。当前操作直接绑定契约参数与 DTO。

[应用契约](../Nexus.Iam.Application.Contracts/README.md) 标明操作所需的全部权限及可选的拒绝审计动作。[AdminFilter](Filters/AdminFilter.cs) 验证 Bearer 会话，在工作单元内将实际控制器方法交给 [IAdminOperationAccess](../Nexus.Iam.Application.Contracts/Authorization/IAdminOperationAccess.cs) 校验权限，缺少声明时拒绝。ExecuteEndpointAsync 为本次控制器调用和工作单元提交绑定服务快照。网关预判不会建立或传递这份快照。过滤器继续负责 HTTP 错误映射，拒绝事件由 IAM 授权服务独立写入。路由与权限表见 [IAM API 宿主](../../../../services/src/Nexus.Iam.HttpApi.Host/README.md)。

会话校验捕获 HTTP、JSON 或超时异常时，仍返回无正文的 503 并保留 `Cache-Control: no-store`。通过 ASP.NET Core 的 `IExceptionHandlerFeature` 交由 [Web 宿主](../../../../framework/src/Nexus.AspNetCore/README.md#关联与日志)记录脱敏故障。调用方取消不生成错误日志。

管理端从 [Domain.Shared](../Nexus.Iam.Domain.Shared/README.md) 注入错误资源。InvalidRequest、Missing 分别保留无正文的 400、404。InvalidUser、InvalidRole、InvalidRegistration 使用 400，角色保护等冲突使用 409，返回 code 和中文 message。

修改控制器后检查 ABP API 描述、原有请求路径和 HTTP 状态码。不要在本层注入应用服务实现类或数据库上下文。

## 权限清单

[ManifestController](Controllers/Manifests/ManifestController.cs) 在 `/authorization/v1/` 下提供限定发布身份的 PUT 协议。管理端目录与历史 GET、预检 POST 和覆盖 PUT 使用 AdminFilter 校验用户会话，见[清单注册说明](../../../../../docs/iam/authorization/registration.md)。

## 管理路由与预判

[独立协议入口](Controllers/Authorization/GatewayDecisionEndpoints.cs)对 IAM 用户模式分别校验网关凭据和[受限只读服务执行器](../../../../../docs/iam/authorization/integration.md#iam-用户服务决策)。目录按已声明的实际管理端点生成。预判及业务请求分别调用 [AdminSession](Controllers/Authorization/AdminSession.cs) 验证用户凭据，共用管理操作授权服务。凭据配置与协议范围见[管理入口接入](../../../../../docs/iam/authorization/api-permission.md#iam-管理入口接入)。

## 装配和验证

模块入口为 [NexusIamHttpApiModule](NexusIamHttpApiModule.cs)。项目作为类库加载，通过 [Nexus.HttpApi](../../../../framework/src/Nexus.HttpApi/README.md) 的 AddNexusControllers 注册当前程序集。IAM 不启用约定式发布。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.HttpApi/Nexus.Iam.HttpApi.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~ArchitectureTests
```

[ExplanationController](Controllers/Explanations/ExplanationController.cs) 使用 AdminFilter 校验用户会话和管理权限。协议与浏览器入口共用[有效权限解释](../../../../../docs/iam/authorization/effective-permissions.md)逻辑。

[角色与共享策略模拟](../../../../../docs/iam/authorization/effective-permissions.md#保存前模拟角色和共享策略)复用解释资格。公开协议和管理端均可模拟，按基线提交仅在管理端开放。请求不生成目标主体凭据。
