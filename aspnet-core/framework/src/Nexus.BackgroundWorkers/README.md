# Nexus.BackgroundWorkers

用 .NET BackgroundService 和 PeriodicTimer 在单个宿主内串行执行周期任务。宿主使用 Autofac，根模块依赖 [NexusBackgroundWorkersModule](NexusBackgroundWorkersModule.cs)，加载 AbpAutofacModule 和 AbpUnitOfWorkModule。引用项目后，任务实现 [IPeriodicJob](Scheduling/IPeriodicJob.cs)，依赖通过构造函数注入，异步操作传递取消令牌。

## 注册

参考 [IAM 清理任务](../../../services/src/Nexus.Iam.HttpApi.Host/BackgroundServices/AuditCleanupJob.cs) 和[宿主入口](../../../services/src/Nexus.Iam.HttpApi.Host/Program.cs)。每个任务类型注册一次。使用同一宿主时，任务类型短名称须不同，以区分配置和日志。

```csharp
using Nexus.BackgroundWorkers.Configuration;

builder.Services.AddNexusPeriodicWorker<AuditCleanupJob>(options =>
{
    options.RunOnStart = true;
    options.Period = TimeSpan.FromDays(1);
    options.UseTransactionalUnitOfWork = true;
});
```

配置节为 `Nexus:BackgroundWorkers:<任务类型短名称>`。由宿主配置源提供值，如环境变量 `Nexus__BackgroundWorkers__ReportJob__Period=01:00:00`。注册时的代码配置在绑定后生效，重启后使用新配置。

| 设置 | 默认值 | 说明 |
| --- | --- | --- |
| RunOnStart | true | 启动时执行一次。关闭后等到第一个周期执行。 |
| Period | 1.00:00:00 | 周期为 TimeSpan，启动检查范围为 1 到 4294967294 毫秒。 |
| UseTransactionalUnitOfWork | false | 开启时每次执行新建一个独立的事务工作单元，成功后提交，抛错或取消时释放并回滚。 |

## 执行边界

- 默认时钟为 TimeProvider.System。可在装配阶段替换 TimeProvider，计时器及传给任务的 UTC 时间共用该时钟。
- 每轮创建 Autofac Owned 作用域并等待释放，单个任务的下一轮不会与上一轮重叠。周期从启动时计算，长任务跨过多个刻度时 PeriodicTimer 合并为一次待执行通知。
- 失败记录任务名与异常类型，等待下一次通知，默认没有额外重试。宿主停止时向正在运行的任务传递取消令牌，正常取消不记为失败。任务应及时响应取消。
- 各实例单独调度，多实例需要任务可重复执行。无集群排他、重启补偿或持久化队列。事务仅覆盖参与工作单元的写入。

## 验证

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.BackgroundWorkers.Tests`。另见[独立测试](../../test/Nexus.BackgroundWorkers.Tests/README.md)。
