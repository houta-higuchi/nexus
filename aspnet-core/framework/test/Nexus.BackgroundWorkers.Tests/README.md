# Nexus.BackgroundWorkers.Tests

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.BackgroundWorkers.Tests`，无需容器。通过 [NexusBackgroundWorkersTestsModule](NexusBackgroundWorkersTestsModule.cs) 和 [ModuleFixture](../Nexus.TestBase/README.md) 解析托管服务。使用 FakeTimeProvider 推进定时器，控制任务完成、抛错与取消，验证每轮作用域释放、独立工作单元和安全日志。

本工程覆盖[调度与配置](../../src/Nexus.BackgroundWorkers/README.md)。真实 PostgreSQL 事务见 [IAM 集成测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)，从 aspnet-core 下执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter FullyQualifiedName~Auditing`，默认跳过浏览器。
