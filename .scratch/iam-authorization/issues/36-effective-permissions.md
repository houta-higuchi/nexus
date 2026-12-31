Status: ready-for-agent
Blocked by: 20, 24

# 36: 有效权限解释

**What to build**

有权管理员在 IAM 选择主体、组织、应用、操作与具体记录，查看允许或拒绝的原因，解释一次能查看却不能编辑的结果。

阶段 P8 · 规格用户故事 68 · 验收 T18、T21

**不涉及范围**　不修改实际授权，不假设尚未接入的关系适配器一律允许。

## 验收条件

- [x] Integration Test · T18　同一版本下对比真实调用与解释结果，展示准入、命中功能、角色来源、组织限制和逐行字段可见性，能区分查看与编辑。
- [x] Integration Test · T18　超出管理范围的查询不泄露用户、隐藏记录、路径或敏感条件。业务方无法确认关系时返回无法确定，不得显示允许。
- [x] Integration Test · T18　解释沿用真实策略语义，不产生可执行许可。查询受限的解释记录时也要校验审计访问资格。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-26 · [0136 变更与验证记录](../../../docs/iam/authorization/changes/0136-effective-permissions.md)、[使用与适配范围](../../../docs/iam/authorization/effective-permissions.md)及[商品协议专项](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/PermissionExplanationTests.cs)。T18 核对同一授权版本的查看和编辑、逐行字段、角色来源、组织收窄、委派裁剪、越界隐藏、项目成员变更和无法确认关系。解释不产生许可。接管后撤销审计或角色列表权限，协议和网关都拒绝访问。
- T21 同步 `98c8a12` 后 IAM 集成工程构建通过，保留 PositionApiTests.cs:67 既有 CS8604。隔离库集成及宿主装配 8/8，架构 176/176，领域 4/4，字段 3/3。IAM Admin 类型检查、生产构建、解释页面 2/2、关联策略与角色用例 4/4 均通过。仅运行受影响专项。生产适配限于 IAM 用户资料，商品只在隔离宿主中注册。
