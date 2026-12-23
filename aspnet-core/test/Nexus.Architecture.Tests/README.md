# Nexus.Architecture.Tests

在 aspnet-core 下运行 `dotnet test test/Nexus.Architecture.Tests`。只需 .NET SDK 与工作树源码。测试通过项目通配引用构建和检查生产程序集，无需启动应用、数据库或容器。

[解决方案检查](Solution/ArchitectureTests.cs) 自动发现业务、框架、网关、宿主及测试工程，比较源码、项目引用和模块装配。[原有正反例](Rules/StructureRuleTests.cs)、[依赖方向](Rules/DependencyRuleTests.cs) 和[发布边界](Rules/PublicationRuleTests.cs) 可按测试类名筛选。新增职责时同步补齐正反例和[依赖说明](../../docs/framework/dependency-graph.md)。

静态检查覆盖显式服务声明与控制器接口，约定发布须由具体实现直接声明。[错误码规则](Rules/ErrorCodeRuleTests.cs) 检查生产程序集公开的 *ErrorCodes 常量是否符合命名要求且全局唯一。实际路由、权限和响应由消费方在运行时验证，见[约定发布](../../framework/test/Nexus.HttpApi.Tests/README.md)和 [IAM 专项](../../modules/iam/test/Nexus.Iam.IntegrationTests/Architecture/ArchitectureTests.cs)。规则范围和例外见[测试说明](../../docs/testing.md)。
