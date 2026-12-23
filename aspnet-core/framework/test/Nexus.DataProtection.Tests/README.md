# Nexus.DataProtection.Tests

在 aspnet-core 下验证[组件](../../src/Nexus.DataProtection/README.md)的启动校验、配置覆盖、敏感值保护和临时密钥隔离。第二条命令运行 [IAM 宿主兼容性测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/DataProtectionTests.cs)，在临时目录生成 PFX 与密钥环，验证旧登录 Cookie 和 BFF 票据。

```sh
dotnet test framework/test/Nexus.DataProtection.Tests -m:1
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~DataProtectionTests
```

这两组测试均无需 Docker、浏览器或生产证书。完整跨站会话验证见 [IAM 集成测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。
