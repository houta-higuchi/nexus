# Nexus.Iam.Application

## 应用服务

[UserAppService](Users/UserAppService.cs) 等实现 [Application.Contracts](../Nexus.Iam.Application.Contracts/README.md) 接口。远程调用经控制器进入同一个服务，进程内调用也通过接口解析。业务用例通过 [领域层](../Nexus.Iam.Domain/README.md) 的仓储接口、Identity 管理器与 OpenIddict 管理器访问数据。

认证中心通过 [ILoginAppService](../Nexus.Iam.Application.Contracts/Authentication/ILoginAppService.cs) 调用 [LoginAppService](Authentication/LoginAppService.cs)。应用服务调用领域层的 LoginManager 验证凭证，记录审计，仅在成功时通过 SessionManager 创建会话。服务只返回标识、结果与必要的挑战信息。AuthServer 负责 OIDC、Cookie 和防伪校验，并在完成事务后签入。

[ProfileAppService](Users/ProfileAppService.cs)、[SessionLifecycleAppService](Sessions/SessionLifecycleAppService.cs) 和 [SecurityHistoryAppService](Auditing/SecurityHistoryAppService.cs) 供可信宿主使用。四个本地契约及实现都显式禁用远程服务。用户、角色和注册管理的写操作由应用层检查操作权限，领域管理器执行规则，应用层依据结果保存审计并映射错误。

[PageLimits](Pagination/PageLimits.cs) 维护列表默认页大小和注册查询页码上限。[BrowserInfo](Authentication/BrowserInfo.cs) 从浏览器标识中提取名称，登录宿主和安全历史服务各自处理未知设备的显示文字。

## 应用信息映射

[NexusIamApplicationModule](NexusIamApplicationModule.cs) 注册 Mapperly，使用映射的服务通过构造函数注入 `IObjectMapper<NexusIamApplicationModule>`。应用层直接引用 Riok.Mapperly 以启用源生成器。

- 管理端和门户分别查询应用，复用 [ApplicationSummaryMapper](Applications/Mappings/ApplicationSummaryMapper.cs) 输出应用标识、名称、主页、图标和启用状态。
- 登录解析使用 [LoginApplicationMapper](Authentication/Mappings/LoginApplicationMapper.cs)，省略主页，保留客户端生效后的启用状态。目标不存在时服务返回 null。
- 两个输出 DTO 只支持创建新实例。登录失败与挑战由 [LoginResultMapper](Authentication/Mappings/LoginResultMapper.cs) 显式构造，均不返回用户或会话标识。

## 装配和验证

模块入口为 [NexusIamApplicationModule](NexusIamApplicationModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Application/Nexus.Iam.Application.csproj
dotnet test Nexus.slnx --filter 'FullyQualifiedName~ApplicationContractsTests|FullyQualifiedName~MappingTests'
```
