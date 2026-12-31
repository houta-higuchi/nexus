Status: ready-for-agent
Blocked by: None

# 10: 组织树及人员任职

**What to build**

组织管理员维护多层组织及人员归属，用户可以在不同组织任职并拥有一个有效主组织。

阶段 P3 · 规格用户故事 15、16 · 验收 T07、T08、T21

**不涉及范围**　不增加租户切换，不在本单分配岗位角色。

## 验收条件

- [x] Unit Test · T07　构造集团、公司、工厂和班组并调整父节点，拒绝自指和跨层成环，失败后原树保持不变。
- [x] Unit Test · T07　用户可同时加入两个组织，有有效成员关系时主组织唯一，失效组织不能设为主组织。
- [x] Integration Test · T08　IAM 页面新增、移动、停用组织和变更兼职后重新查询，树与用户任职一致，可追溯变更前后的归属。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 已登记[0110 组织树及人员任职](../../../docs/iam/authorization/changes/0110-organization-tree.md)。T07 先验证缺失的组织树操作，再验证任职与停用。两轮红绿后 `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-restore -m:1` 通过 15/15。
- 2026-12-25 T08 在 `209a7ff` 上通过 Chrome、真实 WebGateway、隔离 PostgreSQL 和 Redis 验证新增、移动、主组织及兼职、兼职解除、停用、刷新和审计。两实例并发反向移动只提交一次。IAM 集成专项 8/8，包含 5 项契约与装配检查和 1 项清单回归。
- T21 解决方案构建 0 警告 0 错误，架构 158/158，IAM 领域、应用、EF 共 40/40。IAM Admin 测试 37/37，类型检查和生产构建通过。详见[验证记录](../../../docs/iam/authorization/changes/0110-organization-tree.md#验证记录)。
