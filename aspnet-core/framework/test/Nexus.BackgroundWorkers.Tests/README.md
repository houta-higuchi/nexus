# Nexus.BackgroundWorkers.Tests

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.BackgroundWorkers.Tests`，无需容器。通过 [NexusBackgroundWorkersTestsModule](NexusBackgroundWorkersTestsModule.cs) 和 [ModuleFixture](../Nexus.TestBase/README.md) 解析托管服务。使用 FakeTimeProvider 推进定时器，控制任务完成、抛错与取消，验证每轮作用域释放、独立工作单元和安全日志。

本工程覆盖[调度与配置](../../src/Nexus.BackgroundWorkers/README.md)。真实 PostgreSQL 事务见 [IAM 集成测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)，从 aspnet-core 下执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter FullyQualifiedName~Auditing`，默认跳过浏览器。

[任务监测测试](Scheduling/WorkerTelemetryTests.cs)在非 Web 的 ABP 模块内按宿主生命周期启动和停止托管服务，通过[回环 OTLP 接收端](../Nexus.Integration.TestBase/README.md#otlp-接收端)断言独立根、作用域释放、任务结果、耗时和最近执行时间。进程指标和多宿主隔离见[运行时测试](../Nexus.Observability.Tests/Export/RuntimeTests.cs)。
