# Nexus.Integration.TestBase

供使用真实 PostgreSQL、Redis 或 ASP.NET Core 宿主的集成测试项目直接引用。使用测试项目的 ASP.NET Core 运行时和 Testcontainers，不需要 ABP 模块。单独验证模块用 [Nexus.TestBase](../Nexus.TestBase/README.md)。

每个测试新建一个环境，按需启动 `postgres:16-alpine` 或 `redis:7-alpine`。使用 Testcontainers 随机映射的端口，无需 Compose。启动容器前确保可访问 Docker 和所需镜像。只使用测试内的连接串，迁移入口、种子、登录和权限由消费方负责。

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.Integration.TestBase.Tests`。真实登录示例见 [AdminFixture](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/AdminFixture.cs)。

## 在测试内装配

```csharp
await using var environment = new TestEnvironment();
await environment.StartPostgreSqlAsync();
await environment.StartRedisAsync();
var builder = WebApplication.CreateBuilder();
builder.WebHost.UseTestServer();
var host = builder.Build();
host.MapGet("/", () => "ready");
await environment.StartHostAsync(host);
using var client = host.GetTestClient();
Assert.Equal("ready", await client.GetStringAsync("/"));
```

示例使用 Microsoft.AspNetCore.TestHost 和 xUnit。只用网关时可省略数据库，完整例子见 [GatewayTests](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GatewayTests.cs)。[TestEnvironment](Fixtures/TestEnvironment.cs) 默认使用空内存配置，启动成功后分别写入 `ConnectionStrings:Default` 与 `ConnectionStrings:Redis`。可预先填入业务设置，将迁移回调传给 `StartPostgreSqlAsync`。需要模拟缓存中断时可停止 `StartRedisAsync` 返回的容器。

单个环境按顺序装配，避免多个用例共用。交给 `StartHostAsync` 的应用和环境创建的容器都由环境负责释放。启动取消或测试抛错时，`await using` 仍按创建的逆序停止和释放资源。单个清理操作失败后继续处理其余资源，最后抛出聚合异常。

## OTLP 接收端

[OtlpReceiver](Observability/OtlpReceiver.cs) 使用回环动态端口。每个用例 `await using var receiver = await OtlpReceiver.StartAsync();`，默认接收 HTTP/Protobuf，传 `grpc: true` 测试 gRPC。启动宿主前调用 `receiver.Configure(settings, "nexus-worker")` 写入显式测试配置。使用 `await receiver.WaitAsync(() => receiver.Spans.Any());` 等待预期数据，默认限时 15 秒。Traces、Logs 和 Metrics 保留资源分组，Spans、Records 和 Instruments 展平单个信号，Payloads 保存原始报文。只使用合成数据。参考[原生信号测试](../Nexus.Observability.Tests/Export/ExportTests.cs)。

用 `accept` 控制是否接收本次请求。回调返回 `true` 后才保存、解析和确认报文。模拟拒绝时自行写入响应状态并返回 `false`，模拟悬停时等待 `context.RequestAborted`，恢复后放行新请求。参考[出口故障测试](../Nexus.Observability.Tests/Export/ResilienceTests.cs)。

`Requests` 同时保留每个原始报文的路径与字节。[IAM 平台测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md#iam-平台回查)在宿主停止后检查完整负载，按原路径将通过检查的报文交给隔离 Collector。

[OtlpReplay](Observability/OtlpReplay.cs) 供[服务面板验收](../../../observability/service-dashboards.md)和[依赖面板验收](../../../observability/dependency-dashboards.md)在完成敏感载荷断言后调用。仅设置 `NEXUS_TEST_OTLP_PORT` 且 `NEXUS_TEST_OTLP_RUN` 是无连字符的 GUID 时，将副本的服务名改为 `nexus-场景-运行标识`（省略场景时沿用原服务名并附加运行标识），将追踪与指标转发到指定的本机回环端口，禁用代理和重定向，两类发送共享 60 秒取消期限。默认不转发，不改变接收端原始记录。
