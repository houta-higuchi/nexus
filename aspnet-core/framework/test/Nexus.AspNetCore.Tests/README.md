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

## 导出开销与中断恢复

[ExportLoadTests](Hosting/ExportLoadTests.cs) 在普通 Kestrel 宿主上启动合成路由，使用回环 OTLP/HTTP Protobuf 接收端。该用例独占测试进程，防止同时释放的其他宿主影响全进程堆快照。日常回归每轮 100 次请求，检查响应、诊断、恢复数据及堆增长。正式验收在独立机器或空闲时段从 `aspnet-core/` 串行执行，不同时构建其他项目。

```sh
export DOTNET_PROCESSOR_COUNT=2
dotnet build framework/test/Nexus.AspNetCore.Tests -c Release -m:1
for seconds in 1 15; do
  NEXUS_EXPORT_LOAD_SECONDS=$seconds dotnet test framework/test/Nexus.AspNetCore.Tests \
    -c Release --no-build -m:1 --filter FullyQualifiedName~ExportLoadTests \
    --logger 'console;verbosity=detailed'
done
```

分别保留两次退出码与详细输出。1 秒用于较高频上报对照，15 秒是默认指标周期。固定四个并发请求序列，关闭与开启分别预热 200 次。每个序列连续请求 `GET /users/1`，路由真实异步等待 20 毫秒。全采样，每阶段三轮，每轮 600 次。关闭远程导出、正常导出、接收端持续返回 503、恢复依次进行。后面三个阶段共用同一宿主。故障阶段等首个指标失败后计时，恢复后按新响应 ID 回查接收端日志和追踪。正常阶段和恢复后各检查一次累计请求数，分别为 2,000 和 5,600，包含预热与中断期间的请求。

每轮吞吐按总请求数除以实际秒数，P95 取本轮排序后第 570 个延迟。比较关闭与正常开启各自三轮的中位数，吞吐下降超过 5% 或 P95 增幅超过 10% 则失败。每轮计时结束后才强制 GC 并记录进程托管堆。故障期间三次堆快照极差需小于 16 MiB。接收端在同一进程保留成功批次，故障时拒收。队列饱和与超时另由[持续过载测试](../Nexus.Observability.Tests/Export/ResilienceTests.cs)覆盖。

这是固定等待的普通 Web 请求，已移除本地日志输出。结果不代表真实 IAM、数据库、网络、线上并发容量或监测平台存储性能。数据库与登录验收见[完整回归](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。
