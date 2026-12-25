Status: ready-for-agent
Blocked by: 11

# 12: 岗位授权与人员调动

**What to build**

组织管理员将角色关联到岗位。人员调动后原任职产生的权限结束，新任职产生的权限生效，其他有效来源保留。

阶段 P3 · 规格用户故事 17、21 · 验收 T07、T08、T21

**不涉及范围**　不回写历史业务数据，不移除与该岗位无关的独立角色。

## 验收条件

- [x] Unit Test · T07　同一角色同时由岗位和直接分配获得时，离任仅终止原岗位来源。调部门后原组织绑定的分配不进入新组织。
- [x] Integration Test · T08　通过岗位和人员页面调动一名兼职员工，下一次查询反映新职责、未结束兼职和全局角色，历史归属与调整记录可追溯。
- [x] Unit Test · T07　停用岗位或移除岗位角色后，所有受影响成员只失去该来源。重复处理同一次变更不产生重复任职。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 依据[0112 岗位授权与人员调动](../../../docs/iam/authorization/changes/0112-position-transfer.md)实施。T07 [岗位测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.Domain.Tests/Organizations/PositionTests.cs)验证多来源、调部门、重复处理、岗位停用和共享角色调整。
- T08 [公开接口测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Organizations/PositionApiTests.cs)验证岗位来源只在任职组织内有效、停用与旧接口离任重入不恢复。[Chrome 双会话测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Organizations/PositionBrowserTests.cs)经 WebGateway 完成岗位维护和兼职员工调动，重新读取新职责、兼职、全局准入和审计。
- 同步 `76f9d01` 后，岗位继承的内置权限与清单功能同一次查询生效或撤销。T21 解决方案构建零警告零错误，IAM 接口、浏览器及装配专项 7/7，架构 158/158，领域、应用及 EF 共 44/44。IAM Admin 38/38，类型检查与构建通过。见[验证记录](../../../docs/iam/authorization/changes/0112-position-transfer.md#验证记录)。
