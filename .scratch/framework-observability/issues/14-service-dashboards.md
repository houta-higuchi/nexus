Status: ready-for-agent
Blocked by: 01, 04, 06, 10

# 14 服务性能与运行时仪表盘

## 交付内容

交付总览、服务性能、依赖拓扑、运行时和后台任务五类视图。复用已满足需求的原生视图，为缺失内容提供可导入的版本化定义及使用说明。

[规格](../spec.md)用户故事 1、2、3、4、5、12、13、14、23、24、25、26、38。对应[验收标准](../../../docs/framework/observability/acceptance.md) A05、A09。

## 验收条件

- [x] Integration Test　在隔离实例自动加载视图，按环境、服务、站点、路由和实例回查样本，核对拓扑中的上下游、慢请求及对应时段的调用量和错误率。
- [x] Integration Test　使用不均匀的双副本负载回查样本数、均值和 P50/P90/P95/P99。降低追踪采样后全量指标保持一致，网关与 API 分开，静态资源和探针不混入。
- [x] Integration Test　回查真实任务成功、失败、取消和最近执行时间，并在相同窗口取得 CPU、内存、GC 和线程池数据。

## Comments

### 2026-12-24 · 服务性能与运行时回查

基线 `d64882b`，按[实施记录](../../../docs/framework/observability/changes/0004-implementation.md)交付[五类视图和导入说明](../../../aspnet-core/observability/service-dashboards.md)、[面板查询](../../../aspnet-core/observability/service_dashboards.py)与[回查测试](../../../aspnet-core/observability/test_service_dashboards.py)。仅扩展测试端回环转发，未改业务、采集或部署契约。

- Integration Test　复用 12 的隔离 SigNoz v0.128.0、ClickHouse 25.5.6 和挂载的 Collector v0.144.5。调用 `import_boards` 重复导入并验证定义一致，分段运行 `verify_iam`、`verify_jobs`、`verify_http`，执行回读的 12 张表的查询。未重跑从空栈创建、启动到销毁的单命令流程。
- IAM 样本由 17 同一平台重放，窗口 1798112841360～1798112897915 ms，后缀 `-958ad3475e`。首次用 Trace 字段查入口模板为空，改按 TraceId 和 SpanId 关联请求摘要。按 Testing、网关和实例找到 `GET /api/{**path}` 的 503 样本并打开瀑布图，IAM API 下游错误可见。网关到 IAM API 的代理边为 5 次、20% 技术故障，同窗全量路由指标一致。另查到 IAM API 到认证中心的客户端调用，以及同一网关实例的五项运行时读数。
- 本单运行标识 `be5d14bc16aa421cbf5ab7911ad4e393`。后台任务窗口 1798113060088～1798113100823 ms，独立 Worker 执行 ProbeJob 成功、失败、停机取消各一次，成功耗时 2 秒，最近执行时间为可控时钟的 Unix 秒 946857602，最近追踪为取消。同实例 CPU 比例 0.209、驻留内存 120983552 字节、托管堆 10915568 字节、GC 2 次、线程池 4 线程。
- HTTP 窗口 1798113100823～1798113149328 ms，采样比例 1 和 0 各自重复两副本的 980 次 20 毫秒与 20 次 800 毫秒观测。最慢入口表仅返回采样比例 1 的双副本追踪。两次均为 1000 笔，500 毫秒以内 980 笔，20.616 QPS，错误率 2%，均值 35.6 毫秒，P50/P90/P95/P99 分别为 17.653、23.776、24.541、750 毫秒。IAM 和 File 网关各 4 次，API 15 次，业务分布排除静态文件和探针。核对入口拒绝、取消和限流等结果，并区分出站超时与错误。
- Build Verification 与 Integration Test　.NET SDK 10.0.107，`DOTNET_PROCESSOR_COUNT=1`，`NuGetAudit=false` 跳过外部审计。在 `aspnet-core` 执行 `dotnet test framework/test/Nexus.BackgroundWorkers.Tests -m:1 --filter FullyQualifiedName~Each_run_includes_scope_disposal` 通过 1/1，`dotnet test framework/test/Nexus.AspNetCore.Tests -m:1 --filter FullyQualifiedName~HttpMetricsTests` 通过 3/3。Unit Test　`python3 -m unittest test_http_metrics` 通过 3/3。另通过 Python 语法、相对链接和差异空白检查。
