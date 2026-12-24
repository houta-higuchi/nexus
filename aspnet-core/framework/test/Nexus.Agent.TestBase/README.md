# 合成知识问答负载

仅供隔离验收使用。[自动化测试](../Nexus.Agent.Tests/README.md)验证执行次数与导出行为。

## 跨语言约定

固定 [OpenTelemetry GenAI v0.1.0](https://github.com/open-telemetry/semantic-conventions-genai/tree/v0.1.0/docs/gen-ai) 的开发版字段。其他语言以标准 OTLP 发送，`service.namespace=nexus`，`service.name` 使用稳定的 `nexus-` 前缀小写名称，附 `service.version`、`service.instance.id`、`deployment.environment.name`。受信服务经身份校验后接续 W3C traceparent，外部入口重新建链，禁止传播 Baggage。日志使用原生 TraceId 与 SpanId，指标保留有限类别。详见[导出约定](../../src/Nexus.Observability/README.md)。

Agent 操作使用 `invoke_agent`，本地工具使用 `execute_tool`，检索使用 `retrieval`，模拟流式模型使用 `chat`。通过 `gen_ai.operation.name`、`gen_ai.provider.name`、`gen_ai.agent.name`、`gen_ai.request.model`、`gen_ai.response.model` 和 `gen_ai.tool.name` 识别。每次进入决策循环产生一个 `decision`，不把并发工具或模型重试计入轮数。父子 Agent 有独立的终止原因和轮数。模型第一次返回的块包含首个 Token，`gen_ai.response.time_to_first_chunk` 按秒实测。

## 运行与复用

从 aspnet-core 执行，提供已启动的隔离 OTLP 端点。远程导出默认关闭。程序运行一次就退出，无监听端口、外部后端、模型账号或真实模型调用。问答与两个工具的 HTTP 请求只使用进程内 TestServer，工具调用经过 [HttpTraceHandler](../../src/Nexus.HttpClients/README.md#http-追踪) 和受控的专用测试入口。这里不验证 TLS 握手。

~~~sh
dotnet publish framework/test/Nexus.Agent.TestBase -m:1 -c Release -o "$PWD/framework/test/Nexus.Agent.TestBase/bin/replay"
export Nexus__Observability__Enabled=true Nexus__Observability__ServiceName=nexus-agent
export Nexus__Observability__Otlp__Protocol=HttpProtobuf Nexus__Observability__Otlp__Endpoint=http://127.0.0.1:4318
dotnet framework/test/Nexus.Agent.TestBase/bin/replay/Nexus.Agent.TestBase.dll --Scenario normal
~~~

| Scenario | 结果 |
|---|---|
| normal（默认） | knowledge 三轮，首轮两个工具，第二轮超时后重试，第三轮回答 |
| child | 在 normal 基础上增加一轮独立 reviewer 子执行 |
| failure / cancelled | 首轮模型失败 / 首轮进入后取消 |
| limit | 两轮达到上限，不执行第三轮 |
| unknown | 正常回答，所有模型尝试均缺用量 |

每次 normal 产生一个 `nexus.ai.agent.iterations` 直方图样本 3。按 Agent、请求模型和 `nexus.ai.outcome` 分组。`nexus.ai.model.attempts` 为 4，`nexus.ai.model.retries` 为 1，`nexus.ai.tool.calls` 合计 2，`nexus.ai.retrieval.candidates` 样本 5。`nexus.ai.model.first_token` 和按操作分类的 `nexus.ai.operation.duration` 使用秒。详见[允许值与桶边界](Hosting/AgentPolicy.cs)。

每次成功返回的 `gen_ai.usage.input_tokens` 为 120，含 `gen_ai.usage.cache_read.input_tokens` 20，`gen_ai.usage.output_tokens` 为 30。模型请求名 nexus-chat，返回版本 nexus-chat-v1。按 `nexus.ai.token.type` 分组的独立计数器 `nexus.ai.tokens` 在 normal 下分别为 input 360、cache_read 60、output 90。缺失时只增加 `nexus.ai.usage.unknown`，Span 标记 `nexus.ai.usage=unknown`，正常场景包含一次用量未知的超时尝试。缺失用量不会写零。按采样追踪估算时只累计已知用量，不可推断总体成本。

[平台验收](../../../observability/test_agent.py)在 SigNoz 区分应用指标和追踪用量。测试模型单价按每百万 Token 计，未缓存输入 2 美元、缓存读 0.5 美元、输出 8 美元，三次成功尝试合计 0.00135 美元。成本由测试适配层依据平台返回的价格和采样 Span 计算，不依赖应用侧定价或某个 AI 专属页面。跨平台复验可用 `publish(directory)` 一次发布，重复调用 `replay(dll, endpoint, service, scenario="normal", ratio=1)`，传入 OTLP HTTP 根地址，保持同一目录内容不变。
