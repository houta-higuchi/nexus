Status: ready-for-agent
Blocked by: 08, 09, 12

# 15 数据库、缓存及 AI 仪表盘

## 交付内容

为 PostgreSQL、Redis 和 AI 提供可重复导入或复用的三类视图。使用实际依赖和模拟 Agent 的已知输入验证每个视图展示的值与数据来源。

[规格](../spec.md)用户故事 10、11、38、39、40、41、42、43、44。对应[验收标准](../../../docs/framework/observability/acceptance.md) A04、A09、A10。

## 验收条件

- [ ] Integration Test　回查慢 SQL 模板或安全降级后的操作类别、频率、耗时和故障。Redis 视图区分命令延迟、连接异常和可判定的命中情况。
- [ ] Integration Test　按模型与 Agent 查询循环次数分布、尝试、重试、工具、首 Token 延迟、检索及用量。三轮样本未被四次模型尝试替代，子 Agent 可独立分析。
- [ ] Integration Test　核对聚合用量与追踪估算成本各自的数据来源，缺失值不伪造为零。视图查询及展示不依赖敏感载荷。

## Comments
