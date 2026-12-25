# Nexus.File.Domain.Shared

[共享模块](NexusFileDomainSharedModule.cs)承载 File 枚举、错误码和常量，供 Domain 与 Application.Contracts 使用。

[消息资源](Localization/FileMessages.resx) 以完整业务错误码为键，经 Nexus.Domain.Shared 注册。新增错误码时同步维护中文消息。
