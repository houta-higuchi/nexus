# 0032 工单 28 多来源比较与冲突处理

## 变更背景

基线 `b6c78c1` 已合入工单 19、25、26。[工单 28](../../../../.scratch/ai-assistant/issues/28-source-comparison.md) 要求并列显示版本冲突，让同一故障的测量和条款均能核验。

## 变更内容与范围

在 Assistant 的证据校验、AI API 合成模型和工具装配、Vue 引用阅读器及其测试与文档中实现。采用两个指定知识库分别固定版本和跟随当前版本，由合成宿主显式授权设备查询。

## 不涉及范围

不接入生产采集、IAM 或 File，不推定权威标准，不做完整统计，不更改 ADR、索引代次和其他文件格式。

## 影响分析

沿用已有工作区依赖。Evaluation 的反馈诊断类型同步允许设备依据，只传证据标识和类型，避免把设备当成文件或泄漏测量记录。按[确认入口](0002-spec.md)和 [T14、T15](../tasks.md) 验证。

- Unit Test 经 EvidenceBook 公开接口检查多依据去重、非法标识和移除依据后的降级。仅覆盖受控陈述。
- Integration Test 经个人会话、Pi、来源对账与混合检索、SSE、快照与引用接口检查两版差异、设备上报与文件条款、撤权。浏览器核对实际阅读器。仅覆盖隔离样本，真实权限联调仍为 BLOCKED。
- Static Analysis、Build Verification 覆盖类型、依赖、文档链接、各受影响包与调用方构建。

## 最终实施结果

在 `c05d68e` 上同步 21、23 的页区、OCR 和单元格规则。新增合成比较装配和设备依据类型，未新增包依赖。按[演示步骤](../../../../apps/ai-assistant/README.md)复现。

- [证据单元测试](../../../../nodejs/modules/assistant/core/test/evidence.test.mjs)最初拒绝所有多依据陈述。现按本次执行登记去重，版本冲突要求同一文件不同版本、同一报警和不同适用范围与阈值。移除任一依据、错配设备或故障、混入未知或跨执行标识均拒绝。重复设备上报最初导致三条依据，现沿用同一标识。
- [API 集成](../../../../nodejs/services/ai-api/test/comparison.test.mjs)最初仅展示第一条手册。两个获准库分别固定旧版、跟随当前版。Pi 从混合检索取回适用范围与条款，并经单独授权的合成设备工具取得测量记录。两版同时命中时保留冲突，分别核对同一份上报。撤掉版本或设备权限后，引用和原会话均返回 403。
- [Chrome 集成](../../../../apps/ai-assistant/test/comparison.test.mjs)首次发现设备引用标题缺少编号。现显示设备编号与时间范围，手机宽度下核验两版原行，缩小范围并刷新后再核验手册与上报。
- 依赖检查首次发现会话模型与查询适配器的循环引用，已将受控的设备证据适配放到单独文件。合成演示仅使用 E001、固定日期、受控条款和内存 PGlite，未验证生产数据或通用语义推理。真实 IAM 与 File 联调为 **BLOCKED**。其余 T14 索引切换与回退由其他工单覆盖。

### 验证

Node 24.19.0、pnpm 10.33.4。两端分别执行 `pnpm install --frozen-lockfile`。按[页区环境说明](../../../../fast-api/page-reader/README.md)运行 `uv sync --frozen` 并设置 NEXUS_PAGE_READER、TESSDATA_PREFIX。ASSISTANT_TEST_DB 指向仅回环可用的临时 PostgreSQL 16。在 nodejs 执行以下命令。

```sh
pnpm -r --filter '...@nexus/assistant-core' --filter '...@nexus/evaluation-core' --fail-if-no-match list --depth -1
node scripts/check-deps.mjs
for module in modules/assistant/core modules/evaluation/core services/ai-api; do
  node_modules/.bin/tsc -b "$module"
  node_modules/.bin/tsc -p "$module" --noEmit
done
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/{assistant,evaluation}/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

Assistant、Evaluation、AI API 独立构建、类型与静态依赖检查通过。93 项测试与遥测检查通过，无跳过。检查本票 Markdown 的 93 条本地链接和 OpenAPI YAML 的 80 处本地引用，均可解析。

在 apps/ai-assistant 执行 `pnpm typecheck`、`pnpm build` 与 `node --test --test-concurrency=1 --test-name-pattern 'Chrome|从同版引用|从合成 File|两个隔离浏览器' test/{chat,comparison,tasks}.test.mjs`。类型与构建通过。首次 4 项通过，PDF 任务返回 unavailable，浏览器等待引用超时。按页区说明单独执行 PDF 样本解析成功，原条件执行 `node --test --test-name-pattern 从同版引用 test/tasks.test.mjs` 通过，未调整超时或断言。未确定首次不可用原因。

### 合并复验

合入 `74b1b16` 后保留工单 40 的统计入口和设备固定规则。在 nodejs 重跑依赖检查和 AI API 的独立构建、类型检查，执行 `node --test --test-isolation=none modules/assistant/core/test/evidence.test.mjs modules/tool/core/test/device.test.mjs services/ai-api/test/{comparison,manifest}.test.mjs`，21 项全部通过。在 apps/ai-assistant 重跑 `node --test test/comparison.test.mjs`，Chrome 多来源场景通过。合并后 96 条本地链接和 80 处 OpenAPI 引用有效。
