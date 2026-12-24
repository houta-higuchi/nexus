Status: ready-for-agent
Blocked by: 02

# 11 遥测故障降级与自监测

## 交付内容

当接收端不可达、响应慢或持续拒绝时，业务仍能运行。运维人员可在本地识别遥测积压、失败与丢弃，并判断恢复时间。

[规格](../spec.md)用户故事 22、35、36、37。对应[验收标准](../../../docs/framework/observability/acceptance.md) A07、A09。

## 验收条件

- [x] Integration Test　启动时使用合法但不可达的端点，业务仍能完成原请求。让接收端悬停，验证请求可在释放接收端之前完成。
- [x] Integration Test　固定负载下持续制造过载。验证导出超时、重试、队列容量和退出等待有界，出现可观察的丢弃诊断，内存不持续无界增长。
- [x] Integration Test　隔离接收端恢复后可查到新样本。监测自身的导出请求和失败日志不会递归生成待导出的调用链或错误风暴。
- [x] Integration Test　平台完全不可用时仍能从本地诊断识别失败，原审计持久化不受遥测丢弃影响。

## Comments

### 2026-12-24 遥测故障和恢复

基线 `a766a6e`，按[实施记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)执行。使用 .NET SDK 10.0.107、OpenTelemetry 1.22.0、动态回环端口，测试指标周期 1 秒。在 `aspnet-core/` 设置 `DOTNET_PROCESSOR_COUNT=1`，命令追加 `-m:1`，还原时用 `-p:NuGetAudit=false` 跳过外部漏洞审计。

- Integration Test　19:51～19:52（上海时间）执行 `dotnet test framework/test/Nexus.Observability.Tests --no-restore --filter 'FullyQualifiedName!~PostgreSqlTests' --logger 'console;verbosity=detailed'`，35/35 通过，含[故障测试](../../../aspnet-core/framework/test/Nexus.Observability.Tests/Export/ResilienceTests.cs) 4 项。不可达端点启动和首批导出失败后都返回原 `ok`。接收端持续悬停，第二个业务请求在首批超时前完成。
- Integration Test　悬停期间五轮各 8,192 个操作和同量日志，追踪和日志队列各轮均为 2,048 条。强制回收后托管堆依次为 15,193,104、15,193,120、13,546,944、13,547,120、15,163,776 字节。三类信号均出现超时，追踪发起两次传输，过载至退出共 6.58 秒，停机及释放占 3.53 秒。合计丢弃 40,962 个 Span（含两次请求）及 40,960 条样例日志，追踪待发量归零。
- Integration Test　分别持续返回 HTTP 503 和 gRPC 状态 14，至少三个指标失败周期内只收到一次追踪发送，无追踪头。恢复后各收到新操作及日志各一条，核对[本地限频诊断和四个指标](../../../aspnet-core/framework/src/Nexus.Observability/README.md#导出故障和恢复)。默认不重试失败批次，未启用 SDK 实验性重试或磁盘暂存。
- Integration Test　19:50 执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~AuditTelemetryTests`，1/1 通过。隔离的 PostgreSQL 16 和不可达的 gRPC 地址下，认证中心和 IAM API 都能从标准错误流看到失败和丢弃。真实登录后触发 403，另一 API 实例根据响应关联 ID [查到唯一的拒绝审计](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Auditing/AuditTelemetryTests.cs)。
- Build Verification、Static Analysis　两个测试工程及依赖构建通过。核对 49 个项目引用无环、Framework 生产项目边界和业务模块无采集依赖，检查相对链接与 `git diff --check`。本单按固定负载测量托管堆和限时退出。监测平台、Webhook、全量回归与多轮性能对照由 16、18 验收。
