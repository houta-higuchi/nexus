# File 模块技术架构

本文描述 File 模块架构。模块工程、宿主装配与独立迁移见[实施记录](upload/changes/0008-foundation.md)。见[模块设计入口](README.md)、[工程边界](upload/changes/0005-api-worker-storage.md)、[调度与契约](upload/changes/0006-contract-review.md)、[领域模型](organization/domain-model.md)、[传输设计](upload/design.md)和[目录归档](organization/design.md)。

## 部署与数据流

```mermaid
flowchart LR
    Admin[File Admin] --> Web[Nexus.WebGateway]
    Web --> API[Nexus.File.HttpApi.Host]
    Client[上传联调客户端] --> API
    API --> DB[(nexus_file)]
    Worker[Nexus.File.Worker] --> DB
    API --> Storage[磁盘或 S3]
    Worker --> Storage
    Migrator[Nexus.DbMigrator] --> DB
```

- API 宿主受理请求，处理流式传输，在业务短事务内登记需要异步执行的任务。管理后台沿用现有 [WebGateway](../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)。测试客户端可以直连上传接口。
- Worker 独立部署和扩容，领取并执行持久化任务。两个宿主共享应用层、领域层、数据访问和存储适配代码，各自负责装配。使用磁盘存储时，所有参与执行的实例都必须能访问对应会话的分片和完整内容。
- File 和 IAM 可以独立部署。File 使用独立的 PostgreSQL 数据库，由现有迁移宿主执行迁移。API 和 Worker 启动时不执行迁移。
- 跨模块只依赖 File 公开契约或 HTTP API。首期不把存储抽象提升到 Framework。文件权限和工厂网关均不在本期范围内。

## 工程边界

业务项目位于 `aspnet-core/modules/file/src/`，沿用[后端规范](../../aspnet-core/AGENTS.md)的六层划分并增加存储适配项目。宿主位于 `aspnet-core/services/src/`。

| 项目 | 主要职责与依赖 |
| --- | --- |
| Nexus.File.Domain.Shared | 枚举、常量、业务错误码与本地化 |
| Nexus.File.Domain | 领域规则、仓储与存储接口，引用 Domain.Shared |
| Nexus.File.Application.Contracts | 公开应用服务契约与 DTO，引用 Domain.Shared |
| Nexus.File.Application | 编排传输、版本、归档和任务用例，引用 Domain 和 Application.Contracts |
| Nexus.File.EntityFrameworkCore | FileDbContext、映射、仓储、数据库迁移与快照，引用 Domain |
| Nexus.File.HttpApi | 显式控制器、流和响应头处理，仅通过 Application.Contracts 调用应用服务 |
| Nexus.File.Storage | 磁盘、S3 适配器和提供程序工厂，引用本模块 Domain 并封装具体存储 SDK |
| Nexus.File.HttpApi.Host | 装配 HTTP、应用服务、数据访问和存储适配器 |
| Nexus.File.Worker | 装配调度、业务任务处理、数据访问和存储适配器，无需依赖 HttpApi |

[工程依赖检查](../../aspnet-core/test/Nexus.Architecture.Tests/Rules/DependencyRules.cs)，只对 File 存储适配项目放开必要的依赖关系。Domain 和 Application 不直接引用 Storage、EF Core 或厂商 SDK。其他业务模块不能引用 File 存储适配器。

测试项目放在 `aspnet-core/modules/file/test/`，包括 `Nexus.File.Domain.Tests`、`Nexus.File.Application.Tests`、`Nexus.File.EntityFrameworkCore.Tests` 和 `Nexus.File.IntegrationTests`。集成测试应覆盖两类存储的相同行为及多实例领取任务时的并发边界。

## 启动与迁移

部署时先给[迁移宿主](../../aspnet-core/services/src/Nexus.DbMigrator/README.md)注入 `ConnectionStrings__File`，指定独立的 PostgreSQL 数据库 `nexus_file`。在 `aspnet-core/` 下执行 `dotnet run --project services/src/Nexus.DbMigrator -- file`。无参数命令保持原 IAM 行为。

