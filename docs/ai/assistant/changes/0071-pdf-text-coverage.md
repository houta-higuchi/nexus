# 指定文件问答 02 · PDF 文字层与覆盖范围

## 变更背景

功能变更，基线 `dd2ecab5`。[工单 02](../../../../.scratch/ai-file-qa/issues/02-pdf-text-coverage.md)按 [Q245](../requirements.md)收窄[工单 21](0025-21-page-reader.md)的合成 PDF 问答。原解析器遇嵌图即调用 OCR，回答不能区分缺证和未分析的页面。

## 变更内容与范围

- 在 Knowledge 的本地页区解析中识别可靠文字与未覆盖内容，更新修订，防止沿用旧 OCR 结果。
- 在隔离助手的等待、续答和显示路径区分可核验上限、覆盖不足与纯扫描件拒绝。添加合成 PDF 和自动化验证。

## 不涉及范围

不接入真实资料、IAM、File 或 SSO，不启用 OCR、视觉分析、整页预览或下载。原独立图片 OCR 与预览专项仅作隔离回归。不修改已批准 ADR、生产清单或公开 API。

## 影响分析

沿用回环 File 演示选择、合成用户和原版本授权。沿用 POST /api/ai/conversations/{id}/messages、Worker 同版读取与恢复、GET /api/ai/runs/{id} 及其 events 和 evidence 子路径。覆盖提示沿用现有回答与失败状态，服务端仍逐次核权。无新路由、授权、角色、外发或依赖。Knowledge 内部 Python 单次进程与读取端同步更新，旧修订隔离。

按[已确认的测试入口](../../../../.scratch/ai-file-qa/spec.md)逐项先失败后实现。

- Unit Test 在解析入口核对去重和可靠定位，不覆盖 Worker 或浏览器。
- Integration Test 用合成 PDF 观察解析器的 OCR 边界与页区，检查 Worker、模型出站、回答与引用，Chrome 验证问答、限制和拒绝。只覆盖 T13、R1 的本票样本。
- Static Analysis、Build Verification 按 Python、Node、助手工程说明执行，检查文档链接。

## 最终实施结果

已快进合入 `0ecb6559` 和 `33ef0d59`，仅涉及契约评审稿与评审范围。实现未接入这些草案。

- [本地解析](../../../../fast-api/page-reader/test_reader.py)先复现嵌图引发一次 OCR、越界文字被采信、图形与扫描页未标识。修正后纯文字、Logo、模拟设备照片的 JPEG、矢量图纸、部分和纯扫描六份合成 PDF 的 OCR 均为零。重叠文字去重，保留不同位置相同值。旧 PDF OCR 回归使用显式 Python 测试参数，进程入口不提供此选项。
- [Knowledge](../../../../nodejs/modules/knowledge/core/test/pages.test.mjs)先复现纯扫描未拒绝、缺少覆盖字段或区域异常仍能命中。切换解析修订，纯扫描用原 unsupported，非法块拒绝。无视觉分析，Logo 和照片均按结构标注未分析的图片，不猜测图片内容，正常核对文字。
- [Worker 与 HTTP](../../../../nodejs/services/ai-api/test/file-reads.test.mjs)先复现回答漏掉第 33 页的限制，以及接线问题因含“上限”被送往模型。覆盖不全时仅按明确编号核对文字阈值，依赖图纸时直接说明无法判断。撤权后快照、事件与引用均拒绝，按“扫描”检索不返回受限会话。新增混合样本仅返回定位和合成短摘录。经 [Assistant 证据](../../../../nodejs/modules/assistant/core/test/evidence.test.mjs)复现并修正连续重绑时遗失原限制。
- [Chrome](../../../../apps/ai-assistant/test/tasks.test.mjs)从演示缺少样本开始，在 375 像素视口逐项核对 V3 第 32 页 E001 的 75℃、排除 E002 的 85℃、图形与扫描页提示、纯扫描拒绝和新增样本不返回整页。纯文字手册、PNG 与 JPG 保留原专项。
- 回归中曾将问法白名单扩到纯文字 PDF，合成 T16 的 V4 等待补充“仅列出条款”后未能送出。改为仅对覆盖不足的 PDF 限定问法，补测任意简短回答要求与接线问题，保留文字阈值查证。
- 仅限隔离资料。真实 T10、正式 T16 和完整 Phase 2 仍为 BLOCKED。完整披露额度、任意复杂版面的文字可靠性及真实 File 的预览与下载均未在本票验证。

### 复验

使用 Python 3.13.15、Node.js 24.19.0、pnpm 10.33.4，按[页区进程说明](../../../../fast-api/page-reader/README.md)设置环境变量，另设专用 PostgreSQL 16 的 ASSISTANT_TEST_DB、本地隔离计算镜像的 ANALYSIS_TEST_IMAGE 与 OTEL_TRACES_SAMPLER=always_off。

- 在 fast-api/page-reader 执行 `uv sync --frozen`、compileall、unittest 及样本进程管道。7 项通过。
- 在 nodejs 冻结安装，执行 `pnpm build`、`pnpm check:deps`、`pnpm typecheck`。逐个对 modules/knowledge/core、modules/assistant/core、services/ai-api 执行 `node_modules/.bin/tsc -b "$proj"`、`node --test --test-isolation=none "$proj"/test/*.test.mjs`。构建、依赖和类型检查通过。三个包分别通过 27、15、165 项，未跳过。随后对 pages、evidence、file-reads 复跑 32 项，最终修订再核对 3 项定位、图纸和撤权测试，均通过。
- 在 apps/ai-assistant 冻结安装，执行 `pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1`，分 tasks 和其他测试文件两组。类型与构建通过。首轮 18 项中 17 项通过，合成 T16 失败。修正后执行 `node --test --test-name-pattern T16 test/tasks.test.mjs` 通过，累计 18 项通过，无跳过。
- 变更文件的 71 条本地 Markdown 链接路径有效，文档沿用 assistant 与 knowledge 目录，`git diff --check` 通过。
