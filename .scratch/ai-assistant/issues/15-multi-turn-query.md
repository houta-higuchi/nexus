Status: ready-for-agent
Blocked by: 08, 09, 12

# 15: 受控多轮工具查询

**What to build**

会话内组合合成设备与手册工具，部分成功或超限时说明缺口。

Phase 1 · 规格用户故事 32、55、56、67 · 验收 T07、T08

**不涉及范围**　生产设备数据源、正式 Knowledge 索引与业务写入。

## 验收条件

- [x] Integration Test · 提问近期设备数据时仅访问设备服务，追问对照手册后再读取合成资料，能分别辨认测量和规则依据。
- [x] Unit Test · 工具结果缺失两份输入时保留预期、成功、排除及失败口径，禁止输出全量结论。
- [x] Integration Test · 让模型反复请求同一工具直至命中预算或无进展限制，后续请求停止，回答列出已完成部分、限制原因和可选下一步。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `35f73cb`，同步 `c04e87d` 的会话控制。按[Node.js 说明](../../../nodejs/README.md)构建工具、助手和 API，运行 `node --test modules/tool/core/test/summary.test.mjs services/ai-api/test/multi-turn.test.mjs`。从公开 HTTP、Pi 和 SSE 验证首问只查设备，追问再对照手册。预期 5 条，成功 3 条，排除 0 条，失败 2 条。重复请求仅执行一次设备调用，模型限额用尽时未再读取手册。两种情况都给出进度、停止原因和下一步。

[助手应用](../../../apps/ai-assistant/README.md)的 Chrome 回环测试验证了同一会话的首问和追问。无本票范围内阻塞。仅使用隔离合成数据与模型，未接入生产服务。复现及边界见[实施记录](../../../docs/ai/assistant/changes/0019-15-multi-turn-query.md)。
