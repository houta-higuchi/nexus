# Nexus.Iam.EntityFrameworkCore

为 [Domain](../Nexus.Iam.Domain/README.md) 提供 PostgreSQL 仓储、实体映射与迁移。模块入口为 [NexusIamEntityFrameworkCoreModule](NexusIamEntityFrameworkCoreModule.cs)，业务用例由 [Application](../Nexus.Iam.Application/README.md) 编排。

## 从需求定位代码

[IamDbContext](Data/IamDbContext.cs) 保留 DbSet 与模型装配入口。[ConfigureIamModules](Data/IamDbContextModelBuilderExtensions.cs) 先导入 Identity、OpenIddict、权限、设置与审计模型。ABP 基类只为调用时已知的实体注册软删除与租户过滤，因此导入后再调用基类，最后通过 [ApplyNexusConfigurations](../../../../framework/src/Nexus.EntityFrameworkCore/Mapping/NexusModelBuilderExtensions.cs) 发现当前程序集内带 `[NexusConfiguration<IamDbContext>]` 的映射。新增独立配置无需维护清单。[IamDbContextFactory](Data/IamDbContextFactory.cs) 供 EF 工具在设计时创建上下文。

| 业务 | 映射 | 仓储 |
| --- | --- | --- |
| 用户 | [未软删除用户的用户名、邮箱与手机号唯一](Configurations/Users/IdentityUserConfiguration.cs) | [查询用户、串行化登录和管理员变更](Repositories/Users/EfCoreUserDirectoryRepository.cs) |
| 组织与人员 | [单父关系和版本](Configurations/Organizations/OrganizationConfiguration.cs) | [事务内串行校验组织变更](Repositories/Organizations/EfCoreOrganizationRepository.cs) |
| 组织角色 | [永久分配唯一约束和有效区间约束](Configurations/Roles/ScopedRoleAssignmentConfiguration.cs) | [按任职读取及撤销角色](Repositories/Roles/EfCoreScopedRoleRepository.cs) |
| 全局角色 | ABP Identity 默认映射 | [查询与更新角色授权](Repositories/Roles/EfCoreRoleRepository.cs) |
| 业务应用 | [应用代码主键和名称、主页、图标、启用状态并发标记](Configurations/Applications/BusinessApplicationConfiguration.cs) | [读写业务应用](Repositories/Applications/EfCoreApplicationRepository.cs) |
| 权限清单 | [应用目录版本与模块发布版本唯一](Configurations/Manifests/PermissionManifestConfiguration.cs) | [锁定应用、读取与追加清单](Repositories/Manifests/EfCoreManifestRepository.cs) |
| OAuth 客户端 | [ClientId 唯一索引](Configurations/Registration/OpenIddictApplicationConfiguration.cs) | OpenIddict 管理器 |
| 统一会话 | [用户与结束时间联合索引](Configurations/Sessions/UnifiedSessionConfiguration.cs) | [加锁读取、批量结束会话](Repositories/Sessions/EfCoreSessionRepository.cs) |
| 安全日志 | ABP Identity 默认映射 | [查询和清理审计记录](Repositories/Auditing/EfCoreSecurityLogRepository.cs) |

[AddNexusDbContext](../../../../framework/src/Nexus.EntityFrameworkCore/README.md) 注册 IamDbContext。BusinessApplication 和 UnifiedSession 沿用原有 POCO，各 `EfCore…Repository` 通过 `ITransientDependency` 按 ABP 约定注册为领域接口。自然键、相等性、跟踪更新与行锁仍由专用实现维护。

直接通过 IamDbContext 联查用户、角色、角色成员、权限授予和安全日志，默认遵守实体的软删除与租户过滤。IdentityDbContext 仍由 ABP Identity 模块管理。两者都只允许已授权操作在受限作用域内切换过滤器，详见[真实数据库测试](../../test/Nexus.Iam.IntegrationTests/Bootstrap/DatabaseConstraintTests.cs)。

[PostgreSQL 模块](../../../../framework/src/Nexus.EntityFrameworkCore.PostgreSql/README.md) 为 IAM 提供运行时配置和离线工厂设置。两者使用相同的 PostgreSQL 提供程序和 SplitQuery 设置。Identity、OpenIddict、PermissionManagement 已由各自 ABP 模块注册，通过 `ConfigureNexusDbContext` 接入同一提供程序。两个保存拦截器限定到这四个上下文。

