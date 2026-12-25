# 工单 40 全量统计与稳定清单

## 变更背景

基线 `b2d73fe`。[工单 40](../../../../.scratch/ai-assistant/issues/40-stable-manifest.md) 依赖已合入的表格及知识库范围。按 [ADR 0002](../../adr/0002-evidence.md) 独立核对输入版本和当前权限。现有 File 公开接口缺少按授权与截止点冻结的稳定清单，真实联调 BLOCKED。

## 变更内容和范围

Knowledge 消费稳定清单并核对覆盖。受控 AI API 装配固定设备规则，显示截止点、处理口径、可披露的统计和限制。同步相关接口、设计与测试。

## 不涉及范围

不修改 File、IAM、ADR 或真实站点，不使用普通分页、相似候选、模型或动态代码判断总体，不实现工单 42 的探索计算和图表。

## 影响分析

复用已有工作区包与公开入口，不新增依赖。仅显式装配时启用，使用隔离合成数据。按[已确认入口](0002-spec.md)和 [T20](../tasks.md) 通过公开 API 与 Knowledge 入口做 Integration Test，验证双目录重复、版本变化、清单完整性、关键输入、覆盖口径与翻页撤权。不能证明真实 File 冻结语义或 IAM 委派。Static Analysis 和 Build Verification 覆盖受影响包、调用方、依赖及文档。

## 最终实施结果

Knowledge、Tool 与 AI API 独立构建、类型和依赖检查通过，107 项测试通过，无跳过。83 条本地链接、OpenAPI YAML 解析及内部引用、目录和空白检查通过。

[Knowledge 消费端](../../../../nodejs/modules/knowledge/core/src/manifest.ts)按截止点消费唯一文件版本清单，核对页次、总数、有效期和结束标记。[助手 API](../../knowledge/openapi.yaml) 显式装配合成来源，使用与设备工具共用的固定规则。复用已有 Tool 与 Knowledge 包，未引入新的工作区或第三方依赖。

[Integration Test](../../../../nodejs/services/ai-api/test/manifest.test.mjs)从 HTTP 入口验证。首次请求为 404，接通清单后，覆盖口径、缺页、过期和授权异常先后暴露为错误计数、500 或误报完整，补充逐文件核验、分页检查、交付复核与错误映射后 6 项通过。详情见[设计与覆盖口径](../../knowledge/design.md)。

**真实联调 BLOCKED**。当前 File 管理和传输契约不提供冻结版本清单，实际委派和逐版本授权也未接入。合成样本在截止点调用知识库成员计算合并来源，再按固定版本读取表格。它只能证明消费端符合模拟协议。未修改 File 或用普通分页代替清单。

### 复现

在 nodejs 执行，使用 Node.js 24.19.0、pnpm 10.33.4。将 ASSISTANT_TEST_DB 和 NEXUS_R2_TEST_URL 指向专用的回环临时 pgvector/pgvector:pg16 容器，结束后销毁容器。

```sh
pnpm install --frozen-lockfile
pnpm -r --filter '...@nexus/knowledge-core' --filter '...@nexus/tool-core' --fail-if-no-match list --depth -1
node scripts/check-deps.mjs
for pkg in modules/knowledge/core modules/tool/core services/ai-api; do
  node_modules/.bin/tsc -b "$pkg"
  node_modules/.bin/tsc -p "$pkg" --noEmit
done
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/knowledge/core/test/*.test.mjs modules/tool/core/test/*.test.mjs services/ai-api/test/*.test.mjs
```

合入 `c05d68e` 后，执行 `node_modules/.bin/tsc -b services/ai-api` 和 `node --test --test-isolation=none modules/tool/core/test/device.test.mjs services/ai-api/test/manifest.test.mjs`。构建与 14 项测试通过，复核 86 条本地链接和 OpenAPI 内部引用。
