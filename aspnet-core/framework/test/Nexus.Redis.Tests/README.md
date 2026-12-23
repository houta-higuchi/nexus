# Nexus.Redis.Tests

从 aspnet-core 目录运行 `dotnet test framework/test/Nexus.Redis.Tests -m:1`。需要 Docker 和 Redis 7 Alpine 镜像，无需 Compose、PostgreSQL 或浏览器。

[RedisTests](Connections/RedisTests.cs) 通过 ASP.NET Core 测试宿主加载 [NexusRedisModule](../../src/Nexus.Redis/NexusRedisModule.cs)，验证启动配置、连接和健康检查。普通宿主同时验证 Redis 故障时存活 200 与就绪 503。真实 Redis 暂停处理命令验证取消一个等待方不影响其他探测，临时设置并解除密码验证首次失败后的恢复。网关的双实例续期、站点隔离和撤销场景由 [TicketRenewalTests](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/TicketRenewalTests.cs) 验证。
