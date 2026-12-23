# 0033 IAM 权限标识和应用准入

## 变更背景

[工单 07](../../../../.scratch/dotnet-structure/issues/07-permissions.md) 基于 `dd271ca`。权限清单原在 Domain.Shared，角色管理依赖名称后缀区分功能与准入。应用服务和控制器重复书写操作权限字符串。

## 变更内容

按[已确认方案](../../../../.scratch/dotnet-structure/spec.md)由 Application.Contracts 发布权限名称及 ABP 定义。共享标识区分固定功能与应用准入，领域继续验证角色授权并按应用过滤有效权限。初始化只消费内置授权。

## 变更范围

IAM 统一登录的权限相关类型、应用服务和 HTTP 授权点、角色仓储、DbMigrator 种子、配套测试和说明。静态检查公开契约和依赖，集成测试通过 ABP 权限定义、隔离数据库种子、服务及 HTTP 边界验证实际授权。

## 不涉及范围

不改变权限字符串、默认授予范围、应用准入语义、协议、前端或数据库结构。不更改其他模块。

## 影响分析

沿用 Domain 和 Contracts 对 Domain.Shared 的现有依赖，Domain 不引用 Contracts。DbMigrator 已加载 Contracts。调整 .NET 权限类型位置时同步调用方，保持已有授权数据可用。

## 最终实施结果

已按计划完成。原 `PermissionNames` 和 `InitialPermissions` 的公开职责由 Contracts 的 [IamPermissions](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Permissions/IamPermissions.cs) 与 [IamPermissionDefinitionProvider](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Permissions/IamPermissionDefinitionProvider.cs) 承担。控制器及应用服务通过具名常量校验操作。Domain.Shared 的 ApplicationGrants 仅共享七个功能标识和准入后缀。角色保存按已登记应用校验其余授权，应用访问权继续按代码生成。

### 验证

- Static Analysis 首次运行 `Contracts_publish_the_builtin_permission_names_and_definition_provider`，在原 Contracts 程序集中找不到 IamPermissions，断言失败。迁移后复测通过。架构检查验证项目引用和 ABP 模块依赖。以 `git show dd271ca:<路径>` 读取基线，展开常量后逐项比对九个权限、42 处 HTTP 特性及应用授权调用、DbMigrator 初始授权范围，均一致。
- Build Verification 在 `aspnet-core/` 执行 `dotnet restore Nexus.slnx` 和 `dotnet build Nexus.slnx --no-restore`，0 警告、0 错误。
- Unit Test 和 Integration Test 专项共 33 项通过，0 失败、0 跳过。隔离 PostgreSQL、Redis 验证重复初始化后 Nexus 权限组与管理员授权均匹配九个内置权限。覆盖 IAM、File、动态登记的 Desk、禁用账号、撤销应用访问权和仅有功能权限的过滤。未选入浏览器用例，全量回归由工单 10 执行。

```sh
export DOTNET_PROCESSOR_COUNT=2
Logging__LogLevel__Default=Warning dotnet test Nexus.slnx --no-build --logger 'console;verbosity=normal' --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~BootstrapTests|FullyQualifiedName~PermissionTests|FullyQualifiedName~RoleTests|FullyQualifiedName~ProtectionTests|FullyQualifiedName~RegistrationTests|FullyQualifiedName~UserManagementTests|FullyQualifiedName~Audit_requires_current_grant|FullyQualifiedName~AdminDevicesTests|FullyQualifiedName~AuthorizationTests' -- xunit.parallelizeTestCollections=false
```
