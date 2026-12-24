Status: ready-for-agent
Blocked by: 02

# 08 PostgreSQL 性能监测

## 交付内容

使用隔离 PostgreSQL，开发者可从调用链定位查询耗时、失败和慢查询，按安全的 SQL 模板及查询指纹归类。无法确认模板安全时仅保留最低限度的操作信息。

[规格](../spec.md)用户故事 5、10、26、28。对应[验收标准](../../../docs/framework/observability/acceptance.md) A04、A06。

## 验收条件

- [ ] Integration Test　覆盖实际 EF Core 查询、批量更新和原生 SQL。每次数据库命令只有一份对应操作和计数，避免 EF Core 与 Npgsql 重复采集。
- [ ] Integration Test　注入可控慢查询和失败，能从追踪及独立指标定位操作耗时、结果和错误类别，原事务结果不变。
- [ ] Unit Test　相同安全模板使用不同参数时指纹稳定，含不可可靠脱敏字面量的原生语句降级为逻辑库、操作类别、结果和耗时。
- [ ] Integration Test　导出追踪、日志和指标均不含参数值、原始敏感 SQL、连接串或敏感异常内容，查询指纹不引入无界指标维度。

## Comments
