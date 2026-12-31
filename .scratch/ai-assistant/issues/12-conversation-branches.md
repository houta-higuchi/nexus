Status: ready-for-agent
Blocked by: 10

# 12: 会话分支与上下文

**What to build**

编辑保留旧分支，长对话裁剪后仍遵守当前范围。

Phase 1 · 规格用户故事 19、76 · 验收 T06、T08

**不涉及范围**　独立长期记忆、证据重生成与跨助手迁移。

## 验收条件

- [x] Integration Test · 编辑历史提问创建兄弟分支，切回旧分支仍能查看旧回答。禁止引用其他会话的父消息。
- [x] Integration Test · 用受控模型捕获超长会话请求，压缩后保留当前目标、近期轮次和完整工具协议对。无法容纳最小输入时提示缩小范围。
- [x] Integration Test · 从 A、B 缩小到仅 A 时，实际发送的历史、摘要和资源中均不含 B 的独有标记，其他分支内容未被改写。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `a839173`。在 `nodejs/` 构建个人会话及宿主后执行 `node --test services/ai-api/test/branches.test.mjs`，通过回环 HTTP 与实际模型出站捕获验证分支、跨会话拒绝、选择范围、超长输入压缩、工具对和超限停止发送。A、B 均为合成样本，缩小后重建摘录，原分支保持不变。

在 `apps/ai-assistant/` 执行 `pnpm test`，Chrome 经隔离 BFF 登录并编辑根提问、切换旧分支、刷新和追问，超限时收到缩小范围提示。真实 SSO 和 File 授权仍未接通，本票仅验收 Phase 1 合成场景。复现及限制见[实施记录](../../../docs/ai/assistant/changes/0016-12-conversation-branches.md)。

基线 `efe66a10`。[T06 验收与复现](../../../docs/ai/assistant/changes/0060-t06.md)通过真实 SSO 和同源 API 验证编辑与追问，受控模型按实际收到的祖先区分分支。临时会话没有其他会话输入，跨会话父节点被拒绝。限自动范围，未授权文件。
