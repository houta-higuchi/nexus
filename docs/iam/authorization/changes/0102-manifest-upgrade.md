# 0102 清单升级与冲突保护

## 变更背景

按[实施批准](0002-implementation.md)和[工单 02](../../../../.scratch/iam-authorization/issues/02-manifest-upgrade.md)，首发后需支持管理员比较版本，兼容升级并防止权限自动扩大。

## 变更内容

沿用应用目录事务锁和稳定编码，校验候选路由和权限差异。保留发布与管理员覆盖的历史，拒绝冲突、陈旧或擅自扩大的版本。管理端展示版本差异及覆盖。

## 变更范围

IAM 的清单领域、持久化与增量迁移、应用服务及契约、HTTP 控制器、集成测试、IAM Admin 清单页和现行说明。

## 不涉及范围

不改网关转发、角色授权、业务操作与字段上限，不接管运行时决策，不实现批量管理或完整审批。仅使用隔离测试库。

## 影响分析

沿用 IAM 与 PostgreSQL，管理变更与发布共享应用版本，需升级数据库结构。无跨模块内部依赖。历史和覆盖累积占用存储，读取只加载当前或选定的版本。

## 验证边界

按已批准的[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，T02 通过独立 IAM 发布协议及管理 HTTP 端点检查隔离库跨实例升级、冲突、并发、版本与审计，通过浏览器检查差异页。T01 对候选路由和协议做静态核对，不验证网关匹配。T21 构建、架构检查、受影响测试及前端类型检查。

## 最终实施结果

本工单范围已完成并通过验证。基线 66eeae6，生成迁移前已同步 13d69da。沿用 [PermissionManifest](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Manifests/Entities/PermissionManifest.cs) 和 03 的版本触发器，按应用串行追加快照，保留管理员覆盖和已移除编码。历史和预检接口使用 IAM.Applications，单项覆盖还需 IAM.Roles，发布资格仍独立。参见[操作说明](../registration.md#升级预检与覆盖)。

为完成兼容覆盖验收，增加单项主体收紧及停用、恢复模块默认的管理操作。本工单不开放批量管理。升级采用保守规则，无法证明不扩权的旧 API 关联与用途变更会冲突，新入口可以先登记为停用。页面只比较和预检。部署前须执行 [ManifestOverrides](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225063002_ManifestOverrides.cs)，已有覆盖快照时不能直接降级至旧唯一索引，参见[迁移说明](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md)。

### 验证结果

- T01 Static Analysis 先观察到缺少离线路由检查入口。复用发布时的候选校验，[ManifestRouteTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/ManifestRouteTests.cs) 6 项通过，覆盖方法、路径、固定段、UUID、整数、无约束参数、路径和 JSON 判别。同名同值的判别冲突被拒绝。使用 uv 运行 [check_contract.py](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py) 核对 OpenAPI、注册示例和反例通过。
- T02 Integration Test 在隔离 PostgreSQL 和 IAM 测试宿主上先复现双实例升级均返回 409、写覆盖返回 404。[ManifestTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/ManifestTests.cs) 新增两项专项通过。同一基线只有一个成功，重放历史未回退，移除后仍能查询旧路由。六种冲突预检和发布结果一致，失败后目录未被修改。发布后同编码保留覆盖，角色权限未变。
- T21 Build Verification 从 aspnet-core 串行执行以下检查。设置 DOTNET_PROCESSOR_COUNT=2，清除 Audit__RetentionDays。IAM 集成工程及 DbMigrator 构建通过，0 警告、0 错误。通用架构 158 项，IAM EF Core 5 项，IAM 清单、自动发现和装配 32 项通过，0 跳过。EF 工具 10.0.10 生成迁移时提示运行时为 10.0.11，生成结果已核对模型快照和隔离库迁移。

```sh
dotnet restore Nexus.slnx -m:1
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1
dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter 'FullyQualifiedName~ManifestRouteTests'
dotnet test test/Nexus.Architecture.Tests -m:1 --no-restore
dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests -m:1 --no-restore
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter 'FullyQualifiedName~ManifestTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~MetadataDiscoveryTests'
```

[浏览器测试](../../../../apps/iam-admin/tests/manifests.test.mjs) 先复现页面不存在，再用 Chrome 拦截管理端 HTTP 响应验证路由、覆盖及新增和移除项，预检出现冲突时未调用发布。真实发布与管理 HTTP 持久化由上述 IAM 集成测试覆盖。

在 apps/iam-admin 使用 Node 24.19.0 和 pnpm 10.33.4 离线安装依赖后单独生成 stub。执行 `corepack pnpm typecheck`、`corepack pnpm test` 和 `corepack pnpm build`，类型检查、38 项浏览器测试和生产构建通过。浏览器测试运行用户管理用例时 Vite 输出一次 ResizeObserver 通知，测试未失败。Markdown 相对链接和 git diff 空白检查通过。
