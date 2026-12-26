# Nexus.Iam.Application

## 应用服务

[UserAppService](Users/UserAppService.cs) 等实现 [Application.Contracts](../Nexus.Iam.Application.Contracts/README.md) 接口。远程调用经控制器进入同一个服务，进程内调用也通过接口解析。业务用例通过 [领域层](../Nexus.Iam.Domain/README.md) 的仓储接口、Identity 管理器与 OpenIddict 管理器访问数据。

认证中心通过 [ILoginAppService](../Nexus.Iam.Application.Contracts/Authentication/ILoginAppService.cs) 调用 [LoginAppService](Authentication/LoginAppService.cs)。应用服务调用领域层的 LoginManager 验证凭证，记录审计，仅在成功时通过 SessionManager 创建会话。服务只返回标识、结果与必要的挑战信息。AuthServer 负责 OIDC、Cookie 和防伪校验，并在完成事务后签入。

## 授权与用例复用

[AdminAccess](Authorization/AdminAccess.cs) 使用契约方法上的权限声明。HTTP 通过控制器接口映射定位声明，应用服务通过 RequireOperationAsync 和 CallerMemberName 定位。委托给本地服务的查询显式传入原契约的方法名。新操作须在契约声明权限，在应用层执行检查，缺失声明一律拒绝。

HTTP 入口独立复核后，通过 [AuthorizationExecution](../../../../framework/src/Nexus.Application/Authorization/AuthorizationExecution.cs) 传递当前用户、租户、操作声明、目标及只读权限集。应用层验证快照绑定的实际声明，即使权限名称相同也不能跨方法使用。没有本次快照的应用服务直调会重新鉴权。当前执行通过后发生撤权，仍允许按本次权限完成，领域校验与并发控制照常执行。

授权服务从当前身份取得用户标识。管理操作复核账号和 IAM 的启用状态及全部所需权限，个人操作校验数据归属。认证中心完成会话校验后，使用已验证的用户标识查询应用列表及有效权限。应用访问权和功能权限的过滤由领域层 ApplicationAccess 负责。

| 操作 | 入口与职责 |
| --- | --- |
| 清单发布与查询 | [ManifestAppService](Manifests/ManifestAppService.cs) 通过限定发布凭据核对应用和模块归属。目录、版本历史与预检需要 `IAM.Applications`。覆盖另需 `IAM.Roles`。 |
| 用户管理 | [UserAppService](Users/UserAppService.cs) 检查 `IAM.Users`，分配角色还需 `IAM.Roles`。用户、角色和应用注册共用 [AdministrationResultMapper](Errors/AdministrationResultMapper.cs) 将领域失败结果映射为业务异常。 |
| 组织与人员 | [OrganizationAppService](Organizations/OrganizationAppService.cs) 通过组织仓储修改树及成员，检查操作权限和版本。 |
| 个人资料 | [ProfileAppService](Users/ProfileAppService.cs) 限本人修改资料和密码。 |
| 在线设备 | [SessionAppService](Sessions/SessionAppService.cs) 校验页码后通过接口调用 [SessionLifecycleAppService](Sessions/SessionLifecycleAppService.cs) 的 OnlineAsync。查询全部会话需 `IAM.Sessions`，个人查询只允许本人。 |
| 安全历史 | [AuditAppService](Auditing/AuditAppService.cs) 校验请求 ID 和页码后通过接口调用 [SecurityHistoryAppService](Auditing/SecurityHistoryAppService.cs) 的 ListAsync，需 `IAM.Audit`。RecentAsync 仅向本人返回近期登录摘要。PurgeAsync 按保留期清理，工作单元由宿主管理。 |

登录、个人资料、会话生命周期和安全历史的契约及实现均禁用远程发布。管理端的两项列表查询复用本地服务的授权、查询和结果映射，调用方向单一，沿用调用方的工作单元。

