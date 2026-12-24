# Nexus.File.IntegrationTests

用隔离 PostgreSQL 测试 File 迁移与宿主、普通上传、并发重复内容和归档提交故障。需本机 Docker，执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests`。

[续传测试](Uploads/ResumableTests.cs) 还需可绑定随机端口的本机回环地址，以及至少 3 GiB 可用临时空间。Kestrel 实传样本分别为 129 MiB 普通上传和 1 GiB 分片上传。
