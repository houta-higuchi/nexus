Status: ready-for-agent
Blocked by: 01, 06, 08, 09, 10, 11

# 16 告警与监测基础设施视图

## 交付内容

值班人员能导入并调整告警模板，通过隔离 Webhook 收到故障和恢复通知。交付监测基础设施视图与排障说明，区分业务告警和遥测中断。

[规格](../spec.md)用户故事 1、3、12、13、32、35、36、38。对应[验收标准](../../../docs/framework/observability/acceptance.md) A09。

## 验收条件

- [ ] Integration Test　自动导入并回查规格约定的无数据、技术错误率、普通 API P99、慢查询、Redis 延迟、CPU、任务失败及持续丢弃规则，AI 与长耗时接口不套用普通 API 阈值。
- [ ] Integration Test　注入低样本量、短暂尖峰、持续超阈值和恢复场景。隔离 Webhook 核对抑制、首次通知、重复抑制及恢复通知，不连接真实通知对象。
- [ ] Integration Test　回查接收时间、队列、失败、丢弃、资源和磁盘指标，区分停止上报与业务低流量。核对三类信号保留期及监测中心不可用时的独立诊断路径。

## Comments
