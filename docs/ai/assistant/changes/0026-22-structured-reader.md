# 22 结构化文档与指定版本引用

## 变更背景

基线 `f03c7f1`。[工单 22](../../../../.scratch/ai-assistant/issues/22-structured-reader.md)沿用[工单 20](0024-20-file-processing.md)的等待处理和[证据决策](../../adr/0002-evidence.md)，补充 T13 的 Word、演示和文本子集。

## 变更内容与范围

Knowledge 读取 DOCX、PPTX、Markdown 和 TXT 的结构与原始位置，按原位置切分长文。扩展处理状态、Assistant 证据和阅读器契约、隔离演示及测试。

## 不涉及范围

不修改授权和 ADR，不启用真实 File、IAM、旧版 Office、宏、外部链接加载或固定页码推断，不扩展索引和 OCR。

## 影响分析

复用 Knowledge 的 fflate、saxes 及现有版本处理租约。无新增运行依赖。按[确认入口](0002-spec.md)进行 Unit Test，公开解析和匹配接口验证章节、段落、列表、表格、页序、对象、标题及行号。Integration Test 通过独立 Worker、HTTP、浏览器核对同版引文与长文位置，并验证损坏或不支持的状态。只用合成资料和身份，不证明真实授权、下载及任意版式的可用性。Static Analysis 与 Build Verification 覆盖相关包、调用方、Vue 和文档。

## 最终实施结果

- [解析测试](../../../../nodejs/modules/knowledge/core/test/structured.test.mjs)起初缺少入口，再分别复现 DOCX 和 PPTX 格式不支持。新增 `structuredParser` 与 `findStructuredLimit`。将原 XLSX 的受限 ZIP/XML 读取移至 Knowledge 内部共用，保留工作表选择规则。验证 Word 空段、编号列表、表格坐标和分页标记，乱序 PPTX 关系和组内对象，围栏代码与长行跨块，并拒绝歧义、宏、外部幻灯片引用和无效编码。
- [状态测试](../../../../nodejs/services/ai-api/test/file-reads.test.mjs)起初旧版 Word 被归入损坏。Knowledge 迁移为 `knowledge.file_parses` 增加默认值为假的 `unsupported` 字段。旧版 Word 返回 `unsupported`，损坏 DOCX 返回 `processing`。新建 API 与 Worker 再提问，两个原因都能复用且模型未收到请求。[证据测试](../../../../nodejs/modules/assistant/core/test/evidence.test.mjs)起初接受推测页码，现拒绝虚构页码、残缺表格位置、无效页内对象编号和不一致行号。
- [浏览器测试](../../../../apps/ai-assistant/test/tasks.test.mjs)先复现缺少样本。使用 python-docx 1.2.0 和 python-pptx 1.0.2 一次性生成合成文档，运行和测试均直接读取已提交的二进制文件。两轮提问各有 [1]，改为按回答正文选择引用。375 像素 Chrome 经独立 Worker 打开 Word v4 长段第 4 段和表 1 第 2 行第 2 列、PPTX v6 第 2 页对象 2、Markdown v8 第 505 行与纯文本 v3 第 3 行。逐项核对响应的文件、版本、结构字段、显示标签和摘录。

### 复验方式

Node.js 24.19.0、pnpm 10.33.4。两端安装运行 `pnpm install --frozen-lockfile`。设置 `ASSISTANT_TEST_DB` 指向独立回环 PostgreSQL 16，`OTEL_TRACES_SAMPLER=always_off`。按[页区说明](../../../../fast-api/page-reader/README.md)设置本机 `NEXUS_PAGE_READER` 和 `TESSDATA_PREFIX` 以复查既有 PDF、图片路径。

在 nodejs 运行以下命令。

```sh
node scripts/check-deps.mjs
for pkg in modules/knowledge/core modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -b "$pkg"
  node_modules/.bin/tsc -p "$pkg" --noEmit
done
node --test --test-isolation=none modules/{knowledge,assistant}/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

在 apps/ai-assistant 运行 `pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1 test/tasks.test.mjs`。

三个后端包的独立构建与类型检查、依赖检查、124 个后端测试和遥测检查通过，未跳过。Vue 类型检查、构建和结构化文档 Chrome 场景通过。检查 112 条 Markdown 本地链接和 83 个 OpenAPI 内部引用，均可解析。T10 真实 IAM 和 File 授权、下载仍为 BLOCKED，合成演示仅验证 [T13](../tasks.md) 本票子集。

### 合并复验

合并 `705ea34` 和 `c6c34f6`，保留 42 的日温度计算导出与 29 的 File 重生成测试。五项 Chrome 任务回归通过，未跳过，含 PDF、图片、Excel、CSV 和结构化文档。更新后重新核对 117 条本地链接和 83 个 OpenAPI 内部引用。依赖检查和三个后端包重新构建通过。后端按下列命令复查涉及合并的调用路径。

```sh
node --test --test-isolation=none modules/knowledge/core/test/{daily,processing,structured,table}.test.mjs modules/assistant/core/test/evidence.test.mjs services/ai-api/test/{file-reads,temperature-analysis}.test.mjs
ANALYSIS_TEST_IMAGE=$(docker image inspect -f '{{.Id}}' nexus-analysis:dev) node --test --test-name-pattern '独立 Runner' services/ai-api/test/temperature-analysis.test.mjs
```

第一条命令通过 39 项，未配置镜像时跳过 1 项独立 Runner。第二条使用工单 42 的本地开发镜像补跑该项，通过。再次在 apps/ai-assistant 执行 `pnpm typecheck`、`pnpm build` 和 `node --test --test-name-pattern 结构化文档 test/tasks.test.mjs`，均通过。
