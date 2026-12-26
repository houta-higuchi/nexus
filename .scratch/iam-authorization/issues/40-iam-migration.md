Status: ready-for-agent
Blocked by: 21, 29, 39

# 40: IAM 存量授权迁移

**What to build**

迁移负责人分批接管 IAM 用户、角色、应用、客户端、会话和审计操作。用户在页面及直接请求中获得一致的细分资格，保留恢复入口。

阶段 P9 · 规格用户故事 71 · 验收 T20、T21

**不涉及范围**　不切换 File，不提前删除回退所需的相容路径，不把既有平台管理员扩展为全部数据管理员。

## 验收条件

- [x] Integration Test · T20　对比旧操作和细分授权清单，未解释的权限扩大、管理员锁死或无归属范围阻止切换。迁移保持角色和审计来源可追溯。
- [x] Integration Test · T20　切换后验证用户列表与表单、双权限分配、最后管理员保护和离线恢复。新增权限默认未授予，失败不自动走旧路放行。
- [x] Integration Test · T20　演练切换后撤权再回退，撤权仍有效，其他应用结果不变。无法证明相容时关闭受影响的入口。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 · [0140 变更与验证记录](../../../docs/iam/authorization/changes/0140-iam-migration.md)、[IAM 迁移与回退](../../../docs/iam/authorization/iam-migration.md)。仅在 Testing 隔离库演练，无生产操作。
- T20 · [迁移演练](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/IamMigrationTests.cs) 4 项均已通过。覆盖 23 个存量操作的分批接管，拒绝未解释的放行扩大、缺少管理员和未核实归属，检查真实网关、服务直调、会话操作、管理员保护、离线恢复、审计和角色记录。回退后撤权保持，未确认的操作关闭，File 工作台仍可访问。
- T20 · 合入 `b0386be` 后的资料切换、[原有字段保护](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UserFieldTests.cs)、[双权限分配](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FeatureGrantTests.cs)和 IAM 集成架构共 8/8。[会话菜单](../../../apps/iam-admin/tests/migration.test.mjs)、[用户页面](../../../apps/iam-admin/tests/users.test.mjs)与角色配置前端专项 7/7。
- T21 · IAM 集成工程构建成功，保留 PositionApiTests.cs:67 的既有 CS8604。领域与应用单元测试分别 25/25 和 21/21，合并后通用架构 176/176。IAM Admin 类型检查和生产构建通过。
