Status: ready-for-agent
Blocked by: 03, 11

# 13: 临时角色授权

**What to build**

管理员给临时代理设置授权组织、起止时间和原因，并能提前撤销。生效与失效不依赖定时清理。

阶段 P3 · 规格用户故事 22、23 · 验收 T03、T07、T08、T21

**不涉及范围**　不提供直接向用户授予功能的操作，不引入审批流程。

## 验收条件

- [x] Unit Test · T07　用可控时间覆盖开始前、开始点、结束前、结束点、永久分配和提前撤销，拒绝非法时间区间。
- [x] Integration Test · T03　两个实例均已预热缓存且没有变更消息时，跨越生效点或失效点后的首次决策仍正确。
- [x] Integration Test · T08　查看分配历史可区分来源、操作者和原因。临时角色失效不撤掉另一份仍在有效期的同名角色。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 依[0113 临时角色授权](../../../docs/iam/authorization/changes/0113-temporary-grants.md)实施。T07 [领域测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.Domain.Tests/Roles/TemporaryRoleTests.cs)覆盖起止点、永久、提前撤销及不可表示或非法区间。
- T03、T08 [双实例接口](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Roles/TemporaryRoleApiTests.cs)在隔离 Redis 命中后验证无变更消息时的首次判定、历史与同名角色独立保留。[真实网关双会话](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Roles/ScopedRoleBrowserTests.cs)验证管理与个人视图，最终专项 2/2。
- T21 受影响工程构建通过，工单 12 的岗位测试有 1 条 CS8604 警告。架构 158/158，IAM 领域、应用、EF 共 46/46，接口契约与组织角色专项 7/7。IAM Admin 测试 40/40，类型检查和构建通过。见[验证记录](../../../docs/iam/authorization/changes/0113-temporary-grants.md#验证记录)。
