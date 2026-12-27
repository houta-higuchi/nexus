# Nexus.File.Domain

[领域模块](NexusFileDomainModule.cs)维护文件、版本与存储规则，定义仓储和存储接口。依赖共享层，业务时间使用 UTC。

[标签识别定义](Recognition/Entities/TagRecognitionProfile.cs)与[语义及限制](Recognition/ValueObjects/TagRecognitionDefinition.cs)保持一级标签绑定和独立修订。未配置时没有记录。定义不改变现有上传或归档行为。