[API](../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md) 与 [Worker](../../aspnet-core/services/src/Nexus.File.Worker/README.md) 分别启动，配置相同的 File 数据库。两者独立加载启动配置。初始迁移仅建立迁移历史。[磁盘普通上传](upload/changes/0010-disk-upload.md) 迁移新增文件、版本、Blob、单片会话、归档任务及默认磁盘实例。[分片续传](upload/changes/0011-resumable.md) 迁移新增分片对象键和会话大小、摘要、期限与完成结果。[请求恢复](upload/changes/0012-request-recovery.md) 迁移新增独立请求映射。[版本与下载](upload/changes/0013-versions-download.md) 迁移补充版本说明，API 宿主使用 Nexus.HttpClients 向认证中心复核 File 应用准入。[FileTaskLeases](upload/changes/0014-worker.md) 扩展原归档任务表，Worker 已装配分片合并处理器。[VirtualDirectories 和 DirectorySources](organization/changes/0006-directories.md) 增加虚拟目录、文件关联和来源，Worker 的 BatchFiles 组接入大型目录删除。[FileTags](organization/changes/0007-tags.md) 增加标签和文件关联，API 及 Worker 的上传发布共用同一校验与关联事务。[ArchiveRules 与 ArchiveSources](organization/changes/0008-archive.md) 增加规则和维护关系。Worker 已装配 Archive 和 Recalculate 处理器。[TagMerge、TaskControl 与 BatchFiles](organization/changes/0009-merge-batch.md) 增加合并占用、任务时间、批量操作参数和失败明细。Worker 必须启用 MergeTags 与 BatchFiles，配置见 [Worker 说明](../../aspnet-core/services/src/Nexus.File.Worker/README.md)。其余组按业务工单接入。

StorageLocations 为位置和名称增加可空列，对非空物理位置建立唯一索引。StorageCredentials 增加 S3 凭据密文列。会话创建在登记前对可写默认行取得共享锁，切换默认实例在同一事务内先释放再取得唯一默认标记。配置更新使用事务级 PostgreSQL 咨询锁串行执行。写入只在存储 I/O 期间持有实例级共享会话锁和一个连接，无长事务。排空后切换只读、删除实例需先取得事务级排他锁。紧急停用不等待正在传输的数据流，拒绝后续请求并在提交分片、合并和发布时复核可写状态。未登记对象由清理任务处理。部署时须预留足够连接，使用保持后端会话的连接方式。

## 存储能力

