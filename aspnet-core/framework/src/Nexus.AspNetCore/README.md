# Nexus.AspNetCore

普通 Web 项目引用此项目，根模块声明 `[DependsOn(typeof(NexusAspNetCoreModule))]`，提供认证方案和业务端点。在 Program.cs 使用 [NexusApplication](Hosting/NexusApplication.cs)。

```csharp
using Nexus.AspNetCore.Hosting;

await NexusApplication.RunAsync<ProductHttpApiHostModule>(args);
```

[模块](NexusAspNetCoreModule.cs) 在 ABP 初始化时装配管道。测试可调用 `await NexusApplication.CreateAsync<TModule>(args, settings, web => web.UseTestServer())` 替换配置和服务器。返回已经初始化、等待启动的 WebApplication，交给 TestEnvironment 或自行启动、停止和异步释放。不要再次初始化。

普通宿主默认提供 `GET /health` 存活探针，只验证进程是否能响应，不执行依赖检查。由宿主单独在受控入口映射带 ready 标签的检查。只有 Development 环境映射 `/openapi/v1.json`。实际调用见[独立测试](../../test/Nexus.AspNetCore.Tests/README.md)。

## 扩展与边界

在根模块的 `PreConfigureServices` 调用 `PreConfigure<NexusWebOptions>`，命名空间为 `Nexus.AspNetCore.Options`。普通管道依次建立关联与结构化日志、捕获异常、请求本地化、路由、可选命名 CORS 策略、认证、可选租户解析、授权、ABP 审计、工作单元和端点。需要 CORS 时在宿主注册策略并设置 `CorsPolicy`。可通过 `ConfigureTenant` 在认证后添加租户中间件。请求日志在授权前保留解析后的租户标识，正常结束和抛出异常时均可使用。认证方案和业务授权由消费方声明。控制器保留 ASP.NET Core 模型绑定与验证，事务由 ABP 用例工作单元决定。未处理异常返回脱敏 ABP 错误结构，已经开始输出的响应不重写。默认支持英文与简体中文，错误按请求语言选择资源。依赖连接失败或出站 HTTP 超时返回 503，请求方取消时不重写响应。

[认证中心](../../../services/src/Nexus.AuthServer/NexusAuthServerModule.cs)、[IAM](../../../services/src/Nexus.Iam.HttpApi.Host/NexusIamHttpApiHostModule.cs) 和[网关](../../../gateways/src/Nexus.WebGateway/NexusWebGatewayModule.cs) 自行构建宿主，设置 `options.OrdinaryApi = false`。初始化时只装配一次关联、日志和外层异常处理。原有登录事务、拒绝审计和代理错误处理仍在各自边界内。未处理异常保留空响应，不自动增加控制器、工作单元、健康或文档路由。

## 应用服务追踪

普通与特殊 Web 宿主在开启遥测和追踪后，默认通过 [ABP 拦截器](Tracing/ApplicationServiceInterceptor.cs) 追踪经 DI 代理执行的应用服务，包括直接继承 `ApplicationService` 的实现。宿主只需 ABP 应用契约包中的 `IApplicationService` 标记，业务模块不引用观测组件。显式 MVC 控制器即使实现同一契约也不会产生重复的服务 Span。类代理要求方法可重写，手动构造实例或同一对象内部直接调用不保证经过代理。

服务操作以实现类和方法命名，如 `UserAppService.GetListAsync`。注册阶段按公开方法登记导出白名单。调用期间保留父上下文，等待异步方法返回并记录耗时。`nexus.application.outcome` 区分正常返回 `success`、ABP 授权拒绝 `denied` 和其他异常 `failure`。拒绝不标为技术故障。结果仅描述这次方法调用，外层工作单元仍决定最终提交或回滚。不会采集参数、返回值和异常原文。

设置 `Nexus:Observability:Tracing:ApplicationServices=false` 并重启可单独关闭服务拦截。HTTP 入口和[手动步骤](../../test/Nexus.HttpApi.Tests/Catalog/TopicReader.cs)仍可独立追踪。在宿主构建前通过 `services.ConfigureNexusTelemetry(policy => policy.AllowOperation("catalog.read"))` 登记固定操作名。在业务类中仅使用 `System.Diagnostics` 的原生接口。

