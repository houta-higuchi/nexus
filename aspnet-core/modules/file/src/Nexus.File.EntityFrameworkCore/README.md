# Nexus.File.EntityFrameworkCore

[FileDbContext](Data/FileDbContext.cs) 使用独立的 PostgreSQL 数据库和命名连接串 `ConnectionStrings__File`。初始迁移只登记迁移历史。DiskUpload 迁移建立普通上传业务表、归档登记与默认磁盘实例。ResumableUpload 迁移为会话增加分片大小、预期和合并摘要、到期时间、完成结果及清理索引，为分片增加暂存对象键。UploadRequestRecovery 迁移新增 UploadRequests 表，按请求键唯一登记首次参数和独立成功结果。无会话外键，以便清理会话后保留结果。部署入口见 [DbMigrator](../../../../services/src/Nexus.DbMigrator/README.md)。

在 aspnet-core 下使用与项目 EF Core 主版本一致的 dotnet-ef。以下命令通过[设计时工厂](Data/FileDbContextFactory.cs)离线列出迁移。

```sh
dotnet ef migrations list --no-connect --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator
```

VersionDescription 迁移为 FileVersions 增加可空的 Description，保存该次追加版本的说明。既有版本保留空值。追加版本时在同一事务内先检查并更新文件并发戳及当前版本，再写入新版本。

FileTaskLeases 迁移保留既有 FileTasks。Type 记任务组，原 FileId 列在 Archive 组指向文件，在 UploadMerge 组指向会话。该列无文件外键。新增 LeaseId、AvailableAt、Progress、RetryCount 和 LastError。AvailableAt 为空时 Pending 可立即领取，其他 Pending 到达该时间才重试，Running 到达该时间即失租。领取使用 PostgreSQL 的 FOR UPDATE SKIP LOCKED，部分唯一索引限制同一会话只有一个待领取或运行中的合并任务。部署与回滚见[实施记录](../../../../../docs/file/upload/changes/0014-worker.md)。

VirtualDirectories 与 DirectorySources 迁移依赖 PostgreSQL 15 及以上的 NULLS NOT DISTINCT。见[部署与回退](../../../../../docs/file/organization/changes/0006-directories.md)。[目录仓储](Repositories/Directories/EfCoreDirectoryRepository.cs) 在事务内保护结构变更。[来源仓储](Repositories/Directories/EfCoreFileDirectoryRepository.cs) 按文件串行增删，一次变更实际改变时返回 true，须在事务性工作单元内调用。

FileTags 迁移增加 Tags、TagValues、FileTags。沿用 PostgreSQL 15 及以上版本，见[部署与回退](../../../../../docs/file/organization/changes/0007-tags.md)。[标签仓储](Repositories/Tags/EfCoreTagRepository.cs) 按一级标签保护关联写入与启停、删除，须在事务性工作单元内调用。

ArchiveRules、ArchiveSources 迁移增加目录配置、异常、维护关系、来源路径、游标索引及 PostgreSQL 写入过程，详见[部署与回退](../../../../../docs/file/organization/changes/0008-archive.md)。[归档仓储](Repositories/Archives/EfCoreArchiveRepository.cs) 的 ApplyAsync 只能在非事务性工作单元中调用，传入同一任务读取的计划。过程按文件提交，不能在外层包装长事务。

TagMerge、TaskControl、BatchFiles 迁移增加合并占用、任务时间、请求及失败项，并扩展归档函数中的目录删除状态保护。见[部署与回退](../../../../../docs/file/organization/changes/0009-merge-batch.md)。[合并仓储](Repositories/Tags/EfCoreTagRepository.cs) 在任务短事务内锁定候选文件，读取最新关联后去重。没有候选时返回 null，若等待锁时整页关联被移除则返回空数组，继续处理其他页。

StorageLocations 为 StorageInstances 增加名称和唯一物理位置，保留原有种子及其配置键。StorageCredentials 新增可空的 ProtectedCredentials 密文列。[实例仓储](Repositories/Storage/EfCoreStorageRepository.cs) 以共享行锁协调新会话与配置切换。实际写入使用独立非事务工作单元及 PostgreSQL 会话级锁，需直连或会话级连接池，禁止事务级连接池。读写矩阵见[上传设计](../../../../../docs/file/upload/design.md)。

