# Nexus.Integration.TestBase.Tests

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.Integration.TestBase.Tests`。真实容器隔离检查需要 Docker 和 [集成测试支持库](../Nexus.Integration.TestBase/README.md) 指定的镜像。宿主生命周期检查使用 TestServer，不要求开发证书。

业务迁移、登录和授权回归见 [IAM 集成测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。
