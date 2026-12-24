# Nexus.AspNetCore.Tests

在 aspnet-core 执行 `dotnet test framework/test/Nexus.AspNetCore.Tests -m:1`。使用 [NexusAspNetCoreTestsModule](NexusAspNetCoreTestsModule.cs) 启动普通宿主，通过 TestServer 请求健康端点、开发环境文档与测试路由。无需外部数据库。测试通过 [TestEnvironment](../Nexus.Integration.TestBase/README.md) 管理宿主生命周期。

## HTTP 指标与采样

在 `aspnet-core/` 执行 `dotnet test framework/test/Nexus.AspNetCore.Tests -m:1 --filter FullyQualifiedName~HttpMetricsTests`。复用 [HttpMetricsTests](Hosting/HttpMetricsTests.cs) 的双副本负载，向两个相同服务名的 TestServer 发起请求。仅替换宿主的 TimeProvider，在路由执行时推进时钟，两个副本分别返回 980 次 200 和 20 次 503。每轮使用新实例，导出周期内不累加多次快照，关闭宿主后取每个实例的最后一份累计值。采样比例依次为 1 和 0。真实 OTLP 出口和[指标口径](../../src/Nexus.AspNetCore/README.md#http-性能指标)按同一组边界验收。

[平台侧统计样例](../../../observability/http_metrics.py)使用按服务和操作筛选后的数据。业务入口在汇总前排除 `http.route IN ('static', 'probe')`，保持站点和下游服务分组。也可给每条 `Replica` 传入 `route`，调用 `summarize(replicas, business_only=True)` 在适配层过滤。每实例先对每条时间序列取同一窗口内的增量，再合并需要的响应类别。若读取 OTLP，`bucket_counts` 是各独立桶的计数，还需从小到大累加到每个有限上界。若平台已提供按 `le` 累计的桶，则直接使用。
在 `aspnet-core/observability/` 下执行 `python3 -m unittest test_http_metrics`。窗口起止为秒，超过有限上界的分位数返回 `None`。

```python
from http_metrics import BOUNDS, Replica, summarize

fast = Replica((0, 60), "s", {b: 980 if b >= .02 else 0 for b in BOUNDS}, 980, 19.6, 0)
slow = Replica((0, 60), "s", {b: 20 if b >= .8 else 0 for b in BOUNDS}, 20, 16, 20)
assert summarize([fast, slow])["p99"] == .75
```
