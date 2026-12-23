# Nexus.Redis

为需要直接执行 Redis 命令的 ABP 宿主提供共享原生 `IConnectionMultiplexer` 的异步入口。生产依赖是 ABP Core、.NET 共享框架和 StackExchange.Redis，业务模块、数据库和其他宿主无需加载它。

## 接入

1. 引用 [Nexus.Redis.csproj](Nexus.Redis.csproj)，在消费模块声明 `[DependsOn(typeof(NexusRedisModule))]`。使用 [Nexus.Bff](../Nexus.Bff/README.md) 的网关已加载该模块。
2. 在部署环境注入 `ConnectionStrings__Redis`，或在配置文件使用 `ConnectionStrings:Redis`。仅本地无密码示例为 `localhost:6379,connectTimeout=5000,asyncTimeout=5000,connectRetry=3`。生产凭证来自密钥服务或受限环境变量。在消费模块可用 `Configure<RedisOptions>(options => options.ConnectionString = value)` 覆盖配置。更新配置后重启宿主。
3. 通过构造函数注入 [Nexus.Redis.Connections.RedisConnection](Connections/RedisConnection.cs)，用 `var connection = await redis.GetAsync(cancellationToken);` 获得 StackExchange.Redis 的 `IConnectionMultiplexer`，按需调用 `connection.GetDatabase()`。同一宿主各作用域共享连接，由容器负责释放。不要在请求内创建或释放连接。

启动时验证连接串、端点、超时及数据库编号。首次使用才异步建连。并发调用共享一次建连，取消仅结束当前调用方的等待。首次失败后下次调用重新尝试，容器异步释放已有连接。保留驱动配置语义，包括连接超时（默认 5 秒，较大的同步超时会抬高默认值）、异步超时（默认跟随同步超时）、首次连接重试和断线重连策略。用 `defaultDatabase` 选择逻辑库，部署环境之间使用独立实例或数据库。共享数据库的调用方负责键空间和原子条件。业务操作不会由本模块重放。

## 探测与故障

默认关闭 Redis 探测。按需设置 `Nexus__Redis__HealthCheckEnabled=true`，或在加载模块前设置 `builder.Configuration["Nexus:Redis:HealthCheckEnabled"] = "true"`。模块向 .NET 健康检查注册名称 `redis` 和标签 `ready`。宿主按自身访问策略映射检查，例如在受控的内部端口使用 `app.MapHealthChecks("/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })`。网关不会自动发布端点。

探测复用业务连接执行 PING。连接异常和恢复通过结构化日志记录，不附带连接串、命令或票据内容。调用方负责业务失败响应。例如网关在 Redis 访问失败时返回 503 和 no-store，不切换为本地会话。

## 验证

在 aspnet-core 下运行 `dotnet test framework/test/Nexus.Redis.Tests -m:1`，需要 Docker。详见[测试说明](../../test/Nexus.Redis.Tests/README.md)和[网关测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。
