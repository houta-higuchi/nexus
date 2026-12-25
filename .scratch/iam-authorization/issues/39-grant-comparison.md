Status: ready-for-agent
Blocked by: 02, 06

# 39: 存量权限并行比对

**What to build**

迁移负责人对照当前角色成员和应用准入建立基线，按模块并行计算候选策略，将等效、扩大、收紧和缺少上下文的差异分别列出。

阶段 P9 · 规格用户故事 71 · 验收 T20、T21

**不涉及范围**　线上仍由原路径裁决，不切换流量，不把新旧许可合并。

## 验收条件

- [x] Integration Test · T20　回放 IAM 与 File 内置准入、既有功能、跨角色双权限和停用账号组合。对照报告可追到原功能和目标操作。
- [x] Integration Test · T20　模拟新增能力、缺失归属和已撤销授权，分别报告意外放行或未决范围，禁止自动映射为全部数据。
- [x] Integration Test · T20　候选版本计算失败或结果不一致时，原请求的响应与写入次数不变，严格区分已确认的治理收紧和未解释的变化。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- [0139 实施记录](../../../docs/iam/authorization/changes/0139-grant-comparison.md)与[比对说明](../../../docs/iam/authorization/grant-comparison.md)。基线 `3bedbc6`，对照 `5448426` 的 IAM 23 个管理操作、File 工作台和 60 条会话路由。DbMigrator 的 compare-grants 命令只在 Testing 环境输出报告。
- T20 [GrantComparisonTests](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GrantComparisonTests.cs) 四轮专项各 1/1 通过。隔离 PostgreSQL、Redis、真实 IAM 与 File 网关验证跨角色合取、停用账号、撤权、未决范围、版本失效、治理确认和业务写入隔离。比对仅用于迁移核查，不切换或补授。
- T21 与架构检查见[验证结果](../../../docs/iam/authorization/changes/0139-grant-comparison.md#验证结果)。初始回归通用架构 159/159、IAM 专项 10/10。同步 `05b1594` 后重建 IAM 集成工程与依赖通过，既有 CS8604 一处，复测比对与 IAM 架构 9/9 通过。
