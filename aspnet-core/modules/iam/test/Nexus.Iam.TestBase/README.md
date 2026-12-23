# Nexus.Iam.TestBase

## 共享测试装配

[ModuleFixture](Fixtures/ModuleFixture.cs) 初始化指定的 ABP 测试模块，提供独立服务作用域，在测试结束时关闭模块。由测试项目指定需要的业务依赖和配置。测试基类库通过引用它的测试项目验证。

## 装配和验证

模块入口为 [NexusIamTestBaseModule](NexusIamTestBaseModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/test/Nexus.Iam.TestBase/Nexus.Iam.TestBase.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~PersistenceTests
```
