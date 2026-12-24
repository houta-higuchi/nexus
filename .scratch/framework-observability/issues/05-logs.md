Status: ready-for-agent
Blocked by: 02

# 05 结构化日志与异常关联

## 交付内容

支持人员凭响应关联 ID 定位请求日志，再凭 TraceId 和 SpanId 查找异常及上下文。保留现有本地日志和响应行为，补齐已捕获异常的诊断信息。

[规格](../spec.md)用户故事 6、8、14、16、22、28。对应[验收标准](../../../docs/framework/observability/acceptance.md) A03、A04、A06。

## 验收条件

- [x] Unit Test　验证业务、请求、任务、框架和异常的默认级别与可配置覆盖策略。默认排除普通 SQL 原文和调试日志。
- [x] Integration Test　正常、拒绝和异常路径均能通过响应关联 ID 查到入口日志并关联追踪。远程日志关闭时本地日志仍存在。
- [x] Integration Test　已捕获的 500、503 故障只产生一份对应异常记录，含可用错误码、异常类型和安全堆栈。正常取消不误报，响应体、状态码和缓存语义不变。
- [x] Integration Test　在消息正文、结构化参数、作用域、嵌套异常和请求中注入不同敏感标记，导出内容均不包含标记或原始敏感异常消息。

## Comments

### 2026-12-24 请求日志与故障关联

基线 `6715035`，实施依据[变更记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)。沿用既有本地日志、ASP.NET Core 异常特性与框架出口白名单，无新增项目或包依赖。[日志等级](../../../aspnet-core/framework/src/Nexus.Observability/README.md#日志级别)和[按关联 ID 定位故障](../../../aspnet-core/framework/src/Nexus.AspNetCore/README.md#关联与日志)列出配置与导出边界。

- Unit Test　[等级测试](../../../aspnet-core/framework/test/Nexus.Observability.Tests/Configuration/LoggingTests.cs) 首轮复现 Microsoft 信息日志、SQL 失败命令可见。补齐默认值后 2/2 通过，覆盖标准分类覆盖、请求和任务信息、ABP 警告及两类 SQL 命令过滤。
- Integration Test　[请求日志测试](../../../aspnet-core/framework/test/Nexus.HttpApi.Tests/Tracing/RequestLogTests.cs) 首轮按响应 ID 查不到入口日志。登记摘要和故障模板后，200、403、普通 500 以及 MVC 500、503 均能由 ID 找到对应的服务端 Span，三个故障各一条 Error。正常取消不增加异常记录。原始 OTLP 报文不含给消息、参数、作用域、异常及内层异常、路径、查询串、令牌和 Cookie 注入的敏感标记。HTTP API 回归 19/19，ASP.NET Core 回归 14/14。
- Integration Test　[网关与 IAM 会话故障](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GatewayTests.cs) 最初只有 503 摘要。两处捕获点传递异常后，发现测试宿主的默认 HttpClient 会打印原始异常，改为与生产相同的 AddNexusHttpClient 注册，并替换远端处理器。网关连接回环不可用 Redis，IAM 测试宿主模拟颁发者请求故障。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~Cache_or_session_outage` 构建后，最后仅改测试装配，以同命令追加 `-p:BuildProjectReferences=false` 复验 2/2。远程日志关闭时有追踪、无导出记录，本地每次请求各一份摘要及脱敏异常。空响应、503 和 no-store 保持不变。
- Build Verification　在 `aspnet-core/` 使用 .NET SDK 10.0.107、`DOTNET_PROCESSOR_COUNT=1` 和 `-m:1`。首次还原用 `-p:NuGetAudit=false`，未执行外部包审计。通过 `dotnet test framework/test/Nexus.HttpApi.Tests --no-restore`、`dotnet test framework/test/Nexus.AspNetCore.Tests --no-restore -p:BuildProjectReferences=false` 及 IAM 专项构建受影响项目。观测组件经构建后执行 `dotnet test framework/test/Nexus.Observability.Tests --no-build --filter 'FullyQualifiedName~Configuration|FullyQualifiedName~ExportTests'`，含等级测试共 22/22。仅验证应用出口与本地日志，平台回查和全量回归由后续工单覆盖。
