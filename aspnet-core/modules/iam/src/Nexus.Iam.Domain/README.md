# Nexus.Iam.Domain

## 领域规则与仓储接口

[BusinessApplication](Applications/BusinessApplication.cs) 与 [UnifiedSession](Sessions/UnifiedSession.cs) 表达应用和统一会话。[AdministratorGuard](Users/AdministratorGuard.cs) 在同一事务中检查最后管理员，[LoginAttempts](Authentication/LoginAttempts.cs) 和 [PasswordPolicy](Authentication/PasswordPolicy.cs) 处理账号保护。仓储接口约束查询和加锁语义，由 [EF 层](../Nexus.Iam.EntityFrameworkCore/README.md) 实现。

## 领域规则

[LoginManager](Authentication/LoginManager.cs) 使用 LoginAttempts 和 [ApplicationAccess](Authorization/ApplicationAccess.cs) 判定登录资格，执行强制改密和失败锁定。[SessionManager](Sessions/SessionManager.cs) 维护会话创建、过期、活动及撤销规则。[ClientAccessManager](Applications/ClientAccessManager.cs) 校验已登记客户端与应用的关系。

[UserAccountManager](Users/UserAccountManager.cs) 维护用户状态、唯一性和凭证规则。[RoleManager](Roles/RoleManager.cs) 负责角色授权变更与系统角色保护。[ApplicationManager](Registration/ApplicationManager.cs) 负责业务应用和客户端注册约束。领域服务在调用方的工作单元内执行，返回领域结果。调用者授权、审计写入及 DTO 映射由应用服务负责。

## 装配和验证

模块入口为 [NexusIamDomainModule](NexusIamDomainModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Domain/Nexus.Iam.Domain.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~SessionLifetimeTests
```
