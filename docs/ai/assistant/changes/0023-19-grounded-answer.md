# 0023 工单 19 首条带引用的文件问答

## 变更背景

基线 `f6b481e` 已合入 05 文档实验和 15 受控查询。[工单 19](../../../../.scratch/ai-assistant/issues/19-grounded-answer.md)要求合成文本中精确区分报警编号，发布前核验完整陈述，点击引用能核对源行。

## 变更内容

按[证据规则](../evidence.md)实现合成文本读取、Run 内证据登记、陈述校验、引用编号和受控的原文核验。沿用[已确认入口](0002-spec.md)与[验收矩阵](../tasks.md)中的 T13、T15 合成文本子集。

## 变更范围

Node.js Knowledge 文本读取、Assistant、API 宿主及其测试，Vue 助手、会话契约、现行说明和本票。

## 不涉及范围

真实企业文件、IAM 委派、外部预览或下载授权、完整索引、其他格式、等待任务、版本比较和重新生成。不改 ADR。

## 影响分析

宿主新增对工作区包 `@nexus/knowledge-core` 的公开依赖，向 Assistant 传递受控来源。仅在已有合成资料中增加独立的手册版本选择，不扩展自动范围或 A、B 的工具。

- Unit Test 经公开文本读取和陈述核验接口检查行号、精确编号、数值单位、跨 Run、事实与推断、缺证。不能证明自然语言普遍正确。
- Integration Test 经个人会话 HTTP、Pi 受控模型、全部 SSE 帧、快照和核验入口检查错误引用、恶意链接与跨账号访问，Chrome 从同源 BFF 验证源行展示。不能证明真实 File 联调或撤权。
- Build Verification、Static Analysis 覆盖各包独立构建、调用方、类型、依赖与文档链接。

## 最终实施结果

实施期间快进到 `d4d208c`。使用独立的 `sample-manual/v3`，避免同名合成文本取代 18 号启动上下文指定的 `manual/v3`。新增工作区包和 API 对其的引用，未新增第三方依赖。可按[前端说明](../../../../apps/ai-assistant/README.md)复现。

- [文本单元测试](../../../../nodejs/modules/knowledge/core/test/text.test.mjs)从缺少读取入口开始，先验证相邻编号、空行、缺失材料，补测只输入 E001 时发现未命中，现支持单独编号或明确的温度上限问题。文档解析结果按版本固定，行号从 1 开始。
- [证据单元测试](../../../../nodejs/modules/assistant/core/test/evidence.test.mjs)最初缺少登记与校验入口。现在整行事实与受限推断复用编号，逐条拒绝 85℃、错误单位、邻近编号、未授权版本、缺证、未知与跨执行标识。
- [会话集成测试](../../../../nodejs/services/ai-api/test/evidence.test.mjs)首次提交新选择返回 400。接通后，Pi 工具只返回 E001 所在第 3 行，服务端逐条核验完整数组后交付。错误注入发现原先混淆核验失败与未找到资料，现分开提示。按序号核对全部 SSE 帧、快照和历史，错误值与模型链接未外发，拒绝跨用户、跨执行和未采纳依据的访问。
- [Chrome 集成测试](../../../../apps/ai-assistant/test/chat.test.mjs)首次缺少资料选项。增加后在手机宽度验证刷新、重复编号、点击核验原文和追问缺证。

使用 Node.js 24.19.0、pnpm 10.33.4。在 `nodejs/` 更新工作区锁并运行 `pnpm install --frozen-lockfile` 和 `pnpm check:deps`。执行 `pnpm -r --workspace-concurrency=1 --filter '...@nexus/assistant-core' --filter '...@nexus/knowledge-core' --fail-if-no-match run build`，同范围执行 `run typecheck`，覆盖 Assistant、Knowledge 和 AI API。执行 `OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/assistant/core/test/*.test.mjs modules/knowledge/core/test/*.test.mjs services/ai-api/test/*.test.mjs`，48 项通过。

在 `apps/ai-assistant/` 执行 `pnpm install --frozen-lockfile`、`pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1 test/*.test.mjs`，4 项 Chrome 集成测试通过。检查 OpenAPI YAML 解析、变更文档链接、目录与空白。按受影响包验证，全工作区由最终集成复验。

仅验证隔离文本和受控模型。资料在本机内存保存，重启后清空。未验证生产模型、真实 File、IAM 或其他格式，T13 和 T15 的其余场景按后续工单验证。
