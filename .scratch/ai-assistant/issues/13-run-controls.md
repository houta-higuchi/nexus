Status: ready-for-agent
Blocked by: 10

# 13: 执行过程控制

**What to build**

立即补充、排队、停止和断线续接可从界面操作。

Phase 1 · 规格用户故事 22、23、24、27 · 验收 T04、T06

**不涉及范围**　跨进程检查点与文件解析队列。

## 验收条件

- [x] Integration Test · 界面提交立即补充，后续安全边界采用新条件。连续排队两问，当前任务结束后按序创建独立执行。
- [x] Integration Test · 断线恢复时以当前授权快照替换旧视图，过期游标可重新同步，重复序号不产生重复段落。
- [x] Integration Test · 用户停止后模型和工具收到取消信号，命令受理与任务终态分别显示，迟到响应不能重开任务。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `a839173`。使用 Node.js 24.19.0 和 pnpm 10.33.4。按[运行说明](../../../apps/ai-assistant/README.md)安装依赖和构建，在 `nodejs/` 执行 `node --test services/ai-api/test/controls.test.mjs`，在 `apps/ai-assistant/` 执行 `node --test test/controls.test.mjs`。

通过真实 Pi Agent、HTTP 和 SSE 验证补充生效、队列顺序及撤权、过期游标、模型与工具取消和唯一终态。Chrome 合成登录可提交补充、排队及停止，能区分停止回执和实际终态，断线恢复不保留旧片段或重复段落。真实 SSO 和企业资源授权仍未接通，沿用工单 10 的隔离样本。详见[实施记录](../../../docs/ai/assistant/changes/0017-13-run-controls.md)。

合入 `35f73cb` 后复测 16 项后端及 2 项 Chrome 集成场景，通过分支范围继承、补充排队、停止及断线恢复检查。
