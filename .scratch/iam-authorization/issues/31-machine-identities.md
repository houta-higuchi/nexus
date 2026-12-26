Status: ready-for-agent
Blocked by: 06

# 31: 机器身份独立调用

**What to build**

IAM 管理员为内部服务和外部应用登记独立机器身份、绑定客户端并分配适用角色。机器通过目标应用认可的凭据调用已授权功能。

阶段 P7 · 规格用户故事 62、64 · 验收 T16、T21

**不涉及范围**　不改变现有浏览器登录流程，不借用个人会话，不直接给角色分配 API。

## 验收条件

- [x] Integration Test · T16　通过评审确认的机器认证流程获取目标凭据，验证允许的同步操作成功。错误受众、停用身份或撤销角色后新的受保护请求失败。
- [x] Integration Test · T16　区分业务应用、OAuth 客户端与服务身份。一个服务可分别访问获准应用，不能复用其他客户端或主体的许可。
- [x] Integration Test · T16　IAM 页面限制角色适用主体，要求用户专属变量的策略不能误配给机器。未声明的机器调用模式拒绝，审计可定位实际服务。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 [0131 实施与验证](../../../docs/iam/authorization/changes/0131-machine-identities.md)沿用 AuthServer，按 [机器接入说明](../../../docs/iam/authorization/machine-identities.md)配置独立客户端和目标受众。
- T16 [机器调用协议、真实网关、目标服务和受限审计](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Machines/MachineIdentityTests.cs)覆盖角色适用种类、用户专属范围、双受众、错客户端、停用和撤权。[身份管理](../../../apps/iam-admin/tests/machines.test.mjs)与[角色配置](../../../apps/iam-admin/tests/role-features.test.mjs)验证操作及保存。仅使用隔离库和本地测试宿主。
- T21 后端构建、通用架构 159/159、IAM 集成专项 18/18、领域 21/21、应用 20/20、EF 5/5 通过。IAM Admin 浏览器 42/42、类型检查、构建通过。历史 PositionApiTests.cs:67 存在 CS8604。
