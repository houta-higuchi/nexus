# Nexus.TestBase

[CapturedLogs](Logging/CapturedLogs.cs) 可单独作为 ILoggerProvider 使用。Messages 包含日志作用域、格式化消息和异常，Records 保留结构化字段的原始类型，便于核对关联标识和排查敏感数据泄露。

引用本类库，让测试模块通过 `[DependsOn(typeof(NexusTestBaseModule))]` 加载 Autofac。用 [ModuleFixture](Fixtures/ModuleFixture.cs) 启动指定的 ABP 模块并在独立作用域内运行回调。回调成功、异常或取消后都先释放作用域再关闭应用。服务仅在回调期有效。

```csharp
await ModuleFixture.RunAsync<NexusIamEntityFrameworkCoreTestsModule>(services =>
{
    Assert.NotNull(services.GetRequiredService<ISessionRepository>());
    return Task.CompletedTask;
});
```

传入 `settings` 后每次运行使用独立内存副本，模块改值不影响下一次运行。省略时从空配置开始。通过 `clock` 参数传入任意 `TimeProvider`，消费模块用 `TryAddSingleton` 注册默认时钟。省略该参数时由消费方决定时间来源。

[TestClock](Timing/TestClock.cs) 默认以当前 UTC 的整秒为起点，或传入指定时刻。将 `Elapsed` 设置为相对起点的时间差以控制 `GetUtcNow()`。计时器和高精度时间戳沿用系统行为。用例见 [ModuleFixtureTests](../Nexus.TestBase.Tests/Fixtures/ModuleFixtureTests.cs)。

可运行示例见 [PersistenceTests](../../../modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests/Persistence/PersistenceTests.cs)。业务依赖由调用方的模块声明。需要真实数据库或宿主时另引 [Nexus.Integration.TestBase](../Nexus.Integration.TestBase/README.md)。

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.TestBase.Tests`，不需要 Docker。
