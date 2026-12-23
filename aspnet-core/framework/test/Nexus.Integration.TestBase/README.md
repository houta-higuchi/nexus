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
