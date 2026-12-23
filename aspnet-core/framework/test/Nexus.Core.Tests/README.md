# Nexus.Core.Tests

[BrowserInfoTests](Browsers/BrowserInfoTests.cs) 通过 [Nexus.Core](../../src/Nexus.Core/README.md) 的公开方法验证混合标记、大小写、空值与未知浏览器。独立运行无需宿主、ABP 或 Docker。

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.Core.Tests`。消费方的会话和审计显示由 [IAM 集成测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md) 验证。
