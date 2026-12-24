# Nexus.File.IntegrationTests

用隔离 PostgreSQL 测试 File 迁移与宿主、普通上传、并发重复内容和归档提交故障。需本机 Docker，执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests`。

[续传测试](Uploads/ResumableTests.cs) 还需可绑定随机端口的本机回环地址，以及至少 3 GiB 可用临时空间。Kestrel 实传样本分别为 129 MiB 普通上传和 1 GiB 分片上传。

[恢复测试](Uploads/ResumableTests.cs) 使用 Kestrel、隔离 PostgreSQL 和临时磁盘。四种故障组合在合并结果登记或归档事务提交时通过延迟触发器模拟临时数据库错误。重启 API 之前移除故障和分片临时文件，测试只靠完整对象重试提交。另测映射在完成会话移除后独立找回，以及取消和过期终态在分片移除后仍生效。
