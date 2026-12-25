# 30 私有附件问答

## 变更背景

基线 `84b2e20`。[工单 30](../../../../.scratch/ai-assistant/issues/30-private-attachments.md) 依赖 [20](0024-20-file-processing.md)。File 受控附件未接通，必须关闭本地入口。

## 变更内容与范围

AI 助手输入区明确说明不可上传，阻止携带文件的拖放和粘贴。仅用隔离合成资料验证 AI 侧受控附件、固定版本问答、核验、复用和到期。更新当前说明和工单。

## 不涉及范围

不改 IAM、File、架构决策或生产接口，不上传真实文件，不使用共享目录，不发布为企业资料，不导出报告。

## 影响分析

沿用 [ADR 0002](../../adr/0002-evidence.md) 和现有启动、任务、解析与证据边界，无新增依赖。按[已确认入口](0002-spec.md)和 [T10、T11](../tasks.md) 做 Integration Test。Chrome 验证关闭入口与普通提问，隔离测试通过受控 File 替身及真实 Assistant HTTP、SSE 与 Worker 验证版本、双用户、撤权与清理。替身不证明真实 File 的存储、搜索、索引和生命周期策略。另做 Static Analysis 和 Build Verification。

## 最终实施结果

**真实 T10、T11 仍为 BLOCKED**。只读核对主分支 `5448426` 的 File [传输](../../../file/upload/openapi.yaml)、[组织](../../../file/organization/openapi.yaml)和[预览](../../../file/explorer/openapi.yaml)，以及 IAM 集成 `452a5f4`。IAM 33 只实现隔离报告委派，43 验证指定文件 ID 的工作台迁移，均未交付 AI 私有附件用途和生命周期。没有独立 File 分支。真实创建、版本读取、下载、到期清理、企业搜索和默认入库需在受控契约及用户委派接通后重跑，保留全部验收项未勾选。

### 隔离验证

- [Chrome 测试](../../../../apps/ai-assistant/test/attachments.test.mjs)先复现缺少关闭说明，输入区接入组件后确认桌面和 375 像素窗口均无文件选择器，拦截文件拖放与含文件的粘贴，纯文本仍可发送。实际应用和默认演示没有上传回调或附件 HTTP 路由。
- 只有独立测试页通过 Playwright 父进程向[合成适配器](../../../../nodejs/services/ai-api/test/attachments.mjs)传入固定样本。补齐测试回调前无法选文件。三种输入均通过真实 Assistant API、PostgreSQL 任务和 Worker 核验 v1 第 2 行的 69℃。测试仅用林舟作为合成提交者，通过既有启动上下文绑定版本。
- 增加复用场景时替身起初不认识该操作。接通后陈晨读取会话、任务快照、SSE、引用均为 404，复用标识为 403。替身只向本人返回对应版本字节。两名用户均获准的文本规则只解析到普通对照文件，未将临时附件纳入 Knowledge 候选。
- 以父进程模拟 File 到期，撤回原件并删除对应解析副本。本人不能再复用、核验或回放，任务列表和会话搜索隐藏相关结果，已建的另一会话同样拒绝读取。历史记录依靠重新鉴权限制交付，未物理删除任务和会话。[处理测试](../../../../nodejs/modules/knowledge/core/test/processing.test.mjs)从缺少清理能力开始，确认清理不影响其他范围，处理中被清理的版本无法写回。

### 复现

Node 24.19.0、pnpm 10.33.4。两端各执行 `pnpm install --frozen-lockfile`。使用专用回环 PostgreSQL 16 的 `ASSISTANT_TEST_DB` 和 `OTEL_TRACES_SAMPLER=always_off`。按[页区说明](../../../../fast-api/page-reader/README.md)执行 `uv sync --frozen --offline` 并设置 `NEXUS_PAGE_READER` 和 `TESSDATA_PREFIX` 供回归使用。以下命令在 nodejs 执行。

```sh
pnpm -r --filter '...@nexus/knowledge-core' --fail-if-no-match list --depth -1
pnpm --filter @nexus/knowledge-core build
pnpm --filter @nexus/ai-api build
pnpm check:deps
pnpm -r --workspace-concurrency=1 --filter '...@nexus/knowledge-core' --fail-if-no-match run typecheck
node --test --test-isolation=none modules/knowledge/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

在 apps/ai-assistant 执行 `node --test test/attachments.test.mjs`，Chrome 两项通过。执行 `pnpm typecheck`、`pnpm build` 均通过。

Knowledge Core 与 AI API 构建、类型检查、依赖检查均通过。后端首轮通过 158 项，跳过一项未设镜像的独立 Runner 用例。按后端说明执行 `ANALYSIS_TEST_IMAGE=$(docker image inspect -f '{{.Id}}' nexus-analysis:dev) node --test --test-name-pattern 'HTTP 经独立 Runner' services/ai-api/test/temperature-analysis.test.mjs`，该项补跑通过。

### 合并复验

合入 `2773f40` 后，在 nodejs 执行 `pnpm --filter @nexus/ai-api build`、`pnpm --filter @nexus/ai-api typecheck`、`pnpm check:deps` 和 `node --test --test-isolation=none modules/knowledge/core/test/{processing,membership}.test.mjs services/ai-api/test/{file-reads,launch,model-admin}.test.mjs`，检查通过，30 项测试通过。apps/ai-assistant 执行 `node --test --test-concurrency=1 test/{attachments,launch}.test.mjs`，Chrome 三项通过。四份文档的 79 条本地链接可解析。