管理列表通过 [PageLimits](Pagination/PageLimits.cs) 复用 [Nexus.Application.Contracts](../../../../framework/src/Nexus.Application.Contracts/README.md) 的页码、页大小和乘积校验。用户每页默认 20、最多 100。角色与权限固定 50。应用和客户端固定 50，且最多 40,000,000 页。会话和审计固定 20。超出范围在应用层抛出 Nexus.Iam:InvalidRequest，管理 API 返回无正文的 400。保留 [IAM 列表返回类型](../Nexus.Iam.Application.Contracts/README.md)，可运行[分页集成测试](../../test/Nexus.Iam.IntegrationTests/Pagination/PaginationTests.cs) 对照 HTTP 与直接调用。

[Nexus.Core 的 BrowserInfo](../../../../framework/src/Nexus.Core/README.md) 从浏览器标识中提取名称。安全历史无法识别时显示“未知”。

## 操作审计与安全事件

普通操作沿用 ABP 审计。用户、角色和应用注册写入成功后，使用 [AdminSecurityLogContext](Auditing/AdminSecurityLogContext.cs) 明确事件和允许记录的字段。授权失败时只有声明了 DeniedAction 的操作记录拒绝事件，检查失败即终止，HTTP 不再转发。

[AdminSecurityLogStore](Auditing/AdminSecurityLogStore.cs) 让管理成功事件通过 Identity 仓储和业务变更一起提交或回滚。拒绝事件沿用 ABP 独立工作单元，调用者回滚仍可追溯。登录、会话等其他事件继续交给原 IdentitySecurityLogStore。安全事件不复制请求正文、凭据或操作参数。

## 应用信息映射

[NexusIamApplicationModule](NexusIamApplicationModule.cs) 加载 [Nexus.Application](../../../../framework/src/Nexus.Application/README.md)，通过 AddMapperlyObjectMapper 按模块启用映射。两种只读输出继承 [ReadOnlyMapper](../../../../framework/src/Nexus.Application/Mappings/ReadOnlyMapper.cs)。使用映射的服务通过构造函数注入 `IObjectMapper<NexusIamApplicationModule>`。应用层直接引用 Riok.Mapperly 以启用源生成器。

- 管理端和门户分别查询应用，复用 [ApplicationSummaryMapper](Applications/Mappings/ApplicationSummaryMapper.cs) 输出应用标识、名称、主页、图标和启用状态。
- 登录解析使用 [LoginApplicationMapper](Authentication/Mappings/LoginApplicationMapper.cs)，省略主页，保留客户端生效后的启用状态。目标不存在时服务返回 null。
- 两个输出 DTO 只支持创建新实例。登录失败与挑战由 [LoginResultMapper](Authentication/Mappings/LoginResultMapper.cs) 显式构造，均不返回用户或会话标识。

## 保留的查询与写入

[RegistrationAppService](Registration/RegistrationAppService.cs) 的业务应用列表继续使用 [EfCoreApplicationRepository](../Nexus.Iam.EntityFrameworkCore/Repositories/Applications/EfCoreApplicationRepository.cs)。BusinessApplication 是按 Code 标识、按五个字段判等的对象，没有 ABP 实体主键。列表每页 50 项、无总数，五列全部用于应用摘要。更新须保留 EF 跟踪的原值及四个并发字段。客户端查询仍通过 OpenIddict 描述符处理回调和启用状态。

用户目录需投影角色集合、锁定状态和扩展属性，角色查询需按授权过滤应用。会话读写涉及在线状态、行锁和条件更新。审计查询按安全事件来源筛选并与批量清理共用范围。这些用例保持专用仓储和已发布的返回类型。普通聚合接入方式见[应用组件示例](../../../../framework/test/Nexus.Application.Tests/README.md)。

## 装配和验证

模块入口为 [NexusIamApplicationModule](NexusIamApplicationModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Application/Nexus.Iam.Application.csproj
dotnet test Nexus.slnx --filter 'FullyQualifiedName~ApplicationContractsTests|FullyQualifiedName~MappingTests'
```
