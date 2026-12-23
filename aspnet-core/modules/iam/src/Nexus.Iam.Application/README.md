# Nexus.Iam.Application

## 应用服务

[UserAppService](Users/UserAppService.cs) 等实现 [Application.Contracts](../Nexus.Iam.Application.Contracts/README.md) 接口。远程调用经控制器进入同一个服务，进程内调用也通过接口解析。业务用例通过 [领域层](../Nexus.Iam.Domain/README.md) 的仓储接口、Identity 管理器与 OpenIddict 管理器访问数据。

认证中心通过 [ILoginAppService](../Nexus.Iam.Application.Contracts/Authentication/ILoginAppService.cs) 调用 [LoginAppService](Authentication/LoginAppService.cs)。应用服务调用领域层的 LoginManager 验证凭证，记录审计，仅在成功时通过 SessionManager 创建会话。服务只返回标识、结果与必要的挑战信息。AuthServer 负责 OIDC、Cookie 和防伪校验，并在完成事务后签入。

## 授权与用例复用

[AdminAccess](Authorization/AdminAccess.cs) 从当前身份取得用户标识。管理操作复核账号和 IAM 的启用状态及全部所需权限，个人操作校验数据归属。认证中心完成会话校验后，使用已验证的用户标识查询应用列表及有效权限。应用访问权和功能权限的过滤由领域层 ApplicationAccess 负责。

| 操作 | 入口与职责 |
| --- | --- |
| 用户管理 | [UserAppService](Users/UserAppService.cs) 检查 `IAM.Users`，分配角色还需 `IAM.Roles`。用户、角色和应用注册共用 [AdministrationResultMapper](Errors/AdministrationResultMapper.cs) 将领域失败结果映射为业务异常。 |
| 个人资料 | [ProfileAppService](Users/ProfileAppService.cs) 限本人修改资料和密码。 |
| 在线设备 | [SessionAppService](Sessions/SessionAppService.cs) 校验页码后通过接口调用 [SessionLifecycleAppService](Sessions/SessionLifecycleAppService.cs) 的 OnlineAsync。查询全部会话需 `IAM.Sessions`，个人查询只允许本人。 |
| 安全历史 | [AuditAppService](Auditing/AuditAppService.cs) 校验请求 ID 和页码后通过接口调用 [SecurityHistoryAppService](Auditing/SecurityHistoryAppService.cs) 的 ListAsync，需 `IAM.Audit`。RecentAsync 仅向本人返回近期登录摘要。PurgeAsync 按保留期清理，工作单元由宿主管理。 |

登录、个人资料、会话生命周期和安全历史的契约及实现均禁用远程发布。管理端的两项列表查询复用本地服务的授权、查询和结果映射，调用方向单一，沿用调用方的工作单元。

管理列表通过 [PageLimits](Pagination/PageLimits.cs) 复用 [Nexus.Application.Contracts](../../../../framework/src/Nexus.Application.Contracts/README.md) 的页码、页大小和乘积校验。用户每页默认 20、最多 100。角色与权限固定 50。应用和客户端固定 50，且最多 40,000,000 页。会话和审计固定 20。超出范围在应用层抛出 Nexus.Iam:InvalidRequest，管理 API 返回无正文的 400。保留 [IAM 列表返回类型](../Nexus.Iam.Application.Contracts/README.md)，可运行[分页集成测试](../../test/Nexus.Iam.IntegrationTests/Pagination/PaginationTests.cs) 对照 HTTP 与直接调用。

[Nexus.Core 的 BrowserInfo](../../../../framework/src/Nexus.Core/README.md) 从浏览器标识中提取名称。安全历史无法识别时显示“未知”。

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
