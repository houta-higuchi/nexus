# Nexus.Iam.Domain.Tests

## 领域测试

验证登录失败计数、密码边界及统一会话过期时刻。修改领域规则时先补充边界输入。测试无需 Web 宿主或数据库。

[应用相等性](Applications/BusinessApplicationTests.cs) 和 [会话状态更新](Sessions/SessionLifetimeTests.cs) 覆盖 IAM 专用实体的兼容行为。[错误资源测试](Errors/AdminMessagesTests.cs) 从测试模块解析服务，核对管理端错误码与中文文案。

## 装配和验证

模块入口为 [NexusIamDomainTestsModule](NexusIamDomainTestsModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/test/Nexus.Iam.Domain.Tests/Nexus.Iam.Domain.Tests.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~LoginPolicyTests
```
