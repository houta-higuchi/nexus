Status: ready-for-agent
Blocked by: 06, 07

# 08 按用例整理应用服务与后台执行

按[实施计划](../spec.md)的共同要求执行。区分用户管理与个人操作。检查 SessionAppService、AuditAppService 对本地服务的委托，按复用职责提取查询或保留完整用例调用。整理 AdminAccess 与 AdministrationResult。宿主保留审计清理调度。

## 不涉及范围

强制引入 CQRS、后台任务框架或更改事务和审计策略。

## 验收条件

- [x] Integration Test 验证管理员和用户自身可见范围，覆盖访问他人数据、审计拒绝、登录失败计数、会话失效及清理事务。
- [x] Static Analysis 检查本地服务特性和跨层引用，Build Verification 构建三个宿主。

## Comments

- 已实施并验证，见[变更记录 0034](../../../docs/iam/login/changes/0034-structure-services.md)。个人安全历史复核归属，管理列表继续经接口调用完整授权用例。清理调度归宿主 BackgroundServices，业务保留期和工作单元边界保持原样。
- 解决方案构建 0 警告、0 错误。首次组合运行在第 13 项通过后测试宿主崩溃，单独复测失败或未完成的 5 项均通过。专项共 19 项通过，最终 0 失败、0 跳过，覆盖本地契约、跨层引用、本人和管理可见范围、拒绝审计、失败锁定、强制下线、清理提交与回滚及浏览器个人历史。全量回归由工单 10 执行。
