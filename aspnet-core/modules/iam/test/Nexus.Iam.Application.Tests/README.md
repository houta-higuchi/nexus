# Nexus.Iam.Application.Tests

## 应用层测试

检查权限组合、服务契约、业务应用的只读输出和登录失败时的标识保护。每个远程接口都需要一个可被 ABP 拦截的实现。容器解析和真实端点测试见 [IntegrationTests](../Nexus.Iam.IntegrationTests/README.md)。

## 装配和验证

模块入口为 [NexusIamApplicationTestsModule](NexusIamApplicationTestsModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/test/Nexus.Iam.Application.Tests/Nexus.Iam.Application.Tests.csproj
dotnet test modules/iam/test/Nexus.Iam.Application.Tests
```
