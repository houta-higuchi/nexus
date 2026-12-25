# Nexus.Iam.Domain

## 领域规则与仓储接口

[BusinessApplication](Applications/Entities/BusinessApplication.cs) 与 [UnifiedSession](Sessions/Entities/UnifiedSession.cs) 表达应用和统一会话。[AdministratorGuard](Users/DomainServices/AdministratorGuard.cs) 在同一事务中检查最后管理员，[LoginAttempts](Authentication/ValueObjects/LoginAttempts.cs) 和 [PasswordPolicy](Authentication/Policies/PasswordPolicy.cs) 处理账号保护。[应用仓储](Applications/Repositories/IApplicationRepository.cs) 和 [审计仓储](Auditing/Repositories/ISecurityLogRepository.cs) 约束查询和加锁语义，由 [EF 层](../Nexus.Iam.EntityFrameworkCore/README.md) 实现。

业务应用的 Code、Name、Home、Enabled、Icon 共同参与比较。统一会话的 Touch、End 保留旧实例并返回新状态。两者保留专用模型和仓储，避免改变相等性、并发条件或表字段。新聚合可直接采用 [ABP 领域约定](../../../../framework/test/Nexus.Domain.Tests/README.md)。

## 领域规则

[组织树](Organizations/Entities/OrganizationTree.cs) 先沿候选上级逐层检查，成功后再改变父节点。组织类型由管理端指定。任职由 [UserMembership](Organizations/Entities/UserMembership.cs) 按用户整体校验，兼职和主组织一起更新。

[ScopedRoleAssignment](Roles/Entities/ScopedRoleAssignment.cs) 记录每项直接任职授权并保留撤销历史。`EffectiveAt` 以本次判定时间选出未撤销且已生效的分配。临时分配在开始点生效，结束点立即失效。永久分配没有起止时间限制。[RoleScope](Roles/ValueObjects/RoleScope.cs) 对同一功能、资源、操作、用途的各份分配分别计算组织上限与角色范围的交集，再取并集。选择组织只缩小范围。组织授权不加入旧管理入口的全局授权集合。

[LoginManager](Authentication/DomainServices/LoginManager.cs) 使用 LoginAttempts 和 [ApplicationAccess](Authorization/DomainServices/ApplicationAccess.cs) 判定登录资格，执行强制改密和失败锁定。[SessionManager](Sessions/DomainServices/SessionManager.cs) 维护会话创建、过期、活动及撤销规则。[ClientAccessManager](Applications/DomainServices/ClientAccessManager.cs) 校验已登记客户端与应用的关系。

[UserAccountManager](Users/DomainServices/UserAccountManager.cs) 维护用户状态、唯一性和凭证规则。保存资料时，Identity 返回的 ConcurrencyFailure 恢复为 ABP 并发异常，由调用协议决定响应。其他校验失败仍返回无效输入。[RoleManager](Roles/DomainServices/RoleManager.cs) 负责角色授权变更与系统角色保护。[ApplicationManager](Registration/DomainServices/ApplicationManager.cs) 负责业务应用和客户端注册约束。领域服务在调用方的工作单元内执行，返回领域结果。调用者授权、审计写入及 DTO 映射由应用服务负责。

角色可授予[已知功能](../Nexus.Iam.Domain.Shared/Authorization/Constants/ApplicationGrants.cs)和已登记应用的访问权。ApplicationAccess 仅返回当前应用的授权，缺少对应的 `<应用代码>.Access` 时功能权限全部无效。新应用可以单独授予访问权，例如 `Desk.Access`。

[PermissionManifest](Manifests/Entities/PermissionManifest.cs) 表达应用下一个模块版本的完整声明。创建时由 [ManifestPolicy](Manifests/Policies/ManifestPolicy.cs) 校验结构及资源、用途、字段和功能引用。[ManifestUpgrade](Manifests/Policies/ManifestUpgrade.cs) 核对跨模块路由和编码、旧版约束与覆盖。Read() 读取模块声明，Effective() 应用管理员限制。

## 查询和执行结果

[会话仓储](Sessions/Repositories/ISessionRepository.cs) 返回 [在线会话投影](Sessions/ReadModels/OnlineSession.cs)。[会话状态](Sessions/Enums/SessionState.cs) 由会话服务判定。用户和角色的 [查询投影](Users/ReadModels/UserDirectoryEntry.cs) 与 [角色授权](Roles/ReadModels/RoleGrants.cs) 分别放在各自的 ReadModels 目录。执行结果见 [UserChange](Users/Results/UserChange.cs)、[RoleChange](Roles/Results/RoleChange.cs) 和 [SecretRotation](Registration/Results/SecretRotation.cs)。

## 时间与标识

模块默认注册 `TimeProvider.System`，在宿主启动前注册的 `TimeProvider` 单例优先。[TimeProviderClock](Timing/Clocks/TimeProviderClock.cs) 在 UTC 模式下用同一个时钟提供 ABP 的 `IClock.Now`，其他时区换算遵循 ABP。统一会话空闲满 30 分钟或总时长满 8 小时即失效，期限由 [UnifiedSession](Sessions/Entities/UnifiedSession.cs) 维护。

普通用户与角色沿用注入的 `IGuidGenerator`。统一会话标识还用于 OIDC 的 `sid`，单独注入 ABP 的 `SimpleGuidGenerator`，保留随机 UUID。业务应用仍以应用代码为键。

## 装配和验证

模块入口为 [NexusIamDomainModule](NexusIamDomainModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Domain/Nexus.Iam.Domain.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~SessionLifetimeTests
```
