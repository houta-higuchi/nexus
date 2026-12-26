# Nexus.Iam.Domain.Shared

## 共享定义

错误码位于 `Nexus.Iam.Errors`，其字符串前缀仍为 `Nexus.Iam:`。[模块入口](NexusIamDomainSharedModule.cs) 按程序集名和 `Localization.AdminMessages` 注册 [ErrorMessages](../../../../framework/src/Nexus.Domain.Shared/README.md)。中文默认资源覆盖带正文的错误，InvalidRequest 和 Missing 由 [管理过滤器](../Nexus.Iam.HttpApi/Filters/AdminFilter.cs) 返回空响应。

[通用错误](Errors/IamErrorCodes.cs)、[用户错误](Errors/UserErrorCodes.cs)、[角色错误](Errors/RoleErrorCodes.cs)、[组织错误](Errors/OrganizationErrorCodes.cs) 和 [注册错误](Errors/RegistrationErrorCodes.cs) 使用稳定字符串。[中文资源](Localization/AdminMessages.resx) 以原错误码为键。

[清单错误](Errors/ManifestErrorCodes.cs) 由发布协议返回机器可读错误码和关联 ID。

[角色名长度](Roles/Constants/RoleLimits.cs) 由角色创建输入和领域服务共享，按去除首尾空白后的名称校验。

[密码长度](Authentication/Constants/PasswordLimits.cs) 用于领域密码策略、用户操作和登录宿主的长度检查。[LoginOutcome](Authentication/Enums/LoginOutcome.cs) 表示认证结果。[UserResult](Users/Enums/UserResult.cs) 由账号、角色、注册领域操作和个人资料契约共享，应用层按业务转换为错误码。Domain 和 Application.Contracts 均可引用本程序集。

[ApplicationGrants](Authorization/Constants/ApplicationGrants.cs) 提供可分配的功能标识和应用访问权后缀 `.Access`。领域规则、数据库查询和权限契约共享这些标识。ABP 权限清单位于 [Application.Contracts](../Nexus.Iam.Application.Contracts/Permissions/IamPermissions.cs)。

## 装配和验证

模块入口为 [NexusIamDomainSharedModule](NexusIamDomainSharedModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Domain.Shared/Nexus.Iam.Domain.Shared.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~ArchitectureTests
```