```csharp
private static readonly ActivitySource Source = new ActivitySource("Nexus.Catalog");

private async Task LoadAsync(CancellationToken cancellationToken)
{
    using var step = Source.StartActivity("catalog.read");
    await ReadCatalogAsync(cancellationToken);
    step?.SetStatus(ActivityStatusCode.Ok);
}
```

## 关联与日志

每次外部请求生成新的 32 位十六进制 ID，覆盖响应里的 X-Correlation-Id。ABP 的 ICorrelationIdProvider、普通审计上下文和请求日志使用同一值。请求日志只取方法、路由模板、状态、耗时、服务、关联和可用的用户、租户、Activity 跟踪标识。默认关闭包含查询串的框架请求摘要及原始审计文本日志。持久化审计仍由应用选装。

远程日志开启后，使用响应的 `X-Correlation-Id` 查找属性 `CorrelationId` 相同的 Information 摘要，再按 OTLP 原生 TraceId 与 SpanId 查找本次请求的追踪和错误。摘要导出方法、可用的路由模板、状态和毫秒耗时。用户和租户标识仅留在原有本地摘要。关闭远程日志不影响本地输出。

[请求日志](Middleware/RequestLog.cs)在最终状态为 5xx 且有 `IExceptionHandlerFeature` 时记录一条 Error。500 使用 `InternalError`，503 使用 `Unavailable`。异常类型和最多 16 帧的类型与方法名来自程序元数据，不记录原始异常消息、参数、源文件或行号。调用方取消、普通拒绝和没有本地异常的下游错误响应不会生成异常记录。自定义错误转换器保留原有响应，并通过 ASP.NET Core 的 `IExceptionHandlerFeature` 提供异常，无需再打印异常。

只有直接的 HTTPS 客户端证书通过服务器 TLS 校验，且其 SHA-256 指纹与 `Nexus__Web__TrustedClientCertificateSha256` 配置的 64 位十六进制文本一致，才允许接收单个有效关联 ID。显式配置的指纹必须是 64 位十六进制文本，否则启动失败，错误只标出配置键。未配置指纹、证书不匹配、关联头重复、值为空 GUID 或格式错误时重新生成。不要把客户端可写的转发头映射为可信证书。该信任只影响关联，业务身份、Session 和权限仍逐次校验。

## 遥测

普通与特殊宿主均通过公共注册入口接入 [Nexus.Observability](../Nexus.Observability/README.md)，默认关闭远程导出。开启后按宿主配置使用独立资源标识，RequestContextMiddleware 在关联与日志之前进入当前宿主的执行上下文。[并发宿主验收](../../test/Nexus.AspNetCore.Tests/Hosting/ObservabilityTests.cs)覆盖同进程服务隔离。

### HTTP 追踪

请求进入所属宿主后，[HttpServerTrace](Middleware/HttpServerTrace.cs) 创建一次 `http.server`，在请求摘要之后结束。新建的 Activity 也供同一请求的业务操作、日志和出站客户端使用。未启用导出时仍生成本地追踪标识。

浏览器和未受信的直连请求从新追踪开始。在接收端校验直接 HTTPS 客户端证书后，只有指纹匹配的服务才能提供单个有效的 W3C `traceparent`。不沿用外部采样决策、`tracestate`、Baggage 或旧式请求追踪头，不把追踪 ID 作为授权依据，也不增加响应头。

`Nexus__Web__TrustedClientCertificateSha256` 同时允许继承追踪和符合上文约束的审计关联。只需要追踪时，在接收方按 `Nexus__Web__TrustedTraceClientCertificates__0`、`__1` 等分别配置 64 位十六进制 SHA-256 叶证书指纹。后者不能指定审计关联。部署示例见[网关文档](../../../gateways/src/Nexus.WebGateway/README.md#跨服务追踪)。
