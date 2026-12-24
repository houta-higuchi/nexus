# Nexus.File.Domain.Tests

领域模块独立装配与 UTC 时钟。在 aspnet-core 执行 `dotnet test modules/file/test/Nexus.File.Domain.Tests`。

[上传边界](Uploads/UploadSessionTests.cs) 仅构造长度与编号，验证普通上传和分片会话的 10 GiB 上限，不生成对应载荷。
