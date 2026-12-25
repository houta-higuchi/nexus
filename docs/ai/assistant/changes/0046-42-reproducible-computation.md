# 工单 42 可复核的数据计算

## 变更背景

基线 `551520b`。按[工单 42](../../../../.scratch/ai-assistant/issues/42-reproducible-computation.md)和 [ADR 0002](../../adr/0002-evidence.md)、[ADR 0003](../../adr/0003-execution.md)，把表格源行、稳定清单与独立开发 Runner 接入同一条可核验路径。

## 变更内容和范围

Knowledge 按版本和日期准备合成设备日温度样本。Assistant 对明确问题发起探索性平均值计算，独立核对覆盖和数值，按权限交付结果、代码与受控图表。AI API 显式装配已有分析工具、清单与授权端口。同步契约、设计与自动化验收。

## 不涉及范围

不改业务超温规则，不开放任意代码、图表或报告文件导出，不更改 IAM、File、隔离机制和 ADR。重试、增量重算和跨重启复用留给工单 43。

## 影响分析

复用现有工作区依赖。仅在隔离合成环境显式启用。真实 IAM 委派、File 清单和生产隔离尚未接通。按[已确认入口](0002-spec.md)验证 [T22](../tasks.md) 本票范围。

- Unit Test 从公开表格与计算输入入口核对 R5 完整、缺行、日期边界、单位、源行、公式及精度。不能验证真实文件授权。
- Integration Test 从助手 HTTP 入口发起问题，经过稳定清单与受控工具，验证独立复算、图表及读取时撤权。通过专用镜像运行隔离计算，故障注入只验证拒绝路径。不能证明生产内核隔离。
- Static Analysis 与 Build Verification 覆盖受影响包及调用方的类型、依赖、构建和文档。

## 最终实施结果

Knowledge、Assistant、AI API 构建、类型和依赖检查通过。124 项自动化测试通过，无跳过，含 3 项日样本用例与 6 项计算接口用例。专用开发镜像完成两次实际隔离计算，检查无残留容器。105 条 Markdown 本地链接、OpenAPI YAML 解析及 6 个内部引用、目录和空白检查通过。

### 实施与复现

快进至 `f03c7f1` 后复验。新增 [Knowledge 日样本准备](../../../../nodejs/modules/knowledge/core/src/daily.ts)与 [Assistant 复核和登记](../../../../nodejs/modules/assistant/core/src/analysis.ts)。[调用适配器](../../../../nodejs/services/ai-api/src/temperature-analysis.ts)以公开 Tool 目录调用工单 41，Runner 只接收日期序号和温度整数，输入明细留在受信端。见[接口](../../sandbox/openapi.yaml)与[示例](../../sandbox/design.md)。

- [Unit Test](../../../../nodejs/modules/knowledge/core/test/daily.test.mjs)先暴露未提供公开入口、无 Excel 复算支持、超出精度仍参与及空表被排除等问题。固定区间和格式后验证 CSV 物理行与 Excel 缓存一致、过期和缺测。
- [Integration Test](../../../../nodejs/services/ai-api/test/temperature-analysis.test.mjs)最初 HTTP 返回 404。接入清单和 Runner 后，漏报覆盖仍返回 201，补充复算校验后拒绝错行和错值。新增图表入口并逐次检查主体、操作权限和每个输入版本。禁止请求和计算输出夹带图表配置。
- 使用专用开发镜像 `sha256:ceb4accd9fcd…` 经受信管道复算相同问题。缺 1 天返回已收到的均值 21.51℃，覆盖 2/3，补齐后为 10℃ 和 3/3。图表仅采用服务端生成的 ECharts 折线，暂不接收 PNG。以小表 JSON 保持工单 41 的输入协议，未接入 Parquet 或真实站点。
- 真实身份委派、逐文件授权和冻结清单联调 **BLOCKED**。该开发样例只覆盖固定问题与设备日温度数据，不能证明生产安全，也不覆盖工单 43 的重试、持久化与增量计算。

使用 Node.js 24.19.0、pnpm 10.33.4。在 fast-api/page-reader 执行 `uv sync --frozen` 并按[本地解析说明](../../../../fast-api/page-reader/README.md)设置 NEXUS_PAGE_READER 与 TESSDATA_PREFIX。按[开发 Runner](../../../../fast-api/runner-probe/README.md)准备核准镜像。设置 ASSISTANT_TEST_DB 及 NEXUS_R2_TEST_URL 指向专用临时 pgvector/pgvector:pg16 实例，仅绑定回环地址，测试后销毁。以下命令在 nodejs 目录执行。

```sh
pnpm install --frozen-lockfile
pnpm -r --filter '...@nexus/knowledge-core' --filter '...@nexus/assistant-core' --fail-if-no-match list --depth -1
node_modules/.bin/tsc -b modules/knowledge/core modules/assistant/core services/ai-api
export ANALYSIS_TEST_IMAGE=$(docker image inspect -f '{{.Id}}' nexus-analysis:dev)
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/knowledge/core/test/*.test.mjs modules/assistant/core/test/*.test.mjs services/ai-api/test/*.test.mjs
node scripts/check-deps.mjs
for pkg in modules/knowledge/core modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -p "$pkg" --noEmit
done
```
