# 0051 工单 47 AI 版本对照评测

## 变更背景

基线 `6ad8b4b` 已有[隔离复跑](0050-46-bad-case-regression.md)。[工单 47](../../../../.scratch/ai-assistant/issues/47-version-comparison.md)要求按 T25 同条件量化版本差异，验证最小宿主可独立更换适配器。

## 变更内容

对已核验的合成手册样本成对复跑，保留实测基线、候选、差异、失败与指标局限。仅装配 Model 的宿主独立构建两种适配器并运行相同用例。

## 变更范围

Node.js Evaluation、AI API、最小宿主及其测试、管理接口、现行说明与本票。

## 不涉及范围

不设未经实验的阈值，不切换生产部署，不迁移服务和数据，不接入真实身份、企业资料、外部模型或价格，不改 ADR 和历史记录。

## 影响分析

复用 46 的管理授权、样本期限及只读执行。最小宿主仅依赖 Model Core 和 Model Contracts 的 workspace 公开入口，不引入外部包。

- Integration Test 按[已确认入口](0002-spec.md)由管理 API 重跑已核验的样本修订，检查尝试、来源、版本、权限、耗时和失败差异。用 Evaluation 的公开入口检查缺测处理，合成结果无法代表生产质量。
- Build Verification 和 Integration Test 独立构建最小宿主，通过 ModelSession 复验两种适配器返回、授权、取消和故障。Static Analysis 核对类型、依赖、文档与契约。

## 最终实施结果

已实现[版本对照](../../evaluation/design.md)与[最小宿主](../../../../nodejs/services/model-probe/src/index.ts)。首次测试发现管理路径返回 404。补充缺测用例后发现无模型尝试被记为零 Token，现返回空值。另验证报告能回读实际试验修订、单价、窗口和截止时限。两种适配器各自在新目录编译，产物只含所选入口和公共宿主。两者均拒绝未授权数据与撤权后的调用，传递调用前和执行中取消，失败与非法返回映射为同一公开异常。

### 受控基线

以下是同步 `2773f40` 后[管理 API 测试](../../../../nodejs/services/ai-api/test/feedback.test.mjs)的一次实际输出，耗时四舍五入至三位小数。实验 `manual-v3-utf8-v1` 使用 E001 第三行核验样本。修订 1 允许两次尝试，修订 2 限一次，两个配置逐对同预算各跑两轮。每档两次因第二轮无额度而失败，仍已找到来源。执行和用量来自 8 个独立 Run 的证据簿与模型账本。路由 `models-1`，计价 `price-1`。

| 观测 | 基线 sample-fast | 候选 sample-pro | 候选减基线 |
| --- | ---: | ---: | ---: |
| 完成率 | 0.5 | 0.5 | 0 |
| 召回率、精确率、引用准确率 | 1 | 1 | 0 |
| 必要陈述覆盖率 | 0.5 | 0.5 | 0 |
| 首段 P50 / P95 毫秒 | 2.653 / 6.461 | 3.391 / 11.471 | 0.738 / 5.010 |
| 总耗时 P50 / P95 毫秒 | 2.657 / 6.470 | 3.401 / 11.491 | 0.744 / 5.021 |
| 输入 / 输出 Token | 3084 / 790 | 3084 / 790 | 0 / 0 |
| 单次成功成本，合成微单位 | 2332 | 4664 | 2332 |

相同的合成应答规则与字节计数，差价来自指定试验单价。仅验证对比流程和计量，耗时随本机负载变化。未设质量、时延与成本阈值，不能判定达标，不执行生产切换。未知费用或缺失首段、Token 等由[缺测用例](../../../../nodejs/modules/evaluation/core/test/feedback.test.mjs)单独验证。

### 验证

在 nodejs 目录使用 Node.js 24.19.0 和 pnpm 10.33.4。为全套宿主测试启用本机回环临时 PostgreSQL 16 和本地开发 Runner 镜像。

```sh
pnpm install --lockfile-only
pnpm install --frozen-lockfile
scope=(--filter '...@nexus/evaluation-core' --filter '@nexus/model-probe' --fail-if-no-match)
pnpm -r "${scope[@]}" list --depth -1
pnpm check:deps
pnpm -r --workspace-concurrency=1 "${scope[@]}" run build
pnpm -r --workspace-concurrency=1 "${scope[@]}" run typecheck
pnpm --filter @nexus/model-probe test
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/evaluation/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

`ASSISTANT_TEST_DB` 指向隔离的临时 PostgreSQL，`ANALYSIS_TEST_IMAGE` 使用 `docker image inspect -f '{{.Id}}' nexus-analysis:dev` 返回的本机标识。测试结束销毁数据库。Evaluation Core、AI API 和 Model Probe 构建与类型检查通过，依赖检查通过。宿主替换 2 项、Evaluation 与 API 及遥测回归 147 项通过，无跳过。四份 Markdown 的 93 条链接有效，OpenAPI 的 109 个本地引用有效，20 个操作标识无重复。

集成同步到 `baf72f8` 后执行 `node_modules/.bin/tsc -b services/ai-api` 和 `node --test --test-isolation=none modules/evaluation/core/test/*.test.mjs services/ai-api/test/feedback.test.mjs`。重建通过，12 项通过，质量与用量基线一致。
