# Nexus.TestBase.Tests

[测试模块](NexusTestBaseTestsModule.cs) 使用真实 ABP 生命周期与异步作用域资源。[ModuleFixtureTests](Fixtures/ModuleFixtureTests.cs) 从回调入口验证清理与隔离。

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.TestBase.Tests`。无需数据库、Web 宿主或 Docker。配置与时钟用法见[组件说明](../Nexus.TestBase/README.md)。
