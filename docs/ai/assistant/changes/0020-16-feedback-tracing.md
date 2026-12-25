# 0020 工单 16 反馈与执行追踪

## 变更背景

基线 `4609449` 已合入 [15](0019-15-multi-turn-query.md) 和 [19](0023-19-grounded-answer.md)。按[工单 16](../../../../.scratch/ai-assistant/issues/16-feedback-tracing.md)补充故事 62、63、64、77 的 T09。

## 变更内容

允许用户从个人回答提交分类与可选修正，管理员凭独立权限核查消息、证据、上下文、模型尝试、工具版本与受控结果。普通日志与指标仅发出白名单字段。

## 变更范围

助手 Vue、Node.js Assistant、Tool、Model 公开查询、Evaluation、API 装配和自动化检查，相关现行文档与工单。

## 不涉及范围

生产提示词修改、离线评测与回放、原始调试快照、真实身份与资料、生产数据库和远程遥测平台、历史记录及 ADR。

## 影响分析

新增工作区包 `@nexus/evaluation-core`，仅装配宿主直接依赖，沿用现有工具目录与模型账本，无新增第三方依赖。按[已确认入口](0002-spec.md)验证。

- Integration Test 从浏览器、会话 API、SSE、独立管理 API 与常规遥测出口检查提交、授权、追踪、敏感标记隔离和禁用采样的记录。只覆盖合成环境。
- Unit Test 通过 Evaluation 公开接口检查输入和重复提交，不证明真实授权。
- Static Analysis 检查实际日志与指标声明及拒绝样例、类型、依赖和文档链接，不代表外部导出器行为。
- Build Verification 独立构建受影响的包、调用方和 Vue 应用。

## 最终实施结果

已在合成环境通过 T09。本次无新增第三方依赖。反馈按回答与请求标识去重，提交时保存诊断快照。按[评测设计](../../evaluation/design.md)由同一进程内的不同授权入口共享 Evaluation，最多 5000 条，退出即清空。仅保存已采纳证据的标识与版本。未接入真实 IAM、供应商或远程遥测。

- [单元测试](../../../../nodejs/modules/evaluation/core/test/feedback.test.mjs)从缺少 Evaluation 入口开始，覆盖分类、修正、冲突重试和诊断快照隔离。
- [集成测试](../../../../nodejs/services/ai-api/test/feedback.test.mjs)从提交返回 404、证据为空、遥测缺失和限额原因缺失开始。接通个人会话与独立管理员入口后，从一份反馈核对两轮三次实际尝试，覆盖首次限流、同轮重试、设备工具 v1 拒绝和模型调用额耗尽。管理员权限撤销后拒绝读取。问题、文件片段、工具参数、调用标识和访问凭据中的标记均未出现在本地日志、指标及实发 SSE 中。
- [静态检查](../../../../nodejs/scripts/check-telemetry.test.mjs)使用 TypeScript 语法树核对白名单，覆盖实际声明与危险示例。仅检查列明模块和宿主中的直接出口，不做通用数据流推断。
- [浏览器测试](../../../../apps/ai-assistant/test/chat.test.mjs)从缺少入口开始，重载历史回答，提交类别与修正，核对实际 HTTP 目标及显示的反馈编号。

在 Node 24.19.0、pnpm 10.33.4 下，两端各运行 `pnpm install --frozen-lockfile`。新增包后以 `pnpm install --offline` 同步锁文件并重新验证锁定安装。在 Node.js 工作区执行 `pnpm check:deps`。使用 `pnpm -r --workspace-concurrency=1` 和 `--filter '...@nexus/<name>-core'` 选择 assistant、tool、model、evaluation 四包及 ai-api，执行 `run build` 与 `run typecheck`，全部通过。

```sh
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/{assistant,model,tool,evaluation}/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

以上 77 项均通过，无跳过。在助手应用执行 `pnpm typecheck`、`pnpm build`、`node --test test/chat.test.mjs` 和 `node --test --test-concurrency=1 test/controls.test.mjs test/launch.test.mjs`，类型、构建和 4 项 Chrome 测试通过。检查本次 Markdown 相对链接、变更记录目录和 OpenAPI YAML 本地引用。完整工作区留待最终集成复验。

### 合并集成分支复验

合入 `987ec06`，保留 24 的知识库权限复核与 14 的任务恢复入口。原先重试持久任务的反馈时只检查本地副本，撤权后仍返回 201。补充[集成用例](../../../../nodejs/services/ai-api/test/tasks.test.mjs)，提交前同步任务并重新确认可见性，撤权后返回 403。持久任务的独立 Worker 不使用本票个人会话的模型账本与工具适配器，未记录的尝试不补造。

在 Node.js 工作区执行 `pnpm install --frozen-lockfile`、`tsc -b services/ai-api`、`node scripts/check-deps.mjs`、Assistant Core 与 API 的 `tsc -p <目录> --noEmit`。以回环临时 PostgreSQL 16 设置 `ASSISTANT_TEST_DB`，重跑上述 Node.js 组合用例，85 项通过，无跳过。

在助手应用重跑 `pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1 test/*.test.mjs`。类型、构建和全部 5 项 Chrome 集成测试通过，无跳过。检查 5 份 Markdown 的 63 条相对链接与 OpenAPI YAML 的 73 条本地引用，均可解析。本票无阻塞。
