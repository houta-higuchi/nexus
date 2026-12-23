# Nexus.Iam.Application.Contracts

## 远程服务契约

用户、角色、应用与客户端、在线会话、审计分别由 [IUserAppService](Users/IUserAppService.cs)、[IRoleAppService](Roles/IRoleAppService.cs)、[IRegistrationAppService](Registration/IRegistrationAppService.cs)、[ISessionAppService](Sessions/ISessionAppService.cs)、[IAuditAppService](Auditing/IAuditAppService.cs) 定义。权限定义见 [InitialPermissions](Authorization/InitialPermissions.cs)。

控制器和应用服务实现相同的接口。后续 HttpApi.Client 可直接引用该程序集，将接口绑定到远程服务 Iam。本次仅提供契约与服务端，未生成客户端。

## 仅本地调用的应用契约

[登录](Authentication/ILoginAppService.cs)、[会话生命周期](Sessions/ISessionLifecycleAppService.cs)、[个人资料](Users/IProfileAppService.cs) 和 [安全历史](Auditing/ISecurityHistoryAppService.cs) 同样继承 IApplicationService。它们使用具名 DTO，标注 [RemoteService(false)]，不提供控制器或客户端代理。凭证属性禁用审计。

## 装配和验证

模块入口为 [NexusIamApplicationContractsModule](NexusIamApplicationContractsModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Application.Contracts/Nexus.Iam.Application.Contracts.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~ApplicationContractsTests
```
