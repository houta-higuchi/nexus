Status: ready-for-agent
Blocked by: 01, 06, 08, 09, 10, 11

# 16 告警与监测基础设施视图

## 交付内容

值班人员能导入并调整告警模板，通过隔离 Webhook 收到故障和恢复通知。交付监测基础设施视图与排障说明，区分业务告警和遥测中断。

[规格](../spec.md)用户故事 1、3、12、13、32、35、36、38。对应[验收标准](../../../docs/framework/observability/acceptance.md) A09。

## 验收条件

- [x] Integration Test　自动导入并回查规格约定的无数据、技术错误率、普通 API P99、慢查询、Redis 延迟、CPU、任务失败及持续丢弃规则，AI 与长耗时接口不套用普通 API 阈值。
- [x] Integration Test　注入低样本量、短暂尖峰、持续超阈值和恢复场景。隔离 Webhook 核对抑制、首次通知、重复抑制及恢复通知，不连接真实通知对象。
- [x] Integration Test　回查接收时间、队列、失败、丢弃、资源和磁盘指标，区分停止上报与业务低流量。核对三类信号保留期及监测中心不可用时的独立诊断路径。

## Comments

### 2026-12-24 · A09 告警与监测基础设施

基线 `2cd40c1` 包含 `4752a8a`。按[实施记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)交付[规则与视图](../../../aspnet-core/observability/alerts.py)、[排障与调节指南](../../../aspnet-core/observability/alerts.md)、[集成测试](../../../aspnet-core/observability/test_alerts.py)。时间为上海时间。全程仅使用回环 Webhook 和随机标识，未向真实对象发送通知。

- Integration Test　19:55～20:08 复用 12 号隔离项目，SigNoz v0.128.0、ClickHouse 25.5.6、宿主挂载 Collector v0.144.5。核对数据卷创建约一小时后，将实际保留期由指标 30、日志 15、追踪 15 天设为 90、14、7 天并回读。分段调用 `verify`、`verify_templates`、`verify_infra`。受 Docker 虚拟盘余量限制，未从空栈重跑启动和销毁。
- Integration Test　`nexus-alert-da8832e7cbd4`，窗口结束 1798113900 秒。重复导入八条规则并以回读配置查询。普通 API 超 2 秒比例 3%，同组 AI、长耗时、探针、静态路由均未进入该结果。Redis 超 100 毫秒比例 2%，单次慢查询 1 条，进程 CPU 90%，每分钟失败 1 次，取消 3 次未算入，日志每分钟丢弃 2 条。另按 7% 错误率、5 秒上界和每分钟最少 10 次导入，10 个样本中 1 个超界，回查 10%。20:06～20:08 用新服务 `nexus-alert-bd37c918ea7c` 复验。服务无请求但仍发送心跳时不报中断，按实际接收时间停报两分钟后触发，平台延迟评估不会导致读取过期的心跳窗口。此版 POST 即使指定停用仍可能实际运行，已改用恒低于阈值的占位查询，再 PATCH 真实配置并核对停用状态。
- Integration Test　`nexus-check-346152cf6b5e` 每分钟注入 1 次失败、单分钟尖峰、恰好 5% 和持续 6% 四组请求。仅持续超限的 `/bad` 于 19:57:33 收到 firing，持续评估期间无重复，注入恢复负载后 20:04:02 收到 resolved。主机高负载下曾有查询超时，清理本单临时规则后分段复验。
- Integration Test　20:06 发布的 .NET 合成 Agent `nexus-infra-ade210a1d1c6` 三类信号诊断接收时间 1798113975041 毫秒，日志待发 1，追踪和指标待发 0，失败与丢弃均为 0。另注入待发 64、失败 2 批、丢弃 512 条及最后成功时间回查。查到 Collector 队列、导出失败、CPU 累计秒、驻留内存及 ClickHouse 磁盘总量 8386961408 字节、可用 393019392 字节。
- Build Verification、Integration Test　.NET SDK 10.0.107 和 `DOTNET_PROCESSOR_COUNT=1`，还原时关闭外部 NuGet 审计。在 `aspnet-core/` 执行 `dotnet publish framework/test/Nexus.Agent.TestBase -m:1 -c Release` 到独立输出目录，`dotnet test framework/test/Nexus.Observability.Tests -m:1 --filter FullyQualifiedName~ResilienceTests` 通过 4/4，含中心不可用时的独立诊断和恢复。
- Unit Test、Static Analysis　`python3 -m unittest test_http_metrics` 通过 3/3，`python3 -m py_compile alerts.py test_alerts.py`、相对链接、目录及差异空白检查通过。
