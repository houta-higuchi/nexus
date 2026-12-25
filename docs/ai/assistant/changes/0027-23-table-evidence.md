# 工单 23 表格解析与引用

## 变更背景

基线 `6003713` 已合入文件等待流程。[工单 23](../../../../.scratch/ai-assistant/issues/23-table-evidence.md)要求按版本核对 CSV 原行和 Excel 单元格，区分原始值与公式缓存。

## 变更内容和范围

在 Knowledge 的文件处理入口解析表格并按条件定位证据，为后续计算保留源行和可用值。Assistant 登记定位，合成宿主、助手阅读器与测试沿用已有的等待和核验入口。同步受影响文档。

## 不涉及范围

不执行宏，不访问外部链接，不提供通用公式引擎。不改变授权、索引策略与 ADR，不接入企业文件、旧版 Excel、分析任务和全量统计。

## 影响分析

仅 Knowledge 引入 csv-parse 6.1.0、fflate 0.8.2、saxes 6.0.0、ssf 0.11.2，分别处理字段、压缩目录、XML 结构及单元格格式。解析结果与原文件绑定，按修订隔离。合成身份、授权和模型只能证明隔离场景，真实 IAM 和 File 接入仍为 BLOCKED。

按[确认入口](0002-spec.md)验证 T13 表格子集。Unit Test 经公开解析与源行读取校验编码、引号换行、工作表、原始值、格式、单位、合并和隐藏状态。Integration Test 由 File 合成选择、受控 Worker、会话与浏览器核验指定版本和过滤后的行列，确认缺失、过期缓存的限制，检查批量源行无需向量化。Static Analysis 与 Build Verification 覆盖受影响包、调用方、类型、依赖及文档。

## 最终实施结果

快进到 `d195ef8` 后验证。按[表格说明](../../knowledge/tables.md)使用 `tableParser`、`tableRows` 和 `findTableRow`。授权和队列复用工单 20。工作簿仅读取本地结构，CSV 在内存保留字段并按需投影类型和物理位置。未接入公式引擎和向量模型。

- [解析测试](../../../../nodejs/modules/knowledge/core/test/table.test.mjs)最初缺少公开解析入口，继而不支持 XLSX 和公式。引入原行映射和可靠性核验后，以两张工作表、隐藏行列、日期、合并标题和多种编码验证。带格式的空单元格曾让合并标题被误选作列名，现按非空字段识别。数组公式的后续数值可能仅为缓存，此类工作簿拒绝处理。50 万条 CSV 直接查到第 500001 行，不生成逐行向量。
- [Chrome 验证](../../../../apps/ai-assistant/test/tasks.test.mjs)最初缺少样本选项。接通受控工作簿、CSV 和位置登记后，追问一度匹配隐藏通知，改为核对可见回答和引文。沿用阅读器高亮同版摘录，验证压力表 v2 的 A5:D5、A6:D6 与明细 v7 的 CSV 第 4 行。原始缓存仅在受控解析结果保留，缺失、过期或无法复算时计算值为空，回答显示限制。
- 仅验证隔离合成数据。未接入真实 IAM、File 预览与下载，T10 仍为 BLOCKED。没有对其他格式或完整 T13、T16 作结论。

### 验证方式

Node.js 24.19.0、pnpm 10.33.4。两端运行 `pnpm install --frozen-lockfile`。配置 `ASSISTANT_TEST_DB` 指向专用、仅回环可达的临时 PostgreSQL 16，设置 `OTEL_TRACES_SAMPLER=always_off`，在 nodejs 执行以下检查。

```sh
node scripts/check-deps.mjs
for pkg in modules/knowledge/core modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -b "$pkg"
  node_modules/.bin/tsc -p "$pkg" --noEmit
done
node --test --test-isolation=none modules/knowledge/core/test/*.test.mjs modules/assistant/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

在 apps/ai-assistant 执行 `pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1 test/tasks.test.mjs`。三个后端包及前端的构建、类型与依赖检查通过。93 个后端测试和 3 个 Chrome 测试通过，无跳过。检查 84 条 Markdown 本地链接、77 个 OpenAPI 引用、变更目录和空白。

合入 `b6c78c1` 时保留 Knowledge 的来源同步和表格导出。重跑依赖检查、三个包的 `tsc -b`，通过 `node --test --test-isolation=none modules/knowledge/core/test/*.test.mjs modules/assistant/core/test/*.test.mjs services/ai-api/test/{latest,file-reads}.test.mjs` 复验 32 项。助手应用执行 `node --test --test-name-pattern=Excel test/tasks.test.mjs`，表格引用复验通过。再次检查 86 条 Markdown 本地链接和 78 个 OpenAPI 引用。
