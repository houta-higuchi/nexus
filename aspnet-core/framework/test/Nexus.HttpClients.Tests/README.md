# Nexus.HttpClients.Tests

在 aspnet-core 下运行 `dotnet test framework/test/Nexus.HttpClients.Tests -m:1`。独立测试通过 [Nexus.HttpClients](../../src/Nexus.HttpClients/README.md) 的公开注册入口创建命名客户端。无需网络、Docker 或 ABP 宿主。

会话与后台登出沿用 [IAM 集成测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。[AuthorizationTests](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Authentication/AuthorizationTests.cs) 在收到通知时再次请求会话，确认会话已失效。模拟网关返回 503 后再验证登出响应和刷新授权已撤销。
