# Nexus.Iam.Domain.Shared

## 共享定义

错误码位于 `Nexus.Iam.Errors`，其字符串前缀仍为 `Nexus.Iam:`。资源查找使用本程序集的基础名称 `Nexus.Iam.Domain.Shared.Localization.AdminMessages`。

[IamErrorCodes](Errors/IamErrorCodes.cs) 和 [中文资源](Localization/AdminMessages.resx) 定义稳定的错误码与提示。[IamLimits](Constants/IamLimits.cs) 集中维护密码长度和分页限制。此程序集位于依赖图底部，Domain 与 Application.Contracts 均可引用。

## 装配和验证

模块入口为 [NexusIamDomainSharedModule](NexusIamDomainSharedModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Domain.Shared/Nexus.Iam.Domain.Shared.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~ArchitectureTests
```
