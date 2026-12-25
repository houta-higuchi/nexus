# 0016 工单 12 会话分支与上下文

## 变更背景

[工单 12](../../../../.scratch/ai-assistant/issues/12-conversation-branches.md) 基于集成分支 `a839173`，工单 10 的个人会话只允许追问最新回答，向模型发送全部已完成轮次。

## 变更内容

允许在同一会话编辑提问与切换分支。按当前范围过滤祖先并为每次模型输入保留预算，压缩早期对话，保留本轮工具协议对。

## 变更范围

Assistant 用例、NestJS 模型装配、独立 Vue 应用、OpenAPI、相关自动化测试与文档。

## 不涉及范围

长期记忆、证据重生成、跨助手迁移、真实文件读取、执行控制、跨进程持久化、IAM 和 ADR。

## 影响分析

沿用原有依赖与个人会话授权。仅用合成资源，不能据此推断真实资料权限或厂商 Token 预算。

按[已确认入口](0002-spec.md)，Integration Test 通过浏览器、个人会话 HTTP、执行快照和受控模型实际出站捕获验证 T06 编辑、分支追问和跨会话拒绝，以及 T08 长历史、工具对、预算不足和收窄范围。Static Analysis 与 Build Verification 检查依赖、类型、文档及构建。

## 最终实施结果

[个人会话](../design.md) 接入分支编辑、恢复和追问。为区分编辑根提问与旧标签误发，补充 `editMessageId`，要求原提问属于本会话且父节点相同。会话读取返回每轮范围。消息幂等键核对编辑目标和资料范围。

[上下文生成](../../context/design.md) 按选中范围过滤完整祖先轮次，按合成模型序列化字节预算组装近期轮次和早期摘录。Pi 每轮重算输入上限，完整保留当前工具调用及结果，记录压缩来源与舍弃数量。仅选择合成资料时提供无参数的样本读取工具。

### 验证过程

- 使用 Node.js 24.19.0、pnpm 10.33.4，在 `nodejs/` 和 `apps/ai-assistant/` 分别执行 `pnpm install --frozen-lockfile`。没有新增依赖。
- 构建 `@nexus/assistant-core` 与 `@nexus/ai-api` 后，在 `nodejs/` 执行 `node --test services/ai-api/test/branches.test.mjs`。[集成测试](../../../../nodejs/services/ai-api/test/branches.test.mjs) 最初编辑收到 409，开放分支后旧标签还能误发根提问，增加原提问校验后旧标签收到 409。原先选择资料返回 400，加入范围校验后拒绝未知版本、重复引用和异参重试。超长请求最初超过 16,000 字节，压缩后保留当前目标和近期条件。初次工具请求因没有声明而失败，接入 Pi 合成工具后实际出站包含对应调用与结果。7,000 个汉字超过快速窗口时模型没有收到请求。
- 在 `apps/ai-assistant/` 执行 `pnpm typecheck`、`pnpm build`、`pnpm test` 通过。[Chrome 测试](../../../../apps/ai-assistant/test/chat.test.mjs) 最初找不到编辑和范围控件。接入后验证编辑、切回旧分支、刷新后保留原回答和范围、继续追问及超限提示。
- `openapi-spec-validator` 检查 [OpenAPI](../openapi.yaml) 通过。初次工作区依赖检查发现 Context 与 Run 之间的循环类型导入，将快照类型移至 Run 同文件。检查 33 个 Markdown 本地链接和变更目录通过。
- 在 `nodejs/` 重新执行 `pnpm --filter @nexus/assistant-core build`、`pnpm --filter @nexus/ai-api build`、`pnpm build`、`pnpm typecheck`、`pnpm check:deps` 和 `pnpm test` 均通过，共 72 项测试，含 5 项新增集成测试。单独执行 `node --test --test-concurrency=1 modules/assistant/core/test/personal.test.mjs services/ai-api/test/assistant.test.mjs services/ai-api/test/branches.test.mjs`，10 项通过。

### 验证边界

沿用工单 10 的回环合成身份。真实 IAM 站点与 File 授权联调 **BLOCKED**，缺少登记、凭据及资源级授权服务。本票按 Phase 1 验收合成路径。预算只覆盖合成模型的字节窗口，早期轮次采用摘录，未接入厂商分词器或独立模型摘要。

### 合并复验

同步集成分支 `2fee49b` 后，在 `nodejs/` 重新执行 `pnpm install --frozen-lockfile --offline`、`node node_modules/typescript/bin/tsc -b services/ai-api` 和 `node --test modules/assistant/core/test/personal.test.mjs services/ai-api/test/{assistant,branches,admin}.test.mjs`。构建及 13 项会话与管理入口回归通过。
