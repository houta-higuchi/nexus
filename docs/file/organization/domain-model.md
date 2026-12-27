# 文件组织与归档的领域模型

[共享术语](../GLOSSARY.md) · [目录与归档](design.md) · [上传与存储](../upload/design.md) · [文件管理页面](../explorer/design.md) · [变更记录](changes/0003-domain-model.md)

第十轮确认了逻辑模型，第十一轮补充了[数据库边界与生命周期](changes/0004-lifecycle.md)。表名和字段名用于说明关系。初始迁移仅登记 EF 迁移历史，业务表随功能工单建立。

## 数据库边界和主键

File 使用独立的 PostgreSQL 数据库 `nexus_file` 和 `FileDbContext`，由模块维护 EF Core 映射、迁移与快照。IAM 继续使用 `nexus_iam` 和 `IamDbContext`。两个数据库可以位于同一 PostgreSQL 实例，由现有 [Nexus.DbMigrator](../../../aspnet-core/services/src/Nexus.DbMigrator/README.md) 分别执行迁移。模块之间不建立数据库外键，操作者标识也不引用 IAM 内部表。

| 对象 | 主键方案 |
| --- | --- |
| File、FileVersion、Blob、Directory、Tag、TagValue、ArchiveRule、UploadSession、FileDirectory | GUID，由 ABP 的 `IGuidGenerator` 生成 |
| ArchiveRuleDirectory | RuleId + DirectoryId |
| ArchiveRuleItem | RuleId + SortOrder |
| UploadPart | UploadId + PartNumber |
| FileTag、FileDirectorySource | 可空的子标签或规则标识不直接用作主键组成部分。单独设计主键，另设业务唯一约束 |

## 文件、版本和物理内容

```mermaid
erDiagram
    File ||--|{ FileVersion : has
    Blob ||--o{ FileVersion : supplies
    Storage ||--o{ Blob : stores
    Storage ||--o{ UploadSession : receives
    UploadSession ||--o{ UploadPart : tracks
```

| 对象 | 主要字段 | 业务约束 |
| --- | --- | --- |
| File | Id、Name、Description、Properties、CurrentVersionId、CurrentVersionNumber、TagRevision、ConcurrencyStamp | 文件名可重复。Properties 使用 JSONB。另记录 CreationTime、CreatorId、LastModificationTime、IsDeleted 和 DeletionTime |
| FileVersion | Id、FileId、VersionNumber、BlobId、OriginalFileName、Extension、ContentType、Description、CreationTime、CreatorId | 同一文件的版本号唯一，从 V1 开始。Description 表示本次提交说明 |
| Blob | Id、StorageId、ObjectKey、SHA256、FileSize | 同一存储实例内按摘要和大小去重。同一份内容可供多个文件版本引用 |
| Storage | Id、存储类型、配置与状态 | 支持磁盘和 S3 兼容存储。会话保持原实例，按[存储状态](../upload/design.md)判断能否读写 |
| UploadSession、UploadPart | 会话、首次请求快照、当前元数据、分片编号、大小、摘要及进度 | 分片从 1 编号。快照用于识别重复请求，当前元数据用于提交。状态和恢复行为见[上传协议](../upload/design.md) |

请求标识映射的生命周期独立于分片内容清理。已完成时保留结果，取消或过期时保留对应终态，避免延迟请求重新创建会话。请求标识与原始参数的绑定不因修正元数据而改变。

文件列表通过当前版本引用读取必要信息。历史版本按文件分页查询。对于每个已提交文件，`CurrentVersionId` 指向该文件自己的版本，`CurrentVersionNumber` 等于该版本的编号。新增版本时校验基础版本，插入版本与更新当前版本指针在同一短事务中完成。

恢复历史版本会追加一个版本。复制文件创建独立文件及 V1，可复用源文件当前版本的 Blob。新文件不会继承源文件的操作历史。

### 共享内容回收

在 `FileVersion.BlobId` 上建立索引，依据实际存在的版本引用判断 Blob 能否回收，不维护独立引用计数。回收站内保留的版本仍算引用。最后一个引用消失后进入 24 小时等待期。实际清理前重新检查引用，并在并发控制下切换为禁止新增引用的删除状态。物理删除在事务外执行，失败后重试。

## 标签与目录配置

