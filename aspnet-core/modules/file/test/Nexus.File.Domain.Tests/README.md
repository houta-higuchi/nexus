# Nexus.File.Domain.Tests

领域模块独立装配与 UTC 时钟。在 aspnet-core 执行 `dotnet test modules/file/test/Nexus.File.Domain.Tests`。

[上传边界](Uploads/UploadSessionTests.cs) 仅构造长度与编号，验证普通上传和分片会话的 10 GiB 上限，不生成对应载荷。

[会话保留测试](Uploads/UploadSessionTests.cs) 显式传入可控 UTC 时间，覆盖空闲过期、取消终态、完成会话与独立请求结果的默认期限及配置覆盖。

[自动重试](Tasks/RetryTests.cs) 覆盖五个退避间隔、重试耗尽、业务冲突以及需客户端发起的上传完成。

[目录规则](Directories/DirectoryTests.cs) 验证同级及根级名称、同名文件和目录环。

[标签测试](Tags/TagTests.cs) 验证一级名称规范化、值的类型要求及含分隔符的子标签原值。

[归档测试](Archives/ArchiveTests.cs) 验证有序匹配、缺失、多值冲突、大小写和路径可逆转义。

[识别定义测试](Recognition/TagRecognitionProfileTests.cs)覆盖单值、多值、样例隔离、格式、子值创建、停用标签与过期修订。

[文件名条件](Recognition/FilenameConditionsTests.cs)覆盖必须、任意、优先排除、非回溯正则和限额。运行 `dotnet test modules/file/test/Nexus.File.Domain.Tests -m:1 --filter FullyQualifiedName~Filename`。
