# 0019 工单 15 受控多轮工具查询

## 变更背景

基线 `35f73cb`，已有 08 计量、09 设备目录及 12 会话分支。[工单 15](../../../../.scratch/ai-assistant/issues/15-multi-turn-query.md)要求在真实会话中按需组合合成工具，显示依据和不完整范围。

## 变更内容

个人会话经 Pi 选择设备与合成手册，按轮检查工具与模型用量，限制无进展调用，受控交付覆盖数和下一步。

## 变更范围

Node.js 助手、工具和 API 装配、合成演示与测试、助手浏览器测试和相关现行文档。

## 不涉及范围

生产设备源、正式 Knowledge 索引、业务写入、真实 IAM、发布管理、持久任务与 ADR。

## 影响分析

仅复用现有工作区公开依赖。限合成环境，隔离身份、范围和 Run。沿用[已确认入口](0002-spec.md)。

- Unit Test 通过公开工具结果投影检查预期、成功、排除、失败和缺失时点，无法验证外部来源完整性。
- Integration Test 从会话 HTTP、SSE、合成模型出站、工具服务与浏览器验证 T07、T08 组合、停止和计量，不证明生产授权、模型质量或真实计费。
- Build Verification 与 Static Analysis 覆盖受影响包、类型、依赖、前端和链接。

## 最终实施结果

同步集成分支 `c04e87d`，沿用工单 13 的 `tools` 装配入口，支持按轮重新发现。回环演示按[工具设计](../../tool/design.md)仅向合成身份开放。真实站点默认不启用，无新增依赖。按[会话设计](../design.md)仅投影受控结果，复用现有 SSE 和回答段落，不改 HTTP 契约。

- [单元测试](../../../../nodejs/modules/tool/core/test/summary.test.mjs)最初仅得到“已读取 3 条，缺失 2 条”。补充时段、逐条测量、固定规则、预期 5、成功 3、排除 0 和失败 2，列明 1 月 4 日与 5 日缺失。判断仅限已测数据。
- [集成测试](../../../../nodejs/services/ai-api/test/multi-turn.test.mjs)最初缺少会话装配。接通后首次仅调用设备，追问重新读取设备并对照手册 V3 第 32 页，模型按 Run 分别记录两轮和三轮。范围缩至 A 后不再调用设备或手册。重复调用和额度用尽原先只返回失败。现在重复参数换序和换 ID 时停在第二次模型决策，只调用一次设备。模型调用上限为一次时，保留已查数据并停止新的模型和手册调用。
- [浏览器测试](../../../../apps/ai-assistant/test/chat.test.mjs)最初仅返回使用提示，显式装配目录后在手机宽度的 Chrome 临时会话中验证实测与缺口、追问对照手册。

使用 Node.js 24.19.0 和 pnpm 10.33.4，在 `nodejs/` 和 `apps/ai-assistant/` 分别执行 `pnpm install --frozen-lockfile`。在 `nodejs/` 以 `pnpm -r --filter '...@nexus/tool-core' --filter '...@nexus/assistant-core' --fail-if-no-match run build` 逐包构建工具、助手和 API，同范围执行 `run typecheck`，并执行 `pnpm check:deps` 均通过。

在 `nodejs/` 运行 `OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/assistant/core/test/*.test.mjs modules/tool/core/test/*.test.mjs services/ai-api/test/*.test.mjs`，47 项全部通过，包含模型编造全量结论的拒绝用例。在 `apps/ai-assistant/` 执行 `pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1 test/*.test.mjs`，类型、构建和 3 项 Chrome 回归通过。6 份文档共 73 个本地链接与目录检查通过。

主机负载较高，按受影响包和调用方验证，完整工作区由最终集成复验。合成模型以序列化 UTF-8 字节模拟用量，“近期”固定为 2026 年 1 月 1 至 5 日。无本票范围内阻塞。
