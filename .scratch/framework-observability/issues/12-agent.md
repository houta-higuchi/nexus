Status: ready-for-agent
Blocked by: 01, 02, 04

# 12 AI Agent 模拟执行与监测

## 交付内容

用 .NET 合成知识问答串起 HTTP、检索、模型、Agent 和工具调用，在真实 SigNoz 回查 GenAI 属性、用量与循环分布。记录语义版本、可复用测试负载及其他语言的接入约定。

[规格](../spec.md)用户故事 20、28、39、40、41、42、43、44、45。对应[验收标准](../../../docs/framework/observability/acceptance.md) A06、A10。

## 验收条件

- [ ] Unit Test　三轮执行中首轮并行两个工具，第二轮重试模型一次，末轮回答。断言一次执行、三轮、四次模型尝试、一次重试及两次工具调用。
- [ ] Integration Test　分别触发正常、失败、取消和循环超限。每次结束只向 nexus.ai.agent.iterations 写一次实际轮数。子 Agent 独立计数且父子操作正确。
- [ ] Integration Test　在平台回查检索阶段、候选数、模型版本、首 Token 耗时、已知输入输出和缓存 Token，按测试单价核对成本。缺失用量标为未知，追踪采样不改变独立用量统计。
- [ ] Integration Test　合成工具的受信 HTTP 调用与 Agent 共用追踪。应用出口和平台查询均不含问题、提示词、文档、向量、回答或工具载荷标记。测试不调用真实模型。

## Comments
