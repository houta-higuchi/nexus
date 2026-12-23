Status: ready-for-agent
Blocked by: 06, 07

# 08 按用例整理应用服务与后台执行

按[实施计划](../spec.md)的共同要求执行。区分用户管理与个人操作。检查 SessionAppService、AuditAppService 对本地服务的委托，按复用职责提取查询或保留完整用例调用。整理 AdminAccess 与 AdministrationResult。宿主保留审计清理调度。

## 不涉及范围

强制引入 CQRS、后台任务框架或更改事务和审计策略。

## 验收条件

- [ ] Integration Test 验证管理员和用户自身可见范围，覆盖访问他人数据、审计拒绝、登录失败计数、会话失效及清理事务。
- [ ] Static Analysis 检查本地服务特性和跨层引用，Build Verification 构建三个宿主。

## Comments
