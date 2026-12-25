# 0033 工单 29 重新生成与重新分析

## 变更背景

基线 `0d54297`。[工单 29](../../../../.scratch/ai-assistant/issues/29-regeneration.md) 依赖工单 20。现有会话可编辑提问，尚不能以指定回答为起点复核并重新组织证据或确认原范围后再次分析。

## 变更内容与范围

在 Assistant、AI API 与 Vue 助手接入派生请求、证据复核和回答分支。同步会话契约、说明与自动化测试。

## 不涉及范围

不覆盖原回答，不自动重复有副作用的操作，不改变 IAM、File、ADR 和来源授权策略，不接入企业数据。

## 影响分析

复用现有依赖、执行和证据边界。按[确认入口](0002-spec.md)验证 T06、T15 的本票子集。

- Unit Test 通过个人会话公开用例验证请求约束、同会话父回答、撤权与幂等。
- Integration Test 通过 HTTP、SSE、模型与工具边界检查原证据重绑定、避免重查、失效提示与重新分析，浏览器验证操作和分支切换。限隔离合成数据，不能证明生产 IAM 或 File 权限。
- Static Analysis 与 Build Verification 覆盖受影响包、应用、依赖和文档。

## 最终实施结果

按[会话设计](../design.md)和[证据规则](../evidence.md)实现。两种派生以成功回答为目标，共享原提问标识并保留原分支。没有新增依赖。按[演示说明](../../../../apps/ai-assistant/README.md)复现。

- [用例测试](../../../../nodejs/modules/assistant/core/test/personal.test.mjs)首次跨会话派生收到 400。现仅接受同会话的成功回答，拒绝替换范围与问题、夹带证据、异参重试及权限不明的请求。
- [HTTP 与 SSE](../../../../nodejs/services/ai-api/test/evidence.test.mjs)首次重生成收到 409，接入重绑定后每次只向模型发送新标识与摘录，旧标识和错误数值均无法发布。[多来源](../../../../nodejs/services/ai-api/test/comparison.test.mjs)和[持久读取](../../../../nodejs/services/ai-api/test/file-reads.test.mjs)最初只返回缺证提示。示例模型现可生成精简事实清单，重生成不再发送嵌入请求，不唤醒 Worker。重启后新引用可核验，复用和原引用均受撤权约束。
- [知识库](../../../../nodejs/services/ai-api/test/knowledge-scope.test.mjs)缺证时最初没有提示码。现有 409 reanalyze 提示，重新分析后取到切换后的 v3，旧版不再交付。[自动范围](../../../../nodejs/services/ai-api/test/multi-turn.test.mjs)最初对重新分析暴露了未标注为只读的工具，现仅允许明确只读的外部工具。
- [Chrome](../../../../apps/ai-assistant/test/chat.test.mjs)最初找不到重新生成按钮。接入后手机宽度验证新分支、原推断和引用的保留、取消范围确认无提交、按原范围重新分析与缺证提示。

### 验证

使用 Node 24.19.0、pnpm 10.33.4，在 nodejs 和 apps/ai-assistant 分别执行 `pnpm install --frozen-lockfile`。按[页区环境说明](../../../../fast-api/page-reader/README.md)执行 `uv sync --frozen`，设置 NEXUS_PAGE_READER、TESSDATA_PREFIX，ASSISTANT_TEST_DB 指向仅监听回环的临时 PostgreSQL 16。在 nodejs 执行以下命令。

```sh
pnpm -r --filter '...@nexus/assistant-core' --fail-if-no-match list --depth -1
node scripts/check-deps.mjs
for module in modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -b "$module"
  node_modules/.bin/tsc -p "$module" --noEmit
done
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/assistant/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

两个包的依赖、独立构建与类型检查通过，104 项测试通过，无跳过。强化撤销文件权限的样本后，单独重跑个人会话用例，两项通过。

在 apps/ai-assistant 执行 `pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1 test/*.test.mjs`。类型与构建通过。首轮六项 Chrome 测试通过，任务测试等待时子进程已退出，停止该组并改为单独运行。关闭测试进程隔离时启动参数传播到 Worker，再次中止。执行 `node test/tasks.test.mjs` 有三项通过，PDF 与图片场景等待引用超过 20 秒。按页区说明单独执行 PDF 解析成功，再执行 `node --test-name-pattern 从同版引用 test/tasks.test.mjs` 通过。未改任务断言或超时，未确定首次等待超时原因。

通过 `uvx --offline openapi-spec-validator docs/ai/assistant/openapi.yaml`、80 条 Markdown 本地链接、变更目录和空白检查。

### 验证边界

真实 IAM、File 版本授权与企业资料验证为 **BLOCKED**，未接入外部委派与资源级授权服务。合成演示未改变历史权限规则，原版本退出获准范围会阻止读取整份会话，失权的 File 或持久任务须重新选择来源。

### 合并复验

合入 `f03c7f1`，处理工单 38 与派生操作在会话提交、模型装配、界面说明的冲突。新增[技能派生回归](../../../../nodejs/services/ai-api/test/skills.test.mjs)，初次读取重生成的事件流返回 403。技能依据现在沿用原授权复核，客户端不能夹带技能。重新分析按原技能名重新加载有权方法，仅向模型提供明确只读的合成设备查询，撤权后所有分支均拒绝交付。

在 nodejs 执行 `pnpm install --frozen-lockfile --offline`、依赖检查、AI API 构建、两个受影响包类型检查，并运行 `node --test --test-isolation=none modules/assistant/core/test/*.test.mjs services/ai-api/test/{skills,branches,evidence,multi-turn,knowledge-scope,comparison,file-reads}.test.mjs`，46 项通过。OpenAPI 与本地文档链接检查通过。

在 apps/ai-assistant 重跑 `pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1 test/{chat,skills}.test.mjs`，两个 Chrome 场景通过。

同步 `705ea34` 后，重新执行 `node_modules/.bin/tsc -b services/ai-api` 和 `node --test --test-isolation=none modules/assistant/core/test/personal.test.mjs services/ai-api/test/{evidence,knowledge-scope,skills,temperature-analysis}.test.mjs`，17 项通过，独立 Runner 需要额外环境变量。按[工单 42](0046-42-reproducible-computation.md)设置 ANALYSIS_TEST_IMAGE，再用 `node --test --test-isolation=none --test-name-pattern '独立 Runner' services/ai-api/test/temperature-analysis.test.mjs` 复验该项通过。
