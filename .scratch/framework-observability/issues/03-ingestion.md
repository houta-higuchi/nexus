Status: ready-for-agent
Blocked by: 01

# 03 采集端安全与横向扩容

## 交付内容

部署人员通过统一写入地址扩展到两个 Collector，在生产配置中验证服务身份并隔离环境。交付单机向多采集实例和存储分片演进及回退指南。

[规格](../spec.md)用户故事 29、33、34。对应[验收标准](../../../docs/framework/observability/acceptance.md) A08。

## 验收条件

- [x] Integration Test　使用隔离证书和测试身份，受信服务经 TLS 成功写入。无身份、无效身份和仅获测试环境授权的请求均无法写入生产模拟环境。
- [x] Integration Test　向统一入口发送可识别的固定负载，确认两个 Collector 均实际接收数据。按同一时间窗回查，计数总量一致且日志和追踪无重复或遗漏。
- [x] Integration Test　缩回单 Collector 后以原入口发送新样本，仍可查到新数据，无需改变应用发布物。
- [x] Static Analysis　检查生产配置未暴露可绕过鉴权的写入端口或存储端口，凭据外部注入。扩容说明区分分片、副本与尚待验证的 Core 多副本行为。

## Comments

### 2026-12-24 · 生产模拟与回退

- [部署与操作](../../../aspnet-core/observability/ingestion.md)和[自动验证](../../../aspnet-core/observability/test_ingestion.py)依据[实施记录](../../../docs/framework/observability/changes/0004-implementation.md)。Static Analysis 与 Build Verification 使用 Docker Compose v2.4.1、Python 3.9.6，执行 `python3 -m unittest test_compose test_ingestion.Ingestion.test_exposure test_ingestion.Ingestion.test_client_loopback`，三项通过。组合只发布回环管理界面及统一入口，外部提供凭据和证书，客户端代理仅监听应用网络命名空间的回环端口。
- Integration Test 复用工单 12 的测试平台内部网络、SigNoz v0.128.0、独立 PostgreSQL 16 Alpine 和 ClickHouse/Keeper 25.5.6。额外建立隔离 Compose 项目，执行 `Ingestion().exercise(platform, admin)`。用 HAProxy 3.2.29 和只读挂载的官方 Collector v0.144.5 Linux amd64 二进制。未重建共享平台，未执行从零初始化的单命令测试及默认 Collector 镜像验证。授权边界沿用 [01 的说明](../../../aspnet-core/observability/README.md#版本与授权边界)。
- 20:04（UTC+8）使用 OpenSSL 3.6.3 临时 CA 签发证书。HTTP 和 gRPC 的双向 TLS 均接受生产服务，拒绝匿名、受生产 CA 签发但仅限服务端用途和测试 CA 签发的客户端。gRPC 验证至 TLS 与 h2 协商，真实三信号负载使用 OTLP/HTTP。每轮首条日志经独立应用侧回环代理。混入测试环境样本、未登记日志正文及资源、属性和指标标签标记，平台回查均未出现。
- 双实例 `nexus-ingress-2862dcaeb5`，查询窗 1798113781957～1798113871957 ms，8 组各含日志、Span 和增量为 1 的计数点。按平台 v5 原始行逐条核对，8 个 TraceId 的日志与追踪各 8 条，无遗漏、重复。实例 `131a1c6bc260` 和 `0d2c0949b26f` 各 4 条日志。通过同一接口的 SQL 查询逐实例核对 8 个 Delta 原始点，合计 8。缩至单实例后沿用同一地址、客户端和证书，`nexus-ingress-b40a1a8eb1`，查询窗 1798113789276～1798113879276 ms，剩余实例 `0d2c0949b26f` 的日志、追踪和计数各 2。清理该入口项目后再次回查，数目和 ID 仍一致。
- 首轮常规指标查询未显示 Delta 点，改用平台 SQL 接口核对原始行，未按点去重。正文防护测试曾检出未登记日志，增加模板过滤后通过。采集端三类导出超时设置为 60 秒。本次固定负载未观察到重行，故障重试仍可能重复。未验证跨主机存储集群、Core 多副本或生产授权。
