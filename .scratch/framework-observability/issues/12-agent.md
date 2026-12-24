Status: ready-for-agent
Blocked by: 01, 02, 04

# 12 AI Agent 模拟执行与监测

## 交付内容

用 .NET 合成知识问答串起 HTTP、检索、模型、Agent 和工具调用，在真实 SigNoz 回查 GenAI 属性、用量与循环分布。记录语义版本、可复用测试负载及其他语言的接入约定。

[规格](../spec.md)用户故事 20、28、39、40、41、42、43、44、45。对应[验收标准](../../../docs/framework/observability/acceptance.md) A06、A10。

## 验收条件

- [x] Unit Test　三轮执行中首轮并行两个工具，第二轮重试模型一次，末轮回答。断言一次执行、三轮、四次模型尝试、一次重试及两次工具调用。
- [x] Integration Test　分别触发正常、失败、取消和循环超限。每次结束只向 nexus.ai.agent.iterations 写一次实际轮数。子 Agent 独立计数且父子操作正确。
- [x] Integration Test　在平台回查检索阶段、候选数、模型版本、首 Token 耗时、已知输入输出和缓存 Token，按测试单价核对成本。缺失用量标为未知，追踪采样不改变独立用量统计。
- [x] Integration Test　合成工具的受信 HTTP 调用与 Agent 共用追踪。应用出口和平台查询均不含问题、提示词、文档、向量、回答或工具载荷标记。测试不调用真实模型。

## Comments

### 2026-12-24 · 合成知识问答

- 按[实施记录](../../../docs/framework/observability/changes/0004-implementation.md)新增[可发布测试负载](../../../aspnet-core/framework/test/Nexus.Agent.TestBase/README.md)、[执行和 OTLP 出口验证](../../../aspnet-core/framework/test/Nexus.Agent.Tests/README.md)及[平台回查](../../../aspnet-core/observability/test_agent.py)。固定 OpenTelemetry GenAI v0.1.0 开发版字段。进程内 TestServer 的专用 HTTP 调用经过受信源校验，不访问外部模型，不涉及真实 TLS 链路。
- .NET 10.0.107、OpenTelemetry .NET 1.22.0。单元测试要求两个工具均到达后才能继续，三轮中各有 1、2、1 次模型尝试。集成测试覆盖正常、失败、取消、超限及独立子执行，轮数为 3、1、1、2 和父 3 子 1，各执行只上报一个直方图样本。原始出站数据无敏感标记。全部缺失用量时仅记录四次未知。
- Build Verification 使用 `dotnet publish framework/test/Nexus.Agent.TestBase -m:1 --no-restore -c Release`。DLL SHA-256 为 `67e8a7333964768c61e688dc1f5aecf3523648c8d3bf4426839d1c10fbc45690`。9 项 .NET 自动化测试通过。架构检查基线 1d57dd1 中 148/149 项通过，唯一失败为工单 09 的 Nexus.Redis.Tests 模块声明，已反馈集成负责人，本单未修改 Redis。
- Integration Test 分段运行。通过 signoz.py 在独立 Docker 项目上启动 SigNoz v0.128.0、ClickHouse/Keeper 25.5.6、PostgreSQL 16 Alpine，挂载校验后的官方 Collector v0.144.5。同步迁移约 13 分钟，超过默认启动等待时间，保留同一项目继续迁移，异步迁移期间先启 Core，迁移退出 0 后启动 Collector。按集成安排保留临时工作区供后续工单分时使用，未重跑从零建栈和自动销毁的单命令入口。
- 2026-12-24 19:11～19:15（UTC+8）首次回查 `nexus-agent-cef4f2faae`。受资源压力影响，Collector 19:11:57 和 19:12:08 两次写入追踪超时并重试。TraceId `c7605f87e3c3f3b24a29fbfa0ac478a0` 在 v5 原始行及平台 SQL 均为 48 行、16 个不同 SpanId。全采样服务各用量、轮数和尝试样本均有两条相同观测，零采样各一条，两组日志各一条。计数复验和重发处理见[测试说明](../../../aspnet-core/framework/test/Nexus.Agent.Tests/README.md#接收端重发与计数)。
- 再调用 `AgentPlatform().verify(api, stack.http, dll)` 完整重放同一发布物。查询窗口 1798110918768～1798111024631 ms，`nexus-agent-cda6a66a20` 和同名带 `-unsampled` 后缀服务各发一次。全采样 16 行对应 16 个唯一 Span，零采样无追踪，各一条日志。回查两次用量、直方图计数和模型尝试分别 6、2、2 行，均无物理重复。两个服务各一笔 3 轮观测，桶上界 2、3、+Inf 的累计值依次为 0、1、1，输入 360（含缓存读 60）、输出 90、未知尝试 1 次。确认检索 5 个候选、版本 nexus-chat-v1、首 Token 耗时及两次工具 HTTP 父子关系，结果无敏感标记。平台价格 API 回读每百万未缓存输入、输出、缓存读 2、8、0.5 美元，按三次已知用量模型 Span 估算 0.00135 美元，未知尝试不作零成本结算。