```mermaid
erDiagram
    File ||--o{ FileTag : has
    Tag ||--o{ FileTag : identifies
    Tag ||--o{ TagValue : defines
    TagValue |o--o{ FileTag : qualifies
    Directory ||--o{ ArchiveRule : anchors
    ArchiveRule ||--|{ ArchiveRuleItem : orders
    Tag ||--o{ ArchiveRuleItem : selects
```

| 对象 | 主要字段 | 业务约束 |
| --- | --- | --- |
| Tag | Id、Name、Type、启停状态 | 一级标签名称不区分大小写。类型为普通标签 Normal 或分类标签 Category |
| TagValue | Id、TagId、ScopeId、Value、启停状态 | 仅属于分类标签。同一分类、同一范围内原值唯一且区分大小写。旧入口固定为空范围 |
| FileTag | FileId、TagId、TagValueId | 普通标签的 TagValueId 为空。分类标签必须指定本分类的子标签 |
| ArchiveRule | Id、Name、RootDirectoryId、IsEnabled、Revision | 根目录引用虚拟目录，Revision 标识计算所依据的规则修订 |
| ArchiveRuleItem | RuleId、TagId、SortOrder | 同一规则内位置唯一。按位置升序还原接口中的有序一级标签数组 |

[FileTags 迁移](changes/0007-tags.md) 将一级名称以 ToUpperInvariant 规范化，保留原名。NormalizedName 与子标签原值使用 PostgreSQL 的 C 排序规则。TagValue 和 FileTag 用复合外键引用 Tag 的 Id 和 Type，FileTag 另用 TagId 和 TagValueId 引用同一分类的子标签。检查约束限定类型及值的有无。单文件替换标签时锁定文件行并校验 TagRevision，按一级标签 ID 顺序取共享锁，管理变更在同一一级标签上取排他锁。动态创建子标签时以分类、范围与原值判重，竞争方读取同一 ID。见[范围隔离与迁移](../recognition/changes/0004-scoped-tags.md)。

数据库需要区分两种重复关联。普通标签按 `(FileId, TagId)` 判重，分类标签按 `(FileId, TagId, TagValueId)` 判重。普通标签的空值不能使重复数据通过校验。子标签归属关系也须受数据库约束，例如不能把工单分类下的值关联为条码。

例如文件 A 拥有普通标签「生产文件」及两个条码值 `ABC123`、`abc123`，共三条 FileTag。规则依次选择「生产文件」「条码」，生成两个不同的条码目录。重复提交同一个条码值不增加关联。标签原值与虚拟路径转义的规则见[目录设计](design.md)。

## 虚拟目录与来源

```mermaid
erDiagram
    Directory |o--o{ Directory : contains
    Directory ||--o{ ArchiveRuleDirectory : maintained
    ArchiveRule ||--o{ ArchiveRuleDirectory : maintains
    File ||--o{ FileDirectory : appears
    Directory ||--o{ FileDirectory : lists
    FileDirectory ||--|{ FileDirectorySource : supported
    ArchiveRule |o--o{ FileDirectorySource : contributes
```

| 对象 | 主要字段 | 回答的问题 |
| --- | --- | --- |
| Directory | Id、ParentId、Name、CreationSource、CreationTime、CreatorId | 目录位于哪里，最初由谁创建 |
| ArchiveRuleDirectory | RuleId、DirectoryId | 目前有哪些规则维护这个目录 |
| FileDirectory | Id、FileId、DirectoryId | 这个文件是否出现在这个目录中 |
| FileDirectorySource | Id、FileDirectoryId、SourceType、RuleId | 文件为何出现在这里，哪些来源仍然有效 |

目录通过 ParentId 形成邻接表。根级目录没有父目录，同级名称唯一的约束也覆盖根级。所有虚拟目录按大小写精确判重，手动创建、文件夹上传和自动归档采用相同规则。按层查询直接子目录，完整路径通过递归查询得到。移动时不能指向自身或子孙目录。首期不冗余保存完整路径。

一个规则和一个目录之间最多有一条维护关系。规则复用手动目录时保留原 CreationSource。规则根目录由 RootDirectoryId 指定。一个目录有多个维护者时，移除其中一个不应解除其他维护关系。

