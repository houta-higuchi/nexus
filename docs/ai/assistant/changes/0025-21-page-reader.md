# 21 PDF 与图片的版本核验

## 变更背景

基线 `d195ef8`。[工单 21](../../../../.scratch/ai-assistant/issues/21-pdf-image-reader.md) 要求在[文件等待链路](0024-20-file-processing.md)上阅读页区、核对识别结果，遵循 [ADR 0002](../../adr/0002-evidence.md)。

## 变更内容与范围

Knowledge 接入本地 PDF、PNG、JPEG 解析器，Assistant 持久保留同版本的定位与识别限制，API 和 Vue 阅读器在授权后展示页面及区域。补充隔离演示与格式验证。

## 不涉及范围

不改 IAM、File、授权策略、其他格式或 ADR。不处理视频与压缩包，不调用外部识别或视觉服务。

## 影响分析

复用 05 实验的 Python 3.13、PyMuPDF 1.26.5 与本地 Tesseract 中英文数据。仅限受控合成样本。解析器增加 CPU、内存和预览存储，限制文件、展开尺寸、页数、耗时和输出。无新增跨模块实现依赖。

按[确认的测试入口](0002-spec.md)验证 T13、T15 的本票子集。Unit Test 通过公开解析与证据入口核对阅读顺序、旋转、去重和来源。Integration Test 经 Worker、HTTP、SSE、浏览器从回答打开指定版本区域，注入编号、数值、单位偏差与定位退化，核对提示和结论。合成数据不能证明真实 File/IAM 联调。

## 最终实施结果

- [解析测试](../../../../fast-api/page-reader/test_reader.py)先复现缺少入口、错配 MIME 被接受、通栏标题打乱栏顺序及不可见文字误作原文。接入本机引擎，限制输入和输出，按留白分栏、去重，识别不可见层后 4 项通过。
- [Knowledge 格式测试](../../../../nodejs/modules/knowledge/core/test/pages.test.mjs)从入口缺失开始，验证真实字节、稳定定位及不相关提问。[证据测试](../../../../nodejs/modules/assistant/core/test/evidence.test.mjs)先复现视觉解释可登记为原文，随后验证拒绝与警示。OCR 引擎未提供可校准的逐字置信度，采取保守策略，所有识别数值只允许复核。
- [公开 HTTP 与 SSE](../../../../nodejs/services/ai-api/test/file-reads.test.mjs)先复现缺少预览，接入授权后按原解析指纹获取。对 EOO1、7.5℃、75℉ 注入偏差和非法矩形，检查重启、片段、仅整页提示和撤权拒绝。
- [Chrome 375 像素](../../../../apps/ai-assistant/test/tasks.test.mjs)从合成来源缺少选项开始。首次试图一次选择三份文件，触发现有两份上限，改为分别选择。经独立 Worker 后打开图文手册 v3 第 32 页与 PNG、JPG 原图，核对 75℃、复核提示、摘录、预览解码和高亮范围。页区测试通过。

验证只覆盖本票的隔离数据与受控身份和模型。真实 File 逐版本授权、预览下载和 IAM 委派仍为 BLOCKED，不替代完整 T13、T15 或 T16。

### 复验

使用临时 PostgreSQL 16，设置 `ASSISTANT_TEST_DB`、`OTEL_TRACES_SAMPLER=always_off`。按[进程说明](../../../../fast-api/page-reader/README.md)执行 uv 同步、compileall、unittest 与进程管道。保留 `NEXUS_PAGE_READER`、`TESSDATA_PREFIX` 环境变量。Node.js 24.19.0，pnpm 10.33.4。两端分别 `pnpm install --frozen-lockfile`。

在 nodejs 执行以下命令。

```sh
node scripts/check-deps.mjs
for module in modules/knowledge/core modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -b "$module"
  node_modules/.bin/tsc -p "$module" --noEmit
done
node --test --test-isolation=none modules/{assistant,knowledge}/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

在 apps/ai-assistant 执行 `pnpm typecheck`、`pnpm build` 与 `node --test --test-name-pattern 从同版引用 test/tasks.test.mjs`。

依赖检查、三个受影响包独立构建与类型检查均通过。92 项后端测试与遥测检查通过，未跳过。Vue 类型检查、构建与本票浏览器场景通过。Ruby YAML 解析确认定位字段，检查本次 Markdown 文件中的 97 条本地链接，均可解析。

### 合并复验

合并 `b2d73fe`，保留 25 的来源对账、23 的表格装配与单元格定位。重新安装锁定依赖，复查 103 条本地链接、OpenAPI YAML 解析、依赖规则和前述构建与类型检查，均通过。以下后端 26 项通过，无跳过。

```sh
node --test --test-isolation=none modules/knowledge/core/test/{pages,source-sync,table}.test.mjs modules/assistant/core/test/evidence.test.mjs services/ai-api/test/{file-reads,latest}.test.mjs
```

在 apps/ai-assistant 执行 `node --test --test-name-pattern '从同版引用|从合成 File' test/tasks.test.mjs`。Chrome 下纯文本、PDF 和图片、CSV 和 XLSX 三项均通过，未跳过。
