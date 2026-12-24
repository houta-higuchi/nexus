Status: ready-for-agent
Blocked by: 02

# 07 ABP 应用服务追踪

## 交付内容

开发者能在请求时间线上区分应用服务、嵌套服务和手动标记的业务步骤。提供使用原生 ActivitySource 的扩展示例，支持按配置关闭自动拦截。

[规格](../spec.md)用户故事 5、9、18、20。对应[验收标准](../../../docs/framework/observability/acceptance.md) A03、A04。

## 验收条件

- [x] Integration Test　通过 HTTP 和本地依赖注入分别调用应用服务，覆盖直接继承 ABP 基类的实现。每次实际执行只有一个对应服务 Span。
- [x] Integration Test　嵌套调用、异步等待和手动步骤的父子关系、耗时及结果正确，异常后上下文不泄漏到下一次调用。
- [x] Integration Test　关闭自动拦截后仍可观察 HTTP 和手动步骤。授权拒绝、返回结果、异常及工作单元回滚行为保持不变。

## Comments

### 2026-12-24 ABP 应用服务追踪

基线 `bb0b580`，按[变更记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)实施，合入 `1d57dd1` 时保留 04 HTTP 白名单和 07 服务拦截注册。Web 宿主引用现有版本的 ABP 应用契约包以识别 `IApplicationService`，不额外装配应用实现模块。业务项目及独立采集库的依赖不变。见[开关、适用边界和手动埋点](../../../aspnet-core/framework/src/Nexus.AspNetCore/README.md#应用服务追踪)。

在 `aspnet-core/` 用 .NET SDK 10.0.107 和 `DOTNET_PROCESSOR_COUNT=1` 执行。按项目还原时使用 `-p:NuGetAudit=false`，未执行外部漏洞审计。

- Integration Test　[HTTP 与本地代理](../../../aspnet-core/framework/test/Nexus.HttpApi.Tests/Tracing/ApplicationTracingTests.cs)首轮两次调用均无服务 Span。接入后发现异常未标记失败、403 被标记为技术故障，逐项修正。通过测试宿主与回环 OTLP 接收端核对直接继承 ApplicationService 的 Note、继承读方法的 Topic、异步手动步骤、异常后下一次调用及双宿主隔离。
- Integration Test　[工作单元](../../../aspnet-core/framework/test/Nexus.Sample.IntegrationTests/Products/ProductTests.cs)在真实 PostgreSQL 16 临时库分别开启和关闭自动拦截，事务内刷新写入并读回，回滚后通过独立请求确认 404。合并前 `dotnet test framework/test/Nexus.Sample.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~Application_tracing` 通过 2/2。
- 合并后 `dotnet test framework/test/Nexus.HttpApi.Tests --no-restore -m:1` 通过 18/18。开启时依次为 `http.server`、`NoteAppService.CreateAsync`、`TopicAppService.GetAsync`、`catalog.read`。关闭时手动步骤的直接父级是 `http.server`。授权拒绝在两端均返回 403，开启后记录 `denied` 且不设 Error。真实 IAM 和平台回查由 13 验收。
- 合并后对同一工作单元命令追加 `-p:BuildProjectReferences=false`，复用上述构建，2/2 再次通过。检查本单文档相对路径及 `git diff --check` 均通过。