BlobThumbnails 迁移只新增图片衍生表，主键同时引用 Blobs.Id。两档 PNG 在 Worker 完成任务前为空。Blob 清理时级联删除。见[预览变更](../../../../../docs/file/explorer/changes/0007-preview.md)。

[评审修复](../../../../../docs/file/organization/changes/0012-review.md) 新增 DeferBlockedArchive 和 CleanupInventory 迁移。前者为重算受阻的文件保留原来源、记录异常并安排单独重试。后者新增 StorageInstances.InventoryCursor 和 Directories.ManuallyConfigured。旧库已解除维护的自动目录保守标记为人工配置。任务 TargetId 映射到 FileId 原列。先停止旧写入者、备份库和存储，按顺序升级迁移再启动 API 与 Worker。回滚需停写，配套恢复数据库和存储，单独降级会遗失标记和扫描进度。

[VersionGrants](Migrations/20261226135419_VersionGrants.cs) 为指定版本许可新增独立表。依赖 PostgreSQL 15 及以上的 NULLS NOT DISTINCT，防止空组织的全局许可重复。无文件级权限回填。先停写、备份并执行 File 迁移，再按[指定版本许可](../../../../../docs/file/authorization/version-grants.md)部署。回退关闭新增入口，保留许可和审计。向下迁移会删除该表。

[WholeFileGrants](Migrations/20261226143539_WholeFileGrants.cs) 将历史行限定为 fixed，index 用途映射为 index，其余为 user。新行显式记录主体种类与版本范围。整件许可的 VersionId 为空，部分唯一索引按主体、角色、授权组织、文件、版本范围、版本和用途对有效记录去重。沿用单租户隔离库。先停写、备份并隔离旧节点，完成迁移再启用。存在整件或服务历史时禁止降级，停用入口并保留数据，必要时用配套备份恢复。

[ScopedTagValues](Migrations/20261227102447_ScopedTagValues.cs) 为分类值增加可空 ScopeId。PostgreSQL 15 以上按分类、范围和区分大小写的值联合判重，空范围同样判重。当前限[隔离验证](../../../../../docs/file/recognition/changes/0004-scoped-tags.md)。新旧写入者使用不同冲突目标，禁止混跑。降级前停写并备份，存在范围值时拒绝降级。

TagRecognitionProfiles 迁移新增[标签识别定义](Configurations/Recognition/TagRecognitionProfileConfiguration.cs)。主键 TagId 同时引用 Tags，限制级联删除。Revision 作为并发标记，定义按整体保存为 JSONB。无旧标签回填。本次仅在隔离库验证。未部署时不要开启定义管理。回退时应先停写、备份并保留定义，向下迁移将删除定义表。

[LegacyTagSources](Migrations/20261227110000_LegacyTagSources.cs) 在单个 File 迁移事务中锁定关联写入并扫描存量标签。需预留新表、索引与 WAL 空间。配套版本以事务内的人工编辑标记和操作主体支持全量编辑与已授权的批量移除。存在受保护源标签时禁止合并。独立 SQL 表不改变 EF 实体快照。先停写并排空仍有源关联的合并，再停止旧节点及 Worker 并备份。仅在批准的隔离环境运行迁移。遇到此类合并时整个迁移事务拒绝，在原版本完成合并、重新停写备份后再执行。禁止回退删除历史来源，恢复策略见[来源变更](../../../../../docs/file/recognition/changes/0003-legacy-sources.md)。

[SchemeDrafts](Migrations/20261227145142_SchemeDrafts.cs) 迁移仅在隔离库验证。新增方案草稿表，稳定 SchemeId 唯一，ScopeId 可空，Revision 为正数并参与并发检查。Scheme 整体写为 JSONB。不保存预览样本和提取值。回退前停写并备份，向下迁移会删除草稿表。

[SchemeVersions](Migrations/20261227152746_SchemeVersions.cs) 仅用于隔离库。SchemeDrafts 增加 CurrentRevision 与 SelectionRevision，旧草稿初始无当前版本，选择修订为 0。SchemeVersions 用方案 ID 和草稿修订联合判重，当前指针受同方案复合外键约束。SchemeTrials 独立保存合成试运行与到期时间，版本和试运行分别冻结规则和定义。向下迁移将删除版本、指针和全部试运行材料，须停写备份并保留历史，未执行共享库迁移。
