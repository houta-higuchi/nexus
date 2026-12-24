# Nexus.Agent.Tests

从 aspnet-core 运行 `dotnet test framework/test/Nexus.Agent.Tests -m:1`。单元测试通过 ActivityListener 和 MeterListener 观察[模拟执行](../Nexus.Agent.TestBase/README.md)，两个工具互相等待，串行执行会超时。集成测试通过本地 OTLP 接收器检查三类信号。均无需模型账号。

## SigNoz 验收

参照[平台准备说明](../../../observability/README.md)预加载镜像与归档，执行以下命令。自动发布一次，启动一次性工作区，为合成模型登记和回读测试价格，使用独立服务名分别重放一次全采样与零采样请求，并通过 SigNoz v5 回查独立计数器、直方图、日志和追踪。两次进程均在退出时刷新全部信号。平台启动依赖 Docker 资源和迁移耗时。

~~~sh
cd observability
python3 -m unittest test_agent
~~~

如同一隔离测试已有工作区，可在该目录调用 `test_agent.AgentPlatform().verify(api, stack.http, dll)`。传入已登录管理员客户端和已发布程序的 DLL 路径。在启用的测试价格不存在时会写入合成模型价格，限测试环境使用。

## 接收端重发与计数

**Collector 写入超时重试可能在存储侧产生重复行。** 本次压力环境的一条追踪在 SigNoz v5 原始查询里有 48 行，按 TraceId 与 SpanId 去重得到 16 个操作。Collector 同一批次有两次 `context deadline exceeded`，平台 SQL 对同一 TraceId 查 `count()` 得到 48，`uniqExact(span_id)` 得到 16。另一轮零采样没有追踪。两轮各一条完成日志。一次全采样进程的指标按指标名、fingerprint 与 unix_milli 分组后，每组有两条相同观测，零采样进程各一条。

复验从 `/api/v5/query_range` 按独立的 service.name 和时间窗获取 TraceId，调用 `/api/v4/traces/{traceId}/waterfall` 读回操作、属性和父子关系。按唯一 Span 计算模型尝试和已知用量，避免重复计费。日志核对条数、TraceId 和 SpanId。查询指标时关注 `.count`、`.sum`、`.bucket`，各桶用 `le` 标记上界。平台 SQL 可在 `signoz_metrics.distributed_samples_v4` 按 metric_name、fingerprint、unix_milli 比较同一时点的行数及最小、最大值，序列标签由 `signoz_metrics.distributed_time_series_v4` 提供。检查冲突后才可合并重复观测。

这里的 max 只适用于单实例、单次执行、无重置的累计指标。生产应先去重并处理重置，再按序列计算同一时间窗的增量并合并同边界的桶计数。直接累计重发样本会放大流量，平均各实例的计数或 P99 也会失真。排查时核对 Collector 超时、重试、存储负载和虚拟盘容量。
