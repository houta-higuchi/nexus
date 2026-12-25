Status: ready-for-agent
Blocked by: 01

# 05: 网关拦截用户列表

**What to build**

以 IAM 用户列表打通真实 WebGateway 预判、服务独立复核与应用契约检查。管理员可验证无权调用在进入业务服务前被拒。

阶段 P2 · 规格用户故事 11、12、61 · 验收 T04、T05、T21

**不涉及范围**　沿用现有用户管理授权，不要求先拆分全部 IAM 功能码或迁移 File。

## 验收条件

- [x] Integration Test · T04　通过网关请求用户列表，未登录返回 401，缺应用或操作权限返回 403，未登记路径返回 404，三种情况目标请求数均为零。
- [x] Integration Test · T04　有权请求返回实际用户列表。无法确认资格时返回 503，不能将依赖故障当作匿名或无权限。
- [x] Integration Test · T05　直连服务或直接调用应用服务时缺资格均被拒。移除操作声明也无法读取用户，客户端自报身份不改变结果。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 · [0105 变更、部署与复测记录](../../../docs/iam/authorization/changes/0105-gateway-user-list.md)。合入 `f4abbf2` 后在独立 PostgreSQL、Redis 和真实宿主验证。
- T04 · [网关用户列表集成测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GatewayAuthorizationTests.cs)验证无票据 401，缺准入或功能 403，未知路径 404，调用凭据缺失或失效 503，拒绝均未增加业务请求数。合法查询只命中一次并返回 reader。
- T05 · 直连及应用服务独立拒绝无权请求，伪造主体或权限无效，操作不一致及声明缺失均拒绝。调用凭据、主体凭据、协议版本和快照指纹经公开协议验证。
- T21 · 解决方案构建 0 警告、0 错误，通用架构 158/158，IAM Application 20/20，网关及 IAM 装配专项 16/16。未修改前端实现。