Domain 定义两个传输接口及实例配置接口。[工单 11](upload/changes/0015-s3.md) 通过[适配器](../../aspnet-core/modules/file/src/Nexus.File.Storage/README.md)按实例选择磁盘或 S3，SDK 仅限 Nexus.File.Storage。下表列出当前传输接口。[工单 12](upload/changes/0016-storage.md) 增加实例管理、连接测试与统计，[工单 13](organization/changes/0010-retention.md) 接入定期回收和操作历史。新增 RecycleFiles、FileOperations 与 CleanupRetention 迁移，部署顺序见 [Worker 配置](../../aspnet-core/services/src/Nexus.File.Worker/README.md#清理和保留)。

| 接口 | 操作 |
| --- | --- |
| `IFileStorageProvider` | OpenReadAsync（完整或指定范围）、WriteAsync、DeleteAsync、CleanSessionAsync、GetVerifiedDigestAsync |
| `IMultipartStorageProvider` | InitiateAsync、UploadPartAsync、CompleteAsync、AbortAsync |

会话进度按数据库中已确认的分片返回。清理时按会话扫描临时对象并中止残留上传。提供程序按会话锁定的存储实例写入内容，读取时按指定版本的 Blob 定位实例。版本、去重、标签、虚拟目录、请求幂等和归档均由 File 业务层负责。HTTP 文件参数、请求上下文和响应头留在 HTTP 适配层，遵循[文件流控制器约定](../../aspnet-core/docs/coding-conventions.md)。

## 任务领取与调度

首期以 `nexus_file` 中的持久化任务表作为任务来源，复用 [Nexus.BackgroundWorkers](../../aspnet-core/framework/src/Nexus.BackgroundWorkers/README.md) 周期调度。File 负责批量领取、执行租约、续期、超时恢复、失败重试和进度持久化。首期任务执行不依赖 RabbitMQ。

各组独立配置和调度，并发上限按单个 Worker 实例计算。下表是各组默认值。[容量验证](organization/changes/0011-capacity.md)仅覆盖选定的负载与并发设置。例如三个实例均启用单文件自动归档且各配置为 4，该组总并发上限为 12。执行租约仍需确保同一任务只有一个有效执行者。

| 任务组 | 初始并发数 |
| --- | ---: |
| 单文件自动归档 | 4 |
| 历史规则重算 | 1 |
| 标签批量合并 | 1 |
| 图片缩略图 | 2 |
| 批量文件操作 | 2 |
| 存储清理 | 1 |
| 上传合并与校验 | 2 |

单文件归档和历史重算分别领取，防止长时间重算占满新文件的执行名额。大任务分批处理，按任务或批次建立独立作用域，避免一轮调度共用长事务。物理内容读写和合并在数据库事务之外执行。

### 部署配置

只维护一个 Worker 工程，通过配置指定每个部署启用的任务组及各组并发数。小规模部署可以由一个实例处理全部任务。需要隔离负载时，可以分别部署归档、上传合并、缩略图与清理等实例。每种在用的任务都应有实例负责领取。

按现有 [Nacos 模块](../../aspnet-core/framework/src/Nexus.Configuration.Nacos/README.md)约定由宿主加载配置，同一部署的副本共用配置。可用不同 Data ID 区分不同任务组合。配置使用启动快照，发布或回滚后重启生效。业务模块不直接依赖 Nacos。组名、轮询间隔、租期、启动配置和处理器约定见 [Worker 配置](../../aspnet-core/services/src/Nexus.File.Worker/README.md)。

每组按单实例上限领取一批。PostgreSQL 按创建时间和任务 ID 锁定可执行记录，跳过其他事务锁定的行。每次领取生成新令牌，租约、续期和重试使用数据库时钟。通常每个批次的进度与业务变更同事务提交，在落库时校验令牌、运行状态和租期，失租后整批回滚。未注册处理器的组不会领取。归档按文件提交，每个文件提交前验证租约，整页成功后再用队列保存游标。发生故障会重放尚未记入进度的文件。

### 失败分类与人工操作

| 结果 | 行为 |
| --- | --- |
| 可恢复任务发生临时网络或数据库连接故障 | 初次执行失败后最多自动重试 5 次，依次等待 10 秒、30 秒、2 分钟、10 分钟和 30 分钟 |
| 自动重试耗尽 | 标记失败并记录原因，可从[后台任务页面](explorer/design.md)发起人工重试 |
| 多个分类标签同时多值、业务数据不合法 | 记录异常明细，等待修正，不反复重试相同数据 |
| 上传完成阶段的业务提交失败 | 由调用方重新请求完成，不套用后台任务的自动重试策略 |

大任务暂停后保留已提交的进度，恢复时从持久化进度继续。取消仅适用于支持取消的任务，不回滚已成功提交的批次。任务明细默认保留 90 天，文件业务历史遵循[独立保留策略](organization/domain-model.md)。

### 上传完成与失败恢复

客户端调用完成接口后才可执行合并和校验。进入异步路径时，API 登记该次请求的工作并返回 202，Worker 执行已明确请求的工作。状态查询只读，重复调用完成接口不得并发合并同一会话。

如果内容已经合并但业务事务失败，保留可恢复内容，等待客户端重新调用完成接口。后台不得扫描未完成会话自行发起业务提交。提交成功后，归档和清理等独立任务可以按任务策略自动恢复。租约到期和重复请求的处理均需保证同一会话最多产生一次业务提交。
