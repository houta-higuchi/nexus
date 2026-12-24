# Nexus.Observability

普通和特殊 Web 宿主均由 [Nexus.AspNetCore](../Nexus.AspNetCore/README.md) 装配一次。独立 Worker 或控制台在创建 Host 后、Build 前注册，调用 StartAsync 启动订阅，退出时停止并释放 Host。此库不依赖 Web、ABP、Nacos 或监测平台 SDK。

```csharp
using Nexus.Observability.Extensions;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddNexusObservability(builder.Configuration, builder.Environment.EnvironmentName);
builder.Services.ConfigureNexusTelemetry(policy =>
{
    policy.AllowOperation("sample.process");
    policy.AllowLog("Processed {result}");
    policy.AllowAttribute("result", value => value is "success" or "failure");
    policy.AllowMetric("nexus.sample.processed", "", ["result"]);
});
using var host = builder.Build();
await host.RunAsync();
```

## 启动配置

默认关闭远程导出，保留本地日志。启用时按[设计示例](../../../../docs/framework/observability/design.md#2-net-装配与配置)提供 `Nexus:Observability`，服务名使用小写的 `nexus-` 前缀和字母、数字、连字符。必须提供 OTLP 基础地址，禁止嵌入凭据、查询串或片段。仅在受控网络或回环测试中使用 HTTP。生产使用 HTTPS，凭据由部署环境注入。协议默认 `Grpc`，也支持 `HttpProtobuf`，后者自动追加信号路径。

跟踪、日志、指标可分别用 `Tracing:Enabled`、`Logging:Enabled`、`Metrics:Enabled` 关闭。跟踪比例默认 1，取值 0 到 1。远程日志最低等级默认 Information，指标默认每 15 秒导出。启动时按宿主 IConfiguration 已合并的优先级创建一次 [Options](Configuration/ObservabilityOptions.cs)，修改后重启。服务版本来自入口程序集，环境来自宿主，每次注册生成唯一实例标识。

[PostgreSQL 命令监测](PostgreSql/README.md)自动订阅驱动活动。可单独关闭数据库追踪，指标仍按全量命令统计。

## 日志级别

默认业务日志、请求摘要和周期任务使用 Information，Microsoft 与 Volo.Abp 从 Warning 开始，故障使用 Error。本地沿用宿主的日志提供程序和标准分类设置。例如排查 IAM 时可临时设置 `Logging__LogLevel__Nexus.Iam=Debug`。远程最低级别单独设置 `Nexus__Observability__Logging__MinimumLevel`，默认 Information，Microsoft 和 Volo.Abp 的远程级别至少为 Warning。远程出口只允许已登记的模板和字段。

本地与远程默认关闭 `Microsoft.EntityFrameworkCore.Database.Command` 和 `Npgsql.Command`，包括失败命令，避免 SQL 原文进入日志。数据库排障使用上面的 PostgreSQL 命令监测。

## 运行时和周期任务

启用指标后，每个宿主按指标导出周期采样当前进程，用同步 Gauge 上报。按资源中的服务和实例分组，同进程的多个宿主共享进程资源，不应对其读数求和。CPU 需要两次读数，首个完整采样周期结束后才有值。

| 指标 | 说明 |
| --- | --- |
| `process.cpu.utilization` | 进程消耗的 CPU 时间增量除以实际经过时间与 .NET 可用处理器数的乘积，范围 0～1 |
| `process.memory.usage` | 进程驻留内存，字节 |
| `nexus.runtime.gc.heap.size` | 当前托管堆估计字节数，采样不触发 GC |
| `nexus.runtime.gc.collections` | 进程启动至今的第 0 代回收次数，含更高代回收 |
| `dotnet.thread_pool.thread.count` | 当前线程池线程数 |

周期任务注册和指标见 [Nexus.BackgroundWorkers](../Nexus.BackgroundWorkers/README.md)。

## 原生埋点

业务模块只使用 ILogger、ActivitySource 和 Meter。示例中 source、meter、counter 可在类上声明为静态只读字段，整个进程复用。操作和日志正文使用固定名称或模板。

```csharp
using var source = new ActivitySource("Nexus.Sample");
using var meter = new Meter("Nexus.Sample");
var counter = meter.CreateCounter<long>("nexus.sample.processed");

using var activity = source.StartActivity("sample.process");
activity?.SetTag("result", "success");
counter.Add(1, new KeyValuePair<string, object?>("result", "success"));
logger.LogInformation("Processed {result}", "success");
```

由宿主或 Framework 在构建容器前[登记白名单](Configuration/TelemetryPolicy.cs)。属性同时校验键和值，整数在 OTLP 中为 long，浮点数为 double。指标先按宿主分流，仅接受 `Nexus.*` 下同步 Counter、UpDownCounter、Gauge 与 Histogram，注册时指定单位和有限的标签键，可传显式桶边界。属性校验须兼容原生和 OTLP 标量类型，不得抛异常。每个指标流最多 512 组标签组合。禁止将标识符或原始 URL 作为标签。

仅登记允许公开的固定日志模板及操作名。未登记的操作、日志、属性、指标以及事件、异常原文、链接、作用域标签和 exemplar 不导出。SDK 批量序列化后，[出口过滤](Export/OtlpHandler.cs)在发送前按 [OTLP 字段子集](Protocol/Otlp.proto)重新编码，丢弃未知字段。新增字段时同时维护协议、过滤规则及原始出站字节测试。

Web 请求自动进入所属宿主的执行上下文。同进程只有一个启用实例时允许独立操作。多个启用实例并存时，Worker 或非 HTTP 入口应构造函数注入 [TelemetryHost](Configuration/TelemetryHost.cs)，在最外层 `using var owner = telemetryHost.Enter();`，确保操作结束后再退出。没有归属的多宿主追踪和同步指标不导出。

## 验证

在 `aspnet-core/` 执行 `dotnet test framework/test/Nexus.Observability.Tests`、`dotnet test framework/test/Nexus.AspNetCore.Tests` 和 `dotnet test test/Nexus.Architecture.Tests`。参见[出口测试](../../test/Nexus.Observability.Tests/README.md)。