规则停用时保留已有 FileDirectorySource 和 ArchiveRuleDirectory。停用期间可更新配置，已有结果保持冻结。重新启用后按最新配置重算。删除规则后异步移除该规则的来源和维护关系，保留其他来源。处理顺序需保证清理任务仍能定位原规则的来源。

同一 `(FileId, DirectoryId)` 只有一条 FileDirectory。每条关联最多有一个 Manual 来源，此时 RuleId 为空。ArchiveRule 来源必须标明规则，同一规则对同一关联只能贡献一次。目录浏览直接查询 FileDirectory，查看来源时再取明细。

### 持久化实现

[目录变更](changes/0006-directories.md) 在 PostgreSQL 16 上用 C 排序规则及 NULLS NOT DISTINCT 唯一索引覆盖根级同名和手动来源。结构变更使用独立事务级咨询锁，移动前递归读取目标父链。关联增删按文件行加锁，在同一事务内维护来源及唯一关联行。[归档迁移](changes/0008-archive.md) 增加规则外键、(RuleId, FileId) 游标索引和自动来源维护的目录 ID 数组 Path。ArchiveRuleDirectories 的 Uses 为该规则通过该节点的有效来源数。来源变化由触发器维护计数，归零时解除维护。ManuallyConfigured 标记人工调整，清理时保护目录，详见[目录维护与恢复](design.md#目录维护与恢复)。业务 API 只能操作手动来源。

### 示例：三种来源如何解除

| 依次发生的操作 | 剩余来源 | 目录中的文件行数 |
| --- | --- | --- |
| 手动添加文件，随后规则 A 和 B 命中同一位置 | 手动、A、B | 1 |
| 规则 A 不再匹配 | 手动、B | 1 |
| 用户移除手动关联 | B | 1 |
| 规则 B 不再匹配 | 无 | 0 |

移除最后一个来源与删除对应 FileDirectory 在同一事务中完成。若并发新增来源，不能留下没有关联的来源或误删仍有来源的关联。整个过程不删除文件或版本。

## 归档任务与并发

归档计算依赖 `ArchiveRule.Revision` 和 `File.TagRevision`。前者反映规则变化，后者反映文件标签集合变化。它们与用户追加版本时的基础版本号分别判断。

1. 任务记录计算所用的两个修订号。批量任务按文件取得标签修订号，按稳定游标读取候选文件。
2. 在写入目标关系的短事务中核对两个修订号，并保证核对与提交之间不能被并发修改绕过。任一不一致时放弃过期结果，交由最新任务重算。
3. 对通过检查的文件，仅替换当前规则贡献的来源。维护目录关系，保留其他规则与手动来源。进度和异常记录支持中断恢复。

例如任务读取规则修订 4 和文件标签修订 9 后，用户把条码从 A 改为 B，标签修订变为 10。即使规则仍为 4，旧任务也不能把文件重新放回 A。仅规则发生变化时同样适用。

普通标签改名时，即使 FileTag 不变，目标路径也会变化。通过 ArchiveRuleItem.TagId 找到所有引用它的规则，在修改标签名称的同一短事务内递增这些规则的 Revision，并为已启用的规则登记重算任务。停用的规则同样更新修订号，待启用时再计算。无需同步更新所有关联文件。

写入前还要确认规则仍处于可执行状态。停用后旧任务不能继续改变已冻结的关系。普通标签合并实际改变某个文件的标签集合时，递增该文件的 TagRevision，并按[合并规则](design.md)重算归档。

### 归档执行和恢复

任务的 TargetId 映射到原有 FileTasks.FileId 列，按任务组指向文件、会话、Blob、目录、规则、标签或本任务。Recalculate 任务的 TargetId 保存规则 ID，Progress 保存 Revision、Cursor、游标处的 TagRevision 和已处理候选数量 Processed。按文件 ID 升序分别从首标签、旧来源和归档异常读取有限候选，合并去重。Archive 组处理一个文件和全部启用规则，有计算计划时在 Progress 记录 TagRevision 和规则 ID 对应的修订号。两组均由领域策略计算路径，数据库在文件行排他锁和规则行共享锁内复核修订号和状态，失租回滚当前文件。操作目录时取得与手动结构变更互斥的共享事务锁。每页计划一次送到 PostgreSQL。为避免每个新节点单独往返数据库，过程中新增目录、关联和来源的 ID 使用 PostgreSQL gen_random_uuid()。按文件提交，完成整页后保存游标。已提交但未保存进度的文件允许幂等重放。

删除时先标记 Deleting 并递增修订号。Worker 从剩余来源和异常中分批处理，删除本身就是进度，直到清空。最后与任务完结一起移除规则和规则项。ArchiveExceptions 以规则 ID 和文件 ID 为键，保留当前错误、计算依据和任务 ID，重新归档后清除已解决异常。

### 标签合并与批量任务的恢复位置

[工单 10](changes/0009-merge-batch.md) 在 Tags 增加 MergeTaskId 和 MergeSource。受理时按 ID 锁住源和目标，按规则 ID 锁定仍引用源的配置，复核当前规则项后再修改。只替换原位置的 TagId。任务与规则变更同事务提交。MergeTags 的 TargetId 是源标签，Progress 保存目标和计数。新关联受到限制，未处理的源关联就是剩余工作。每页先锁文件，再读取当前关联，只对实际删除源关联的文件补目标、修订并登记归档。工作单元以任务租约校验为提交条件。

BatchFiles 的文件操作在 Payload 保存输入，TargetId 复用任务 ID。Progress 记录文件 ID 游标、处理数、失败数和是否只在重试明细。文件变更与游标一起提交。业务失败先回滚该文件，再以 (TaskId, FileId) 为键记录 TaskFailures 并更新游标。重试只扫描尚未解决的明细，成功时移除对应项。大型目录删除仍用目录 ID，兼容原 DeleteDirectory 标识，提交后以 DeleteDirectory 加冒号和累计处理数量保存进度。

FileTasks 增加 StartedAt、FinishedAt 和 ManualRetries。控制请求排他锁定任务行并清空旧租约。暂停、失败待重试的目录删除仍保护目标子树。管理端只返回进度摘要和单独分页的失败项，不返回租约或原始批量参数。

## 文件操作历史

FileOperationLog 独立记录业务事件，供文件详情按时间追溯。记录应能说明哪个文件、何时、由谁执行了什么操作，以及相关版本、目录、规则或变更内容。保留框架原有的技术审计。

| 事件类别 | 记录内容 |
| --- | --- |
| 文件 | 创建、复制、重命名 |
| 标签与目录 | 标签添加或移除、目录关联或解除、自动归档 |
| 版本 | 追加新版本、从历史版本恢复 |
| 生命周期 | 删除、从回收站恢复、永久清理 |

### 保留期限

| 记录 | 保留策略 |
| --- | --- |
| 文件业务操作历史 | 文件存在期间持续保留，包含在回收站的时间。永久删除后默认再保留 180 天 |
| 归档操作 | 仅记录实际变更。重算结果未变化时不写文件操作历史 |
| 后台任务执行明细 | 默认保留 90 天，独立于文件历史 |

保留期限可配置，操作历史表预留按时间分区的能力。永久删除文件不能级联删除尚在保留期内的操作历史。物理内容清理和任务明细过期都不会提前结束文件历史的保留期。

### 生命周期落库

[工单 13](changes/0010-retention.md) 沿用 Files 的软删除列，移入回收站时在文件锁内保存 ManualDirectories，清空目录来源与归档异常。保留标签、版本和当前版本指针。恢复时跳过不存在或正在删除的目录，重建手动来源并登记归档。永久删除按 ID 顺序锁定相关 Blobs，复核是否还有其他文件版本引用，在同一事务标记 UnreferencedAt 并删除版本和文件。上传唯一键冲突时在行锁内取消等待，副本创建也复核可引用性。Cleanup 等待满 24 小时后再次检查引用，先提交 Deleting 再执行存储删除。重试只用原始对象键，成功后移除登记。

FileOperationLogs 无文件外键。PostgreSQL 行触发器与真实数据变更同事务，覆盖版本创建、文件改名、生命周期、标签和目录来源，包括目录级联删除。归档来源未改变时不写记录。actorId 来自请求、上传会话或批量任务创建人，匿名上传和自动任务可为空。relatedId 和 sourceId 的含义见[管理契约](openapi.yaml)。文件 ID、时间和事件 ID 组合索引用于倒序列表，Purged 的时间索引用于清理整个文件的历史。历史从迁移后开始记录，不推测旧文件的创建和变更事件。
