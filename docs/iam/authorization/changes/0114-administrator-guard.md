# 0114 永久平台管理员保护

## 变更背景

[工单 14](../../../../.scratch/iam-authorization/issues/14-administrator-guard.md)落实已批准的 P3 T08 和 T21。用户停用、删除及移除角色已有事务保护，但替代成员未检查是否有登录密码。初始化采用全部权限清单，后续增加定义可能扩大授权。

## 变更内容与范围

复用系统管理员角色、直接全局永久成员与 PostgreSQL 事务锁，排除无法登录的替代者。明确初始化授权边界，防止删除已交接的初始账号后重跑种子重新创建管理员，验证合法交接、跨实例并发、核心权限保护、新业务应用隔离及离线恢复。同步当前文档。

## 不涉及范围

不变更组织、岗位、临时授权、分级委派、数据执行器和前端，不删除存量显式授权，不操作真实业务库和账号。

## 影响分析

限 IAM 的管理员资格检查及 DbMigrator 初始化，无新依赖、迁移或 API。测试沿用[已确认的测试入口](../../../../.scratch/iam-authorization/spec.md#testing-decisions)。通过隔离 IAM HTTP 宿主验证并发、拒绝后的状态和重新登录，网关场景验证实际应用准入，离线恢复通过既有命令回归。

## 最终实施结果

在 `3f86915` 基线上验证通过。解决方案构建 0 警告、0 错误。IAM 集成与装配 15/15，独立架构检查 158/158，IAM 领域 13/13、应用 20/20、EF Core 5/5，均无跳过。只运行受影响的后端专项。无前端变更。岗位、限定组织和临时来源由后续工单接入并复验。

同步集成分支 `209a7ff` 后，解决方案再次构建 0 警告、0 错误。商品清单发布后角色授权不变，双实例撤销、交接后重复初始化、Desk 网关与模块装配复验共 9/9 通过。独立架构检查 158/158 再次通过。未偏离批准范围。

### 测试过程

- `Unavailable_substitute_cannot_replace_the_last_administratorAsync` 首次运行锁定和停用两组通过，无密码组的角色撤销返回 204。补足资格检查后，三组在撤销、停用、删除操作上均返回 409 和 `Nexus.Iam:LastAdministrator`，重新查询确认原管理员仍启用并保留角色。
- `Repeating_bootstrap_preserves_the_administrator_handoverAsync` 首次运行可见新建的 admin 与接任者共两人。以受保护角色识别已初始化的环境后，重跑仅能查到接任者。该用例也验证了接任者可登录，原管理员失去管理资格后用旧令牌访问角色列表返回 403。
- 在工单树临时向内置权限定义加入 `Products.View`。原种子使 `Empty_environment_supports_repeatable_initialization` 的管理员授权断言多出第十项，改用九项明确授权后，同一扩展目录通过。已移除临时定义，保留首期授权的独立断言。
- `Concurrent_membership_removals_leave_an_effective_administrator_and_an_audit_trail` 使用共享同一隔离库的两个 IAM API 实例，撤销分别返回 204、409。留任者经 AuthServer 登录后可读取用户与角色，两个接口均返回 200。成功的成员变更审计只有授予、撤销两条。并发停用与删除、内置角色及权限保护、`recover-admin` 离线恢复用例通过。
- `Platform_administrator_needs_an_explicit_grant_to_enter_deskAsync` 注册 Desk 及其客户端，由真实 WebGateway 发起登录挑战。仅有平台管理资格时 AuthServer 拒绝签发，返回 403。另一人授予独立业务角色后，Desk 网关的 `/bff/user` 仅返回 `Desk.Access`。本期验证应用准入与新增授权隔离，商品行级范围由 P4 验收。

### 验证命令

在 `aspnet-core/` 运行，测试只使用隔离容器。

```sh
unset Audit__RetentionDays
export DOTNET_PROCESSOR_COUNT=2
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore -m:1
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter 'FullyQualifiedName~Architecture|FullyQualifiedName~BootstrapTests|FullyQualifiedName~Unavailable_substitute|FullyQualifiedName~Repeating_bootstrap|FullyQualifiedName~Concurrent_membership_removals|FullyQualifiedName~Maintain_independent_grants|FullyQualifiedName~Concurrent_disable_and_delete|FullyQualifiedName~Admin_must_replace|FullyQualifiedName~Platform_administrator'
dotnet test test/Nexus.Architecture.Tests -m:1 --no-build
dotnet test modules/iam/test/Nexus.Iam.Domain.Tests -m:1 --no-build
dotnet test modules/iam/test/Nexus.Iam.Application.Tests -m:1 --no-build
dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests -m:1 --no-build
# 同步工单 01 后再次构建和执行架构检查，集成测试选取以下场景
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter 'FullyQualifiedName~Architecture|FullyQualifiedName~Publish_product_and_read|FullyQualifiedName~Repeating_bootstrap|FullyQualifiedName~Platform_administrator|FullyQualifiedName~Concurrent_membership_removals'
```

### 与工单 10 的集成复验

合入[组织树及人员任职](0110-organization-tree.md)后，ABP 中已注册十项权限，契约 `IamPermissions.Names` 仍只列出九项。契约已通过 `ApplicationGrants.Features` 收齐全部权限，ABP 统一按契约注册。调用点检查表明，生产代码只有权限定义提供程序读取 `Names`。不改变显式种子授权、组织管理权限、既有角色或数据库。

原契约下的空环境重复初始化测试失败。修复后在 `aspnet-core/` 使用上述环境变量执行 `dotnet build Nexus.slnx --no-restore -m:1`，0 警告、0 错误。独立架构检查 158/158。以下专项 8/8，均无跳过。验证目录十项、初始管理员仅获九项、组织管理需显式授权、交接后重复初始化不恢复原管理员。全量回归由集成分支另行执行。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Empty_environment_supports_repeatable_initialization|FullyQualifiedName~Explicit_grant_allows_creation|FullyQualifiedName~Repeating_bootstrap'
```
