# Nexus.File.Worker

独立 Generic Host。先执行 [File 迁移](../Nexus.DbMigrator/README.md)，配置与 [API](../Nexus.File.HttpApi.Host/README.md) 相同的 `ConnectionStrings__File`、存储配置（共享磁盘绝对路径 `File__DiskRoot` 或 [S3 配置](../../../modules/file/src/Nexus.File.Storage/README.md)） 和 `File__UploadRetention` 各项。在 aspnet-core 下执行 `dotnet run --project services/src/Nexus.File.Worker`。启动不执行迁移，不提供 HTTP 端点。[File 接管演练](../../../../docs/iam/authorization/file-migration.md#分批启动)还需与 API 共享磁盘退役标记，禁止删除授权配置恢复旧任务执行。

Worker 在读取 Nacos 后、装配任务前注册[独立宿主监测](../../../framework/src/Nexus.Observability/README.md)。默认关闭远程导出。启用后按实例检查实际采集结果。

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

本期已装配 Thumbnail、UploadMerge、BatchFiles、MergeTags、Archive、Cleanup 和 Recalculate 处理器。BatchFiles 负责[大型目录删除](../../../../docs/file/organization/changes/0006-directories.md)，需要至少一个启用该组的实例。未装配处理器的组保留待处理记录。其他组由相应业务工单在[宿主模块](NexusFileWorkerModule.cs)中各注册一个作用域内的 [IFileTaskHandler](../../../modules/file/src/Nexus.File.Application/Tasks/IFileTaskHandler.cs)。

## 处理器约定

每个任务在独立作用域中执行。PrepareAsync 在事务外准备内容，长任务可在此阶段调用 [FileTaskQueue.CommitAsync](../../../modules/file/src/Nexus.File.Application/Tasks/FileTaskQueue.cs) 并传入非空 checkpoint，在短事务内写入本批变更和游标。返回 false 时立即停止。下次领取从 task.Progress 继续。最终 CommitAsync 回调已在受租约保护的短事务内执行，只写本地业务数据。丢失租约后本批回滚。归档在下述逐文件事务中校验租约，其他处理器使用队列提交。提交回调内不得调用远程服务。

轮询依赖 PostgreSQL 数据库时间。实例退出留下的 Running 任务到期可接管。临时故障最多重试五次，具体规则见[模块架构](../../../../docs/file/architecture.md)。校验与提交失败由上传方查询会话后重试完成。

## 归档

[目录配置](../../../../docs/file/organization/design.md) 使用 Archive 和 Recalculate 两组。每组至少在一个实例上启用。设置 `File__Worker__Archive__BatchSize` 控制历史重算每页候选数，默认 500，范围 1～1000。部署前执行 ArchiveRules 与 ArchiveSources 迁移。两组共用 [归档处理器](../../../modules/file/src/Nexus.File.Application/Archives/ArchiveHandler.cs)。

归档在非事务性工作单元中批量读取并提交计划。PostgreSQL 过程为每个文件开启独立事务并在提交前验证租约。历史重算每完成一页由队列另存进度，进度之前发生故障时会从上一次游标重复处理，来源按唯一键去重。归档异常从管理接口读取，数据库临时故障沿用任务重试策略。

## 合并和批量操作

[标签合并和批量文件操作](../../../../docs/file/organization/changes/0009-merge-batch.md) 需要先执行 TagMerge、TaskControl、BatchFiles 迁移，再部署新版 API 和 Worker。至少各有一个实例启用 MergeTags 和 BatchFiles。合并每批最多 500 个文件，已处理的源关联会从下一批候选消失。BatchFiles 兼容大型目录删除，新增的文件操作每页默认读取 500 个 ID，用 `File__Worker__BatchFiles__BatchSize` 配置为 1～1000。每个文件的业务变更和进度同事务提交。业务异常回滚当前文件，再保存失败明细和进度。

## 多存储配置

[上海 COS 位置](../../../modules/file/src/Nexus.File.Storage/README.md#上海-cos-位置)要求两个宿主均设 `File__Locations__<别名>__AddressingStyle=VirtualHost`，使用相同的 HTTPS 区域端点、完整桶名及 `Region=ap-shanghai`。普通 S3 省略寻址方式保持路径式。API 探测会创建并中止一次空分片上传，默认实例保持不变，Worker 读写另行验证。

API 和 Worker 共享同一数据库、受信任位置别名 `File__Locations__<别名>__…` 及 S3 凭据保护密钥 `File__StorageKey`。见[部署与密钥说明](../../../modules/file/src/Nexus.File.Storage/README.md#多实例管理)。配置变动后重启，原位置不可改作其他用途。写入并发占用对应数据库会话，预留管理请求连接。

## 清理和保留

上线前备份 File 库和存储，停止旧写入者，执行包含 RecycleFiles、FileOperations、CleanupRetention、DeferBlockedArchive、CleanupInventory 的最新迁移，再部署新 API 和 Worker。至少一个实例启用 Cleanup。回滚先停写并恢复配套备份，迁移回退会丢失回收站快照和操作历史，无法恢复已清理对象。

| 配置 | 默认值 | 含义 |
| --- | ---: | --- |
| File__Worker__Cleanup__IntervalSeconds | 60 | 两次清理任务登记的最小间隔 |
| File__Worker__Cleanup__RecycleDays | 30 | 从进入回收站起算 |
| File__Worker__Cleanup__TaskDays | 90 | 从任务结束起算 |
| File__Worker__Cleanup__HistoryDays | 180 | 从永久删除文件起算 |

四项均为正整数。多副本按数据库锁登记清理任务，共用租约和分类重试。每轮各取最多 500 份到期文件、可清理的空目录或过期记录。Blob、会话与完整对象检查按可清理实例分别限 500 条。每个无登记对象记录警告并保留，任务表 Progress 保存总数和前 100 条明细。见[一致性检查](../../../../docs/file/upload/design.md#存储清理和一致性检查)和[目录维护与恢复](../../../../docs/file/organization/design.md#目录维护与恢复)。按文件提交永久删除。未完成收尾的标签合并和大型目录删除失败任务保留，避免释放控制入口后仍锁定源数据。物理回收只使用 Enabled、Draining 的原实例，ReadOnly、Disabled 等恢复可写再处理。Blob 等待期固定 24 小时。

上传保留参数与 [API](../Nexus.File.HttpApi.Host/README.md#上传请求恢复) 一致。清理跳过正在写入或正在合并的会话。会话完成、取消或过期后，先清理存储端临时数据并复核完整对象是否属于已登记 Blob。清理成功后删除分片记录，标记 Cleaned。到期再清理会话，成功请求映射按自身到期时间独立移除。旧版本没有到期时间的完成会话按创建时间加 SessionDays 计算。物理删除失败保留登记，重试期间拒绝引用正在删除的 Blob。S3 所需权限和桶侧策略见[存储配置](../../../modules/file/src/Nexus.File.Storage/README.md)。

## 图片缩略图

先执行 BlobThumbnails 迁移。新上传或追加图片版本时，同一 Blob 只登记一项 Thumbnail 任务。至少在一个 Worker 启用该组，默认并发 2。SkiaSharp 解码单帧，原件上限 32 MiB，像素上限 2400 万。按实例并发预留内存及原生库运行环境。无需安装 kkFileView。

失败后原件仍然可用。修复存储或运行环境后，可在任务保留期内按[任务契约](../../../../docs/file/organization/openapi.yaml)筛选失败的 Thumbnail 任务并执行 retry。成功后刷新文件列表。两档 PNG 与任务完成在同一短事务提交，随 Blob 级联清理。该迁移不扫描或转换升级前的文件。

## 批量任务授权

启用[批量授权](../../../../docs/iam/authorization/task-identity.md#file-批量任务)后，Worker 使用每个动作独立的执行凭据。领取任务后先核验发起关系，再向受信任的 File 适配器取得该动作的明确文件许可。本次执行各页复用许可，重启和重试重新判定。没有适用的授权来源时任务失败。配置及切换边界见[实施记录](../../../../docs/iam/authorization/changes/0141-file-batch.md)。

## 隔离环境下的私有附件与统计过期清理

[File 隔离配置](../../../../docs/file/authorization/assistant-scopes.md)中的每组 ExpireEnabled 单独启用，Worker 运行环境为 Testing。调度每分钟补扫，每组单独取得机器令牌、复核任务准入并在独立事务处理最多 100 条已过期记录。任一组失败不会阻止另一组运行。停用业务入口后仍保留清理专机。
