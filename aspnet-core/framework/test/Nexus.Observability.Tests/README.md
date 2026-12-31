# Nexus.Observability.Tests

在 `aspnet-core/` 执行 `dotnet test framework/test/Nexus.Observability.Tests`。使用本机动态回环端口，不需要配置中心和外部监测服务。PostgreSQL 用例还需要 Docker 与 `postgres:16-alpine`。只运行这些用例时追加 `--filter FullyQualifiedName~PostgreSql`。

- Unit Test 从公开注册入口读取启动选项，覆盖非法配置、快照与优先级。配置中心如何把快照插入配置链由已有 Nacos 测试覆盖。
- Integration Test 在隔离接收端校验实际 OTLP 请求、服务身份、跨信号关联与敏感数据。[进程指标测试](Export/RuntimeTests.cs)在回环接收端分别等到两个服务的 CPU、内存、GC 堆、GC 回收次数和线程池指标后，核对实例身份及数值。后端入库和面板查询由平台集成测试覆盖。
- Static Analysis 通过 [架构测试](../../../test/Nexus.Architecture.Tests/README.md)验证依赖边界及负例。

[PostgreSQL 测试](PostgreSql/)使用隔离的临时表和两组回环接收端。核对命令数、采样、独立耗时分布、失败回滚及 SQL 脱敏，参见[字段说明](../../src/Nexus.Observability/PostgreSql/README.md)。

## 出口故障

从 `aspnet-core/` 运行 `dotnet test framework/test/Nexus.Observability.Tests -m:1 --filter FullyQualifiedName~ResilienceTests`。使用 Kestrel 业务宿主、真实 SDK 与回环 OTLP 接收端，不依赖外部平台。

- 绑定但不监听的本机端口验证启动与正常业务响应。接收端悬停时，后续请求须在首批遥测失败前返回。
- 每轮产生 8,192 个操作和 8,192 条日志，共五轮。核对每轮信号积压、丢弃和强制回收后托管内存的极差，16 MiB 是该隔离用例的回归限值。停机计时包含释放宿主。性能对照和进程资源的长时间验证见[总体验收 A07](../../../../docs/framework/observability/acceptance.md)。
- HTTP 返回 503、gRPC 返回状态 14，连续拒绝至少三个指标周期。核对无追踪头、单批拒绝没有重放、标准错误流限频、恢复后新样本与[自监测指标](../../src/Nexus.Observability/README.md#导出故障和恢复)。
- [IAM 审计用例](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Auditing/AuditTelemetryTests.cs)需 Docker。执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~AuditTelemetryTests`，在断开的出口下真实登录，从另一 IAM API 实例按原响应关联 ID 查询被拒绝的操作。
