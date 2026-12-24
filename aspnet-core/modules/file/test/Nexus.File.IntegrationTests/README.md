# Nexus.File.IntegrationTests

用隔离 PostgreSQL 测试 File 迁移与宿主、普通上传、并发重复内容和归档提交故障。需本机 Docker，执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests`。

[续传测试](Uploads/ResumableTests.cs) 还需可绑定随机端口的本机回环地址，以及至少 3 GiB 可用临时空间。Kestrel 实传样本分别为 129 MiB 普通上传和 1 GiB 分片上传。

[恢复测试](Uploads/ResumableTests.cs) 使用 Kestrel、隔离 PostgreSQL 和临时磁盘。四种故障组合在合并结果登记或归档事务提交时通过延迟触发器模拟临时数据库错误。重启 API 之前移除故障和分片临时文件，测试只靠完整对象重试提交。另测映射在完成会话移除后独立找回，以及取消和过期终态在分片移除后仍生效。

[版本与下载](Files/VersionTests.cs) 使用隔离 PostgreSQL、临时磁盘与测试宿主。通过测试 HTTP 处理器提供认证中心公开会话响应，检查请求身份隔离和应用拒绝。覆盖两种入口追加、并发版本冲突与修正、恢复、版本归属、强 ETag 续传和范围响应。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~VersionTests`。

[Worker 测试](Tasks/WorkerTests.cs) 通过隔离数据库和多宿主验证领取、续租、接管、游标恢复、失租回滚、分类重试、七组并发和实例配置隔离。使用受控处理器占满各组，覆盖续租周期和重启。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~WorkerTests`。分片异步完成见[续传测试](Uploads/ResumableTests.cs)。

[目录测试](Directories/DirectoryTests.cs) 共用[文件 API 测试宿主](Fixtures/FileApiTestBase.cs)。覆盖目录、上传目标、分页、剪切、复制、并发来源、非空删除及 Worker 分批处理。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~DirectoryTests`。

[标签测试](Tags/TagTests.cs) 验证 PostgreSQL 关联约束、并发同值、两种上传、元数据修正、生命周期、文件标签修订、归档登记和副本。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~TagTests`。

[归档测试](Archives/ArchiveTests.cs) 覆盖规则管理、双修订号、真实 Worker、异常、启停与维护关系。在隔离 PostgreSQL 以触发器记录事务并在移除来源后注入可重试错误。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~ArchiveTests`。

[合并与批量任务](Tasks/MergeBatchTests.cs) 使用隔离 PostgreSQL、API 和 Worker 验证冲突清单、并发修订、重算、任务过滤、暂停恢复、重试及取消。用数据库行锁控制处理位置，不依赖固定延时。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~MergeBatchTests`。
