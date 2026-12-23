# Nexus.AspNetCore.Tests

在 aspnet-core 执行 `dotnet test framework/test/Nexus.AspNetCore.Tests -m:1`。使用 [NexusAspNetCoreTestsModule](NexusAspNetCoreTestsModule.cs) 启动普通宿主，通过 TestServer 请求健康端点、开发环境文档与测试路由。无需外部数据库。测试通过 [TestEnvironment](../Nexus.Integration.TestBase/README.md) 管理宿主生命周期。