- [SecurityLogInterceptor](Interceptors/SecurityLogInterceptor.cs) 为新建的 Nexus 和 Nexus.DbMigrator 安全日志补齐缺失的时间和关联标识，时间来自注入的 `TimeProvider`，按 UTC 写入，按允许列表过滤额外字段。
- [UniqueConstraintInterceptor](Interceptors/UniqueConstraintInterceptor.cs) 使用 [PostgreSQL 分类](../../../../framework/src/Nexus.EntityFrameworkCore.PostgreSql/Diagnostics/PostgreSqlErrors.cs)，只将异步保存时的唯一约束冲突转换成 `Nexus.Iam:DuplicateRecord`，保留原始更新异常及驱动异常。其余异常交给 EF 和 ABP 处理。乐观并发异常在管理 API 返回 409 及 `Nexus.Iam:ConcurrencyConflict`，在个人资料返回 412。

## 授权缓存

[角色仓储](Repositories/Roles/EfCoreRoleRepository.cs)通过[授权缓存](Repositories/Roles/AuthorizationCache.cs)校验当前主体、应用和全部直接角色的授权版本。配置与故障行为见[版本与缓存](../../../../../docs/iam/authorization/policy-engine.md#p1-应用与角色授权)。未配置独立授权 Redis 时沿用数据库查询。未启用应用和非活跃用户没有有效许可。

## 数据变更

`IamDbContext` 位于 `Nexus.Iam.EntityFrameworkCore`，迁移与快照位于其子命名空间 `Migrations`。历史快照中的 `Nexus.Iam.BusinessApplication`、`Nexus.Iam.UnifiedSession` 对应当前的 `Nexus.Iam.Applications.BusinessApplication`、`Nexus.Iam.Sessions.UnifiedSession`。保持既有表映射，使用 `PersistenceTests` 验证没有待迁移的模型差异。

宿主提供 `ConnectionStrings__Default`。模型变更时先检查 [Migrations](Migrations/) 及快照。安装匹配项目 EF Core 版本的 dotnet-ef 后，可在 `aspnet-core/` 下列出迁移，无需连接业务数据库。

```sh
dotnet ef migrations list --no-connect --context IamDbContext --project modules/iam/src/Nexus.Iam.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator
```

使用 `--no-connect` 时只列出项目中的迁移，无法判断目标库已应用哪些迁移。

[PermissionManifests](Migrations/20261225045032_PermissionManifests.cs) 新增目录表，依赖现有 Applications 应用代码，回滚将删除已发布的目录。回滚前停止发布并备份目录。完整清单使用 jsonb 存储，应用行锁在同一事务中串行化发布。

[ScopedRoles](Migrations/20261225054214_ScopedRoles.cs) 增加组织分配表，复用 [AuthorizationFreshness](Migrations/20261225053041_AuthorizationFreshness.cs) 的函数。分配和撤销与目标用户版本及待发布事件在同一事务提交。主组织调整不会改变授权组织，离任自动撤销绑定来源。全局分配仍然保留。回退前备份新增表，回退迁移会删除组织分配与撤销历史。

[ManifestOverrides](Migrations/20261225063002_ManifestOverrides.cs) 为原有发布记录设置 Administrative=false，增加可空的覆盖和停用编码。唯一索引只约束发布版本。管理员变更使用相同发布版本并追加新的应用目录快照，沿用目录表的版本变更触发器。升级前停止写入并备份。已有覆盖快照时，旧唯一索引无法容纳重复的发布版本，禁止直接降级或删除管理记录。故障时保持相关入口关闭并优先向前修复，恢复备份前须复核期间的撤权并保留历史。

[FeatureGrants](Migrations/20261225065054_FeatureGrants.cs) 新增按角色和应用隔离的 RoleFeatures 表，单独保存清单功能数组和授权版本。变更在同一事务内更新角色版本及待发布事件。升级不会给既有角色增加权限。回退前备份，降级会删除该表；回退时须继续关闭此前受清单门槛保护的入口。

[PositionTransfer](Migrations/20261225071011_PositionTransfer.cs) 增加组织岗位表及人员任职的岗位 ID 集合。存量成员初始为空集合。岗位角色和启停变更在事务内推进 PositionChanged，人员调整复用 UserAuthorizationChanged。回退前停止维护并导出岗位与人员关联，回退会删除该表和关联列。

[TemporaryGrants](Migrations/20261225071211_TemporaryGrants.cs) 给组织分配增加可空的起止时间。现有记录保持永久，未撤销的永久分配按用户、组织、角色唯一。同一角色的各份临时授权独立生效，查询复用领域时间规则。升级时停止旧版本读取和授权写入，备份后执行迁移，再启用新服务。旧版忽略期限，直接回退会使临时授权永久生效。有任何临时记录时迁移阻止回退。优先向前修复，必要时先在受控窗口导出并移出临时记录，复核有效权限后回退。

检查迁移对既有数据、索引和回滚的影响后，通过 [DbMigrator](../../../../services/src/Nexus.DbMigrator/README.md) 单独部署。跨模块访问使用公开 API，避免直接依赖这里的数据库实体。

## 构建与验证

在 `aspnet-core/` 下执行。数据库相关测试需要 Docker，使用独立测试容器。

```sh
dotnet build modules/iam/src/Nexus.Iam.EntityFrameworkCore/Nexus.Iam.EntityFrameworkCore.csproj
dotnet test Nexus.slnx --filter 'FullyQualifiedName~PersistenceTests|FullyQualifiedName~BootstrapTests|FullyQualifiedName~DatabaseConstraintTests|FullyQualifiedName~UserManagementTests|FullyQualifiedName~RoleTests'
```

更多场景见[集成测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)。

迁移 `20261225073621_RoleDataRanges` 为角色功能增加可空的 `Ranges` JSONB 列。原记录不授予行权限。回退会移除此列，需先备份范围配置。详见[角色范围设置](../../../../../docs/iam/authorization/data-permission.md#角色范围设置)。

## 机器身份

在 `RoleDataRanges` 之后应用 `20261225080419_MachineRoleSubjects`、`20261225080915_MachineIdentities`。前者为角色功能添加可空的 `MachineSubjects`，现有用户角色默认不对机器开放。后者建立 `Machines`、唯一客户端索引、所属应用外键和 `MachineAuthorizationChanged` 触发器，角色 ID 列表按目标与当前有效角色联查。删除角色后旧标识不再贡献许可。迁移不写入客户端密钥。

回退会丢失机器身份及适用主体配置。先停止机器流量与签发，备份 IAM 库并在受控环境移除专用客户端，避免遗留无 Web 回调的客户端被旧版注册页读取。保留历史授权审计，禁止通过恢复旧角色绕过撤权。参见[工单 31 实施记录](../../../../../docs/iam/authorization/changes/0131-machine-identities.md)。

## 共享行策略

[RowPolicies](Migrations/20261225085434_RowPolicies.cs) 以应用与策略名称作为唯一键，保存 JSONB 条件组和并发版本。变更以策略 ID 推进 DataPolicyChanged 版本，沿用同事务待通知机制。现有角色不自动取得任何策略。回退前停止相关入口，备份策略及角色范围，并处理所有 policy: 引用。回退会删除新增表，旧版本不会解释共享策略。

## 管理委派

[AdminDelegations](Migrations/20261225094326_AdminDelegations.cs) 在 RowPolicies 之后增加按管理员标识唯一的委派记录。六组白名单以标识数组保存，起止时间用 UTC，版本防止覆盖并发修改。空表沿用存量管理权限。回退前停用管理入口、备份记录并收回受委派人员原有的管理操作权限，核对后再清理记录。存在记录时迁移拒绝删表，以免移除管理限制。参见[工单 28 实施记录](../../../../../docs/iam/authorization/changes/0128-delegated-admin.md)。

### 强制策略

[MandatoryPolicies 增量迁移](Migrations/20261225095214_MandatoryPolicies.cs)按应用、模块和资源设置唯一索引，版本列防止静默覆盖。策略写入使用现有 DataPolicyChanged 事务通知。回退前备份该表，关闭受影响的资源入口，避免使用缺失强制策略的旧版本放行访问。

### 工厂组织绑定

在 `MandatoryPolicies` 后应用 `20261225174804_MachineFactory`，为 `Machines` 增加可空的 `OrganizationId`、索引及限制删除的组织外键。保留现有服务与外部应用，存量未绑定的工厂网关和独立设备需要以新客户端重新登记。回退前停用这些机器并备份绑定，回退会删除绑定列，旧版本不能校验工厂范围。

[FileQaCalls](Migrations/20261226143637_FileQaCalls.cs) 为[文件问答委派](../../../../../docs/iam/authorization/file-qa-online.md)新增跨副本调用防重表和过期时间索引。回退先停止执行器并保留在途证明的防重数据，降级迁移会删除该表。
