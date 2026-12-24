# Nexus.Observability.Tests

在 `aspnet-core/` 执行 `dotnet test framework/test/Nexus.Observability.Tests`。使用本机动态回环端口，不需要配置中心和外部监测服务。

- Unit Test 从公开注册入口读取启动选项，覆盖非法配置、快照与优先级。配置中心如何把快照插入配置链由已有 Nacos 测试覆盖。
- Integration Test 在隔离接收端校验实际 OTLP 请求、服务身份、跨信号关联与敏感数据。后端入库和面板查询由平台集成测试覆盖。
- Static Analysis 通过 [架构测试](../../../test/Nexus.Architecture.Tests/README.md)验证依赖边界及负例。
