# Nexus.Observability.Tests

在 `aspnet-core/` 执行 `dotnet test framework/test/Nexus.Observability.Tests`。使用本机动态回环端口，不需要配置中心和外部监测服务。PostgreSQL 用例还需要 Docker 与 `postgres:16-alpine`。只运行这些用例时追加 `--filter FullyQualifiedName~PostgreSql`。

- Unit Test 从公开注册入口读取启动选项，覆盖非法配置、快照与优先级。配置中心如何把快照插入配置链由已有 Nacos 测试覆盖。
- Integration Test 在隔离接收端校验实际 OTLP 请求、服务身份、跨信号关联与敏感数据。后端入库和面板查询由平台集成测试覆盖。
- Static Analysis 通过 [架构测试](../../../test/Nexus.Architecture.Tests/README.md)验证依赖边界及负例。

[PostgreSQL 测试](PostgreSql/)使用隔离的临时表和两组回环接收端。核对命令数、采样、独立耗时分布、失败回滚及 SQL 脱敏，参见[字段说明](../../src/Nexus.Observability/PostgreSql/README.md)。
