Status: ready-for-agent
Blocked by: 08, 09, 12

# 15 数据库、缓存及 AI 仪表盘

## 交付内容

为 PostgreSQL、Redis 和 AI 提供可重复导入或复用的三类视图。使用实际依赖和模拟 Agent 的已知输入验证每个视图展示的值与数据来源。

[规格](../spec.md)用户故事 10、11、38、39、40、41、42、43、44。对应[验收标准](../../../docs/framework/observability/acceptance.md) A04、A09、A10。

## 验收条件

- [x] Integration Test　回查慢 SQL 模板或安全降级后的操作类别、频率、耗时和故障。Redis 视图区分命令延迟、连接异常和可判定的命中情况。
- [x] Integration Test　按模型与 Agent 查询循环次数分布、尝试、重试、工具、首 Token 延迟、检索及用量。三轮样本未被四次模型尝试替代，子 Agent 可独立分析。
- [x] Integration Test　核对聚合用量与追踪估算成本各自的数据来源，缺失值不伪造为零。视图查询及展示不依赖敏感载荷。

## Comments

### 2026-12-24 · PostgreSQL、Redis 与 AI 面板

依据[变更记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)。基线 `cc3ab31`，合入 `88210d2`。交付[导入说明](../../../aspnet-core/observability/dependency-dashboards.md)、[面板定义](../../../aspnet-core/observability/dependency_dashboards.py)和[自动化回查](../../../aspnet-core/observability/test_dependency_dashboards.py)。仅增加测试侧回环转发，不改变业务代码、采集契约或生产依赖。

- Integration Test 分段验证，复用 12 的隔离 SigNoz v0.128.0、ClickHouse 25.5.6 和挂载的官方 Collector v0.144.5。首次查询发现 ClickHouse 要求 JOIN 子查询具名，修正后通过。压力下曾遇到单次查询超过十秒，增加限时重试。使用 `import_boards` 重复导入并断言回读内容一致，五个 `verify_*` 方法执行 2、3、8 张表的实际 SQL。验证覆盖平台 API，未重跑从空栈启动与销毁的单命令流程。
- PostgreSQL 16 Alpine 窗口 1798112151779～1798112345419 ms，运行标识 `d7128e2eb1b3466eacb85d57155680ec`。插入、慢查询和失败各一次。慢查询耗时超过一秒，模板为 `SELECT PG_SLEEP ( ? )`，指纹 64 位。失败降级为 SELECT、failure 和 data，不含 SQL 原文。另从 13 的 IAM 样本窗口 1798111866947～1798112052218 ms 回查到认证服务的 SELECT 等分组。
- Redis 7 Alpine 窗口 1798112208727～1798112400745 ms，运行标识 `e7ce4de412b9451e9ec3be3db25c499d`。票据测试九条命令，命中、未命中各一次。故障测试连接失败、恢复各一次，GET 超时、SMEMBERS 失败、SET 和 GET 成功各一次，无缓存读取计数。
- Agent 窗口 1798112374593～1798112397506 ms，`nexus-dash-3b437ac702` 及 `-unsampled`、`-unknown` 两组后缀。复用工单 12 同一发布物（SHA-256 `67e8a7333964768c61e688dc1f5aecf3523648c8d3bf4426839d1c10fbc45690`，GenAI v0.1.0）。父三轮子一轮。父累计桶 2、3、+Inf 为 0、1、1，尝试四次、重试一次、两工具各一次，首 Token 三笔、检索一笔共五个候选。父输入 360 含缓存读 60，输出 90，未知一次。按平台单价，返回版本 nexus-chat-v1 三笔已知追踪估算 0.00135 美元。零采样仍有相同用量且无追踪成本。缺失场景四笔未知，未返回零 Token 或零成本。面板结果无测试敏感标记。
- Build Verification 与 Integration Test　.NET SDK 10.0.107，`DOTNET_PROCESSOR_COUNT=1`，从 `aspnet-core/` 以 `dotnet test framework/test/Nexus.Observability.Tests -m:1 --filter FullyQualifiedName~Slow_and_failed_queries` 和 `dotnet test framework/test/Nexus.Redis.Tests -m:1 --filter 'FullyQualifiedName~Only_ticket|FullyQualifiedName~Connection_failure_command'` 构建并通过 1/1 与 2/2。三份 Python 脚本通过 `python3 -m py_compile`。合入 06、13 后启动的额外 .NET 整组回归为错开 17 重放主动终止，未计为通过，交由 18 联合回归。
