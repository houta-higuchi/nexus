Status: ready-for-agent
Blocked by: 24

# 27: 强制策略与自定义扩展

**What to build**

专门获准的管理者维护强制访问条件，模块通过受控策略扩展表达特殊规则，即使普通角色拥有全部范围仍受强制边界约束。

阶段 P6 · 规格用户故事 34、44 · 验收 T14、T15、T21

**不涉及范围**　不引入普通角色显式拒绝，不开放动态脚本或任意执行器加载。

## 验收条件

- [x] Unit Test · T14　对全部数据角色施加公司和密级条件后，列表、详情与写入均不能越界。无有效授权分支时强制条件成立也不放行。
- [x] Integration Test · T15　仅专门管理资格可修改强制策略，普通角色管理员无法删除或绕开。变更影响下一次独立决策且可追溯。
- [x] Unit Test · T14　用已登记扩展执行示例规则。未知扩展、缺参数或能力不足均拒绝整个计划，即使其他分支可单独为真。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

[0127 变更与验证记录](../../../docs/iam/authorization/changes/0127-mandatory-policies.md) · 2026-12-25

- T14 [行权限](../../../aspnet-core/framework/test/Nexus.Application.Tests/Authorization/MandatoryRowTests.cs)与继承专项 4/4，领域专项 4/4。全部范围仍受公司与密级限制，未命中授权不能取得数据。读写、明细及原值和拟写值均验证。
- T14 [执行器专项](../../../aspnet-core/modules/iam/test/Nexus.Iam.Application.Tests/Authorization/MandatoryPlanTests.cs) 1/1。登记规则只能收窄授权。未知扩展、缺少参数或未覆盖资源动作时拒绝整份计划。
- T15 [网关联调](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/MandatoryPolicyTests.cs)通过。专门管理员设置及更新后下一请求生效，可追溯操作者和版本。普通角色管理员不能自授或删除专门角色，设置分厂委派后原专门管理员也不能读写全局策略。
- T21 已同步集成 3bedbc6，.NET 受影响工程构建通过，保留 PositionApiTests.cs 第 67 行既存 CS8604。EF 5/5、合并后 IAM 架构 5/5、通用架构 159/159。iam-admin 类型检查、全量测试 46/46、生产构建均通过。一次网关 503 后在相同二进制、超时及断言下重跑通过。
