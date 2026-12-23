# Nexus.Iam.Application.Contracts

## 远程服务契约

ABP 接口描述中的类型全名按业务划分，例如 `Nexus.Iam.Users.IUserAppService`。用户输入和输出同样使用 `Nexus.Iam.Users`，分页结果使用 `Nexus.Iam.Pagination`。从旧版模块根命名空间升级的 .NET 调用方需更新引用并重新编译。HTTP 路由和 JSON 字段保持兼容。

用户、角色、应用与客户端、在线会话、审计分别由 [IUserAppService](Users/IUserAppService.cs)、[IRoleAppService](Roles/IRoleAppService.cs)、[IRegistrationAppService](Registration/IRegistrationAppService.cs)、[ISessionAppService](Sessions/ISessionAppService.cs)、[IAuditAppService](Auditing/IAuditAppService.cs) 定义。权限定义见 [InitialPermissions](Authorization/InitialPermissions.cs)。

控制器和应用服务实现相同的接口。后续 HttpApi.Client 可直接引用该程序集，将接口绑定到远程服务 Iam。本次仅提供契约与服务端，未生成客户端。

## 按调用方查找 DTO

[用户输入](Users/Inputs/) 包括启停、重置密码和分配角色。用户和会话列表共用 [PageResult](Pagination/PageResult.cs)，分别返回 [UserSummary](Users/Outputs/UserSummary.cs) 和 [DeviceSummary](Sessions/Outputs/DeviceSummary.cs)。客户端创建与密钥轮换使用 [ClientSecretDto](Registration/Outputs/ClientSecretDto.cs)。

[ApplicationInput](Registration/Inputs/ApplicationInput.cs) 和 [ClientInput](Registration/Inputs/ClientInput.cs) 仍同时用于注册写入和查询结果，登录解析也使用 ApplicationInput。

## 仅本地调用的应用契约

[登录](Authentication/ILoginAppService.cs)、[会话生命周期](Sessions/ISessionLifecycleAppService.cs)、[个人资料](Users/IProfileAppService.cs) 和 [安全历史](Auditing/ISecurityHistoryAppService.cs) 同样继承 IApplicationService。它们使用具名 DTO，标注 [RemoteService(false)]，不提供控制器或客户端代理。凭证属性禁用审计。

## 装配和验证

模块入口为 [NexusIamApplicationContractsModule](NexusIamApplicationContractsModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Application.Contracts/Nexus.Iam.Application.Contracts.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~ApplicationContractsTests
```
