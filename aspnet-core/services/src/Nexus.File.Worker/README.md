# Nexus.File.Worker

独立 Generic Host。先执行 [File 迁移](../Nexus.DbMigrator/README.md)，配置与 [API](../Nexus.File.HttpApi.Host/README.md) 相同的 `ConnectionStrings__File`、共享磁盘绝对路径 `File__DiskRoot` 和 `File__UploadRetention` 各项。在 aspnet-core 下执行 `dotnet run --project services/src/Nexus.File.Worker`。启动不执行迁移，不提供 HTTP 端点。

## 任务组

按 [Nacos 约定](../../../framework/src/Nexus.Configuration.Nacos/README.md) 为 API 和 Worker 分别指定 Data ID。同一 Worker 部署的副本共用一份配置，重启加载。以下 JSON 适用于只承担合并的实例。

```json
{
  "File": {
    "Worker": {
      "PollMilliseconds": 1000,
      "LeaseSeconds": 60,
      "Groups": { "UploadMerge": 2 }
    }
  }
}
```

未设置 Groups 时采用下表的每实例上限。指定后只运行列出的组，0 表示关闭。环境变量例如 `File__Worker__Groups__UploadMerge=2`。每组复用独立的 [周期任务](../../../framework/src/Nexus.BackgroundWorkers/README.md)，每轮领取最多一批，等待该批结束。轮询周期默认 1000 毫秒，租约默认 60 秒，每三分之一租期续租。

| 名称 | 任务 | 默认上限 |
| --- | --- | ---: |
| Archive | 单文件归档 | 4 |
| Recalculate | 历史规则重算 | 1 |
| MergeTags | 标签合并 | 1 |
| Thumbnail | 缩略图 | 2 |
| BatchFiles | 批量文件操作 | 2 |
| Cleanup | 存储清理 | 1 |
| UploadMerge | 上传合并与校验 | 2 |

本期已装配 UploadMerge 和 BatchFiles 处理器。BatchFiles 负责[大型目录删除](../../../../docs/file/organization/changes/0006-directories.md)，需要至少一个启用该组的实例。未装配处理器的组保留待处理记录。其他组由相应业务工单在[宿主模块](NexusFileWorkerModule.cs)中各注册一个作用域内的 [IFileTaskHandler](../../../modules/file/src/Nexus.File.Application/Tasks/IFileTaskHandler.cs)。

## 处理器约定

每个任务在独立作用域中执行。PrepareAsync 在事务外准备内容，长任务可在此阶段调用 [FileTaskQueue.CommitAsync](../../../modules/file/src/Nexus.File.Application/Tasks/FileTaskQueue.cs) 并传入非空 checkpoint，在短事务内写入本批变更和游标。返回 false 时立即停止。下次领取从 task.Progress 继续。最终 CommitAsync 回调已在受租约保护的短事务内执行，只写本地业务数据。丢失租约后本批回滚。不得自行开启独立业务写入事务或在提交回调内调用远程服务。

轮询依赖 PostgreSQL 数据库时间。实例退出留下的 Running 任务到期可接管。临时故障最多重试五次，具体规则见[模块架构](../../../../docs/file/architecture.md)。校验与提交失败由上传方查询会话后重试完成。
