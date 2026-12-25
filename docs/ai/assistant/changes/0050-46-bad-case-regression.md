# 0050 工单 46 失败案例回归

## 变更背景

基线 `83031a9` 已合入[反馈诊断](0020-16-feedback-tracing.md)与[文件回答](0023-19-grounded-answer.md)。[工单 46](../../../../.scratch/ai-assistant/issues/46-bad-case-regression.md)要求通过 T24，把核实的线索转为可重复的发布检查。

## 变更内容

由获准管理员核对实际 Run、证据和合成手册条款，建立有期限的版本化样本。隔离复跑，记录预期、实际与差异。确定性断言决定发布检查结果。

## 变更范围

Node.js Evaluation、AI API 装配与管理契约、集成测试、相关现行文档和工单。

## 不涉及范围

不把用户修正作为预期。不留存原问题，不回放生产数据或调用业务服务，不改生产策略、其他模块实现、ADR 或历史记录。跨配置指标汇总由 47 处理。

## 影响分析

沿用宿主已声明的 Evaluation、Assistant、Knowledge 和 Model 公开入口，不新增依赖。单进程合成环境使用独立账本和执行实例。

- Integration Test 按[已确认入口](0002-spec.md)从会话、SSE、反馈和管理 API 验证授权核验、脱敏和隔离复跑。经 Evaluation 公开发布检查注入错引、越权与错误版本，检查模型评分不能放行。只证明受控合成链路。
- Build Verification 独立构建 Evaluation 与宿主。Static Analysis 检查类型、依赖、契约与文档链接。

## 最终实施结果

通过合成链路的 T24。[集成测试](../../../../nodejs/services/ai-api/test/feedback.test.mjs)先观察到核验和复跑管理入口均为 404，随后发现未知引用仍可通过、相同审核重试产生第二份修订。接入[样本核验和发布检查](../../evaluation/design.md)后，已验证以下行为。

- 由已发布证据回读原行，核实对应手册、行号与温度。诊断读取权不能代替核验权。样本中没有问题、修正和身份标记，合成模板单独标明来源，重复提交复用修订，到期不可复跑。
- 同一授权、输入和预算用 fast 重复两次，与 deep 对照，分别建立新 Run、账本和证据簿。只读手册工具 v1 有效，业务写入零次。预算缩至一次时只产生一次尝试并阻止发布。
- 对实际成功记录分别注入未知与跨执行证据、错行、越权来源、旧版冒充最新、错误温度和额外工具。每项独立失败，模型满分无效。仅返回单次检查记录，不自动更新生产配置。

沿用反馈的进程内生命周期，限合成手册 v3。真实授权、生产资料和供应商模型均未接入，不在本票范围。无新增包。使用 Node.js 24.19.0 和 pnpm 10.33.4，在 nodejs 目录执行如下命令。

```sh
pnpm install --frozen-lockfile
scope='...@nexus/evaluation-core'
pnpm -r --filter "$scope" --fail-if-no-match list --depth -1
pnpm check:deps
pnpm -r --workspace-concurrency=1 --filter "$scope" --fail-if-no-match run build
pnpm -r --workspace-concurrency=1 --filter "$scope" --fail-if-no-match run typecheck
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/evaluation/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

Evaluation 和 AI API 构建、类型和依赖检查通过。上述组合 89 项通过，未设置临时数据库和分析镜像时跳过 21 项。本票反馈与回归全部通过。检查 Markdown 相对链接、目录、OpenAPI YAML 引用与操作标识唯一性。

### 合并集成分支后复验

同步到 `a105fad`。使用仅绑定本机回环的临时 PostgreSQL 16 设置 `ASSISTANT_TEST_DB`，已构建的开发 Runner 镜像提供 `ANALYSIS_TEST_IMAGE`。复验后销毁临时数据库。

```sh
node_modules/.bin/tsc -b services/ai-api
export ANALYSIS_TEST_IMAGE=$(docker image inspect -f '{{.Id}}' nexus-analysis:dev)
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/evaluation/core/test/*.test.mjs services/ai-api/test/{assistant-releases,file-reads,latest,library,tasks,temperature-analysis,feedback,evidence}.test.mjs
```

构建通过，44 项测试通过，无跳过，覆盖前次缺少环境的 21 项及本票反馈、证据与回归。四份 Markdown 的 81 条相对链接、会话 OpenAPI 的 93 个本地引用均有效，17 个操作标识无重复。
