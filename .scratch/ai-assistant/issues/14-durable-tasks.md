Status: ready-for-agent
Blocked by: 03, 13

# 14: 持久任务与恢复

**What to build**

等待可离线，重启后接续，任务页显示结果与完成通知。

Phase 1 · 规格用户故事 25、26、29、30、31 · 验收 T03、T06

**不涉及范围**　真实文件解析器、通用工作流引擎和站外通知。

## 验收条件

- [x] Integration Test · 合成工具进入等待时显示真实阶段，关闭页面并重启 Worker，恢复后从我的任务返回原会话，只收到一次完成通知。
- [x] Integration Test · 两人共享处理任务时取消其中一个等待者，另一人仍能完成。重复通知和失租提交不生成重复结果。
- [x] Integration Test · 恢复前复核身份、版本、预算和补充指令。撤权时不再交付，缺参数时等待用户，任务失败时区分可重试和不可重试原因。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `2c9e1e82`。按[持久读取说明](../../../nodejs/README.md)配置隔离 PostgreSQL 16，在 Node 工作区运行所列集成测试，在 [Vue 应用](../../../apps/ai-assistant/README.md)执行 `node --test test/tasks.test.mjs`。测试使用合成工具、临时用户和独立 Worker，覆盖等待阶段、关闭页面后重启、原会话返回、唯一完成通知、并发取消、失租拒绝写入、补充及权限与错误复核。真实 IAM 任务身份和 File 服务接入仍为 BLOCKED。见[实施记录](../../../docs/ai/assistant/changes/0018-14-durable-tasks.md)。

基线 `efe66a10`。[T06 验收与复现](../../../docs/ai/assistant/changes/0060-t06.md)通过真实 SSO 和同源 API 从本人任务列表返回原会话的等待项，核对 Run 与他人不可见。没有启动 Worker，不覆盖委派、任务执行与完成通知。
