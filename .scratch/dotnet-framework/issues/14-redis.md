Status: ready-for-agent
Blocked by: 03, 04

# 14 Redis 连接与 BFF 接入

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q51、53、61 · [前置 03](03-test-base.md) · [前置 04](04-core.md)

## Nexus.Redis 与 Nexus.Bff

**现有入口**　Nexus.Bff/Authentication/BffAuthentication.cs、TicketCache.cs，GatewayTests。

统一连接生命周期、配置校验、可选健康探测与观测。BFF 注入同一连接，保持票据保护、Key、TTL、索引、租约持有者及旧票据条件写入。

**验收示例**　同一站点并发刷新只让持有者交换令牌。

## 技术约束与不涉及范围

保留原子续期与现有票据读写兼容性。

**不涉及范围**　更改既有 Key、增加通用锁、Redis 故障时回退本地会话。

## 验收条件

- [ ] Integration Test 真实 Redis 覆盖并发刷新、过期、撤销、持有者改变及两站点隔离。
- [ ] Integration Test Redis 不可用仍返回 503，未启用 Redis 的服务可独立启动。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
