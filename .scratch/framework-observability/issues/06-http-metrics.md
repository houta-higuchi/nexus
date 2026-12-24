Status: ready-for-agent
Blocked by: 02

# 06 HTTP 性能指标与 P99

## 交付内容

按环境、服务和路由模板从独立指标计算请求量、QPS、错误率、平均耗时及 P50/P90/P95/P99。区分入口、下游和服务实例，验证追踪采样不影响全量统计。

[规格](../spec.md)用户故事 1、3、4、14、15、23、24、25、26。对应[验收标准](../../../docs/framework/observability/acceptance.md) A04、A05、A06。

## 验收条件

- [x] Unit Test　以秒为统一单位，合并同一窗口、相同显式桶的两副本观测。980 次 20 毫秒和 20 次 800 毫秒合计 1000 次，500 毫秒以内 980 次，P99 大于 500 毫秒且不超过 1 秒。
- [x] Integration Test　对同一负载降低追踪采样比例，计数增量、直方图和错误率仍与全量输入一致。保持多实例请求量权重。
- [x] Integration Test　验证 5xx 与未处理异常按请求去重，401/403、校验失败、404、限流、正常取消分别统计，依赖失败独立于入口结果。
- [x] Integration Test　验证站点、网关通配路由和后端模板分组。业务分位数排除静态文件和探针，未匹配路由归固定类别，更换用户、租户、请求及会话标识不会增加指标序列。

## Comments

### 2026-12-24 全量 HTTP 指标

基线 `e86ace9`，依据[变更记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)实施。沿用 HTTP 请求上下文、HttpTraceHandler 和原有出口白名单。无新增项目和包引用。指标、标签、窗口与分位数口径见 [HTTP 性能指标](../../../aspnet-core/framework/src/Nexus.AspNetCore/README.md#http-性能指标)。

- Unit Test　在 `aspnet-core/observability/` 执行 `python3 -m unittest test_http_metrics`，3/3 通过。另加入 50 次静态访问与 50 次探针请求，核对业务统计排除两类流量，全站总量仍保留。[平台查询适配样例](../../../aspnet-core/observability/http_metrics.py)按实例接收同一窗口的累计桶增量，拒绝混用毫秒、不同时间窗或不同桶。60 秒窗口中两副本各 980 次 20 毫秒和 20 次 800 毫秒，1000 次中 980 次不超过 500 毫秒，均值 35.6 毫秒，P99 桶内插值 750 毫秒，错误率 2%。
- Integration Test　[双副本真实请求](../../../aspnet-core/framework/test/Nexus.AspNetCore.Tests/Hosting/HttpMetricsTests.cs)首轮复现 OTLP 缺失入口计数器。启用请求结束点计数和显式分桶后两轮均通过。用 TestServer 和 TimeProvider 控制持续时间，追踪从 1 降为 0，接收的服务端 Span 从 1000 降至 0。两个新实例最后一份累计点分别为 980、20，均落入预期单桶，错误率保持 2%。
- Integration Test　首轮发现无模板请求只有两个标签。补充固定分类后，两个特殊 TestServer 分别按 IAM 与 File 网关服务名上报，网关模板、实际静态文件、两次未匹配请求分组正确。普通 API 宿主的 15 次入口请求包括探针和 14 次带参数的模板请求，分别核对 401、403、400/422、404、429、409 和正常取消。返回 503、抛错转 500 和已开始响应后抛错共 3 次技术故障。入口 204 同时保留出站异步 503 与同步超时各 1 次。使用可控传输处理器注入远端结果。更换请求、用户、租户和会话标识后无新增序列，原始 OTLP 无注入的敏感标记。
- 范围说明　此单验证真实应用出口及统计口径。测试网关使用与代理一致的通配路由，未启动实际 YARP、数据库和平台。真实登录链路与面板回查由 13、14 等后续工单负责。出站仅将明确的超时异常归 `timeout`，没有超时证据的取消异常归 `cancelled`。
- Build Verification　.NET SDK 10.0.107，在 `aspnet-core/` 使用 `DOTNET_PROCESSOR_COUNT=1` 和 `-m:1`。执行 `dotnet test framework/test/Nexus.AspNetCore.Tests --no-restore` 构建通过，17/17 通过。执行 `dotnet test framework/test/Nexus.HttpClients.Tests -p:NuGetAudit=false` 构建通过，13/13 通过。两项目还原均禁用外部 NuGet 审计。相对链接和 `git diff --cached --check` 通过。
