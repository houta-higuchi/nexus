Status: ready-for-agent
Blocked by: 01

# 03: 跨实例授权失效

**What to build**

管理员在一个 IAM 实例撤销授权后，另一个实例的下一次独立决策立即反映变化。可从权威状态恢复授权缓存。

阶段 P1 · 规格用户故事 56、61 · 验收 T03、T21

**不涉及范围**　不改变现有会话存储职责，不要求先实现组织、岗位或网关新入口。

## 验收条件

- [x] Integration Test · T03　对已授权主体预热缓存，变更分配、共享角色和应用状态后，另一实例的下次决策拒绝已撤销的许可，其他有效分配继续生效。
- [x] Integration Test · T03　延迟、乱序和重复投递变更通知，或停用消息代理，不产生旧许可。回滚授权变更时不发布生效事件。
- [x] Integration Test · T03　授权缓存中断可回源，权威数据不可验证时返回 503。网关会话 Redis 不可用仍返回 503，不使用本地旧结果。
- [x] Integration Test · T03　同应用不同主体、不同应用同一主体的决策互不串用，变更共享角色无需逐个刷新用户授权。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 · [0103 实施与回退记录](../../../docs/iam/authorization/changes/0103-authorization-freshness.md)。
- T03 · [双实例与本地授权测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Authorization/FreshnessTests.cs)在专用授权 Redis 上观察命中。停用消息代理时，共享角色撤权对两名用户立即生效。保留独立分配的用户仍能访问角色，取消独立分配后立即失去访问。热缓存下权威版本不可用返回 503，停止授权 Redis 后可回源并继续撤权。
- T03 · [变更通知测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Authorization/NotificationTests.cs)使用真实 RabbitMQ 接收 RoleChanged，已刷新数据库但回滚的角色未产生生效通知。EF 双向脚本在隔离 PostgreSQL 16 验证升级、回退及再次升级。
- T03 · [网关站点会话测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/SiteSessionTests.cs)使用原有效 Cookie 在会话 Redis 停机后再请求，返回 503。启用授权 Redis 的本地契约测试验证同一用户不同应用、同一应用不同用户隔离，停用应用后旧授权不再有效。
- T21 · 基于 `e204faf` 构建 0 警告、0 错误。架构检查 158 项、IAM Domain 15 项、Application 20 项、EntityFrameworkCore 5 项、集成专项 14 项均通过，无跳过。未涉及前端。
