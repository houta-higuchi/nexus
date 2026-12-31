Status: ready-for-agent
Blocked by: 15

# 16: 反馈与执行追踪

**What to build**

从错误反馈定位模型和工具尝试，日志不泄漏敏感输入。

Phase 1 · 规格用户故事 62、63、64、77 · 验收 T09

**不涉及范围**　自动修改生产提示词和完整离线评测平台。

## 验收条件

- [x] Integration Test · 从回答提交反馈类别和修正建议，获准人员可追溯到对应消息、Run、轮次、模型尝试、工具版本和错误原因。
- [x] Integration Test · 在问题、文件片段、工具参数与凭据中植入标记，普通日志和进度事件均不出现敏感标记，未授权用户无法读取诊断信息。
- [x] Static Analysis · 检查日志和指标声明，拒绝原始载荷与凭据进入常规遥测，用户与 Run 标识不作为指标标签。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `4609449`。在 [Node.js 工作区](../../../nodejs/README.md)构建后运行 `OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/evaluation/core/test/*.test.mjs services/ai-api/test/feedback.test.mjs scripts/check-telemetry.test.mjs`。浏览器入口在[助手应用](../../../apps/ai-assistant/README.md)执行 `node --test test/chat.test.mjs`。

已从已完成回答提交反馈，获准管理员可见对应消息、Run、两轮三次模型尝试、限流和工具版本及拒绝原因。引用只保留证据标识与文件版本。未授权访问被拒，问题、文件片段、参数和凭据等标记未出现在日志、指标及 SSE，危险声明被静态检查拦截。仅使用单租户、隔离合成资料，真实授权与外部遥测不在本票范围。见[实施记录](../../../docs/ai/assistant/changes/0020-16-feedback-tracing.md)。
