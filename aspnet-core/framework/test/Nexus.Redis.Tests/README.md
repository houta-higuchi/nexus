# Nexus.Redis.Tests

从 aspnet-core 目录运行 `dotnet test framework/test/Nexus.Redis.Tests -m:1`。需要 Docker 和 Redis 7 Alpine 镜像，无需 Compose、PostgreSQL 或浏览器。

[RedisTests](Connections/RedisTests.cs) 通过 ASP.NET Core 测试宿主加载 [NexusRedisModule](../../src/Nexus.Redis/NexusRedisModule.cs)，验证启动配置、连接和健康检查。普通宿主同时验证 Redis 故障时存活 200 与就绪 503。真实 Redis 暂停处理命令验证取消一个等待方不影响其他探测，临时设置并解除密码验证首次失败后的恢复。网关的双实例续期、站点隔离和撤销场景由 [TicketRenewalTests](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/TicketRenewalTests.cs) 验证。

[RedisTelemetryTests](Connections/RedisTelemetryTests.cs) 使用相同隔离实例与[OTLP 接收端](../Nexus.Integration.TestBase/README.md#otlp-接收端)。从 `RedisConnection.GetAsync` 和会话 Cookie 公开的 `ITicketStore` 发起命令。核对父操作、命令次数、票据读写与 TTL、命中语义、故障恢复和三类信号原始字节。通过临时密码、CLIENT PAUSE 与错误的数据类型分别触发冷连接失败、命令超时及服务端错误。同进程两个宿主分别执行一次和两次 PING，第二个宿主关闭 Redis 追踪，指标仍按宿主独立计数。

仅验证遥测时运行 `dotnet test framework/test/Nexus.Redis.Tests -m:1 --filter FullyQualifiedName~RedisTelemetryTests`。测试项目额外引用 Nexus.Bff 加载真实票据存储，不要求独立认证服务。
