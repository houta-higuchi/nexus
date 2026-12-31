# 0048 工单 44 个人长期记忆

## 变更背景

[工单 44](../../../../.scratch/ai-assistant/issues/44-personal-memory.md) 基线 `705ea34` 已合入工单 12。普通会话缺少用户明确保存并能在后续会话撤销的偏好。

## 变更内容

Memory 独立维护按主体及助手隔离的显式偏好、来源、修订、开关与遗忘。助手页面提供管理入口。授权会话按模型轮次读取有效偏好，当前指令优先。

## 变更范围

Memory、Assistant 的受信会话范围及上下文、AI API 装配、Vue 助手、相关契约、测试与文档。

## 不涉及范围

自动提取、企业证据、来源撤权与候选流程、真实 IAM、修改 ADR 和既有历史记录。

## 影响分析

新增 `@nexus/memory-core`，由 AI API 引用公开入口。复用已锁定的 postgres 客户端，独立 Schema，无跨模块表依赖。合成演示显式装配，真实站点默认关闭。

## 验证设计

沿用[已确认入口](0002-spec.md)与 [T23](../tasks.md)。Unit Test 从 Memory 公开用例验证当前指令优先、权限、修订及最新有效值。Integration Test 从浏览器、个人会话 HTTP 与受控模型实际出站验证操作、跨用户与助手隔离、临时会话、关闭和遗忘，从 PostgreSQL 适配器验证重启。合成样本不证明真实身份或模型效果。Static Analysis、Build Verification 覆盖类型、依赖、契约、链接和受影响工程构建。

## 最终实施结果

本票合成验收通过。Memory、Assistant、AI API 依赖检查、独立构建和类型检查通过，109 项 Node.js 测试通过。Vue 类型与构建通过，Chrome 首批 11 项通过，另 1 项因未设置解析器跳过。按[页区进程步骤](../../../../fast-api/page-reader/README.md)配置环境后首次补跑 PDF 任务为 unavailable，运行样本解析管道并重新执行 `node --test --test-name-pattern='第 32 页' test/tasks.test.mjs` 通过，合计覆盖 12 项。144 个本地 Markdown 链接及 OpenAPI 校验通过。

### 实施与验证过程

新增[独立 Memory 用例](../../../../nodejs/modules/memory/core/src/index.ts)、[会话接口](../openapi.yaml)和[管理面板](../../../../apps/ai-assistant/src/PersonalMemory.vue)。只接受回答格式、语言、详略三个键的枚举值。当前普通会话固定助手，关闭及清空覆盖个人全部助手。按用户版本原子更新，清空后仍防止旧请求写回。模型每轮读取当前值，按本轮要求和预算过滤。上下文只记修订号，失效修订关联的历史在生成摘录前退出。详见[有效偏好](../../memory/design.md)。

先运行[单元测试](../../../../nodejs/modules/memory/core/test/memory.test.mjs)与[持久化测试](../../../../nodejs/modules/memory/core/test/postgres.test.mjs)，首次缺少公开用例和 PostgreSQL 适配器。接入后验证旧标签页、受限枚举、重启、跨实例失效与并发更新。明确要求不用偏好最初仍会召回，补充本轮排除规则后通过。

[实际请求测试](../../../../nodejs/services/ai-api/test/memory.test.mjs)最初设置返回 404，接入后关闭返回 400。逐项补全管理操作。删除后旧回答仍可进入历史，补充按上下文修订过滤后保留无关联祖先。Chrome 最初找不到个人记忆入口，加入面板后用可访问角色区分选择器和保存按钮，[浏览器测试](../../../../apps/ai-assistant/test/library.test.mjs)通过。

### 复现

使用 Node.js 24.19.0、pnpm 10.33.4。在 `nodejs/` 更新清单并执行 `pnpm install --offline --lockfile-only`。两端分别执行 `pnpm install --frozen-lockfile --offline`。按[后端说明](../../../../nodejs/README.md)设置专用 PostgreSQL 16 回环容器的 `ASSISTANT_TEST_DB`，并设置本机 `nexus-analysis:dev` 的镜像 ID 为 `ANALYSIS_TEST_IMAGE`。在 `nodejs/` 执行以下命令。

```sh
pnpm check:deps
pnpm -r --workspace-concurrency=1 --filter '...@nexus/memory-core' --filter '...@nexus/assistant-core' --fail-if-no-match run build
pnpm -r --workspace-concurrency=1 --filter '...@nexus/memory-core' --filter '...@nexus/assistant-core' --fail-if-no-match run typecheck
node --test --test-isolation=none --test-concurrency=1 modules/{memory,assistant}/core/test/*.test.mjs services/ai-api/test/*.test.mjs
```

在 `apps/ai-assistant/` 执行 `pnpm typecheck`、`pnpm build` 与 `node --test --test-concurrency=1 --test-isolation=none test/*.test.mjs`。在仓库根目录校验本地 Markdown 链接、目录和 `uvx --offline openapi-spec-validator docs/ai/assistant/openapi.yaml`。

### 边界

真实 IAM 联调 **BLOCKED**，缺少应用注册与受信凭据。本票按隔离合成场景验收。普通 Pi 会话按关键词识别常用显示要求，合成模型只返回固定示例。持久文件等待 Worker 仍走独立证据路径。结构化偏好直查，不额外建设索引、缓存或自动提取任务。工单 45 负责候选与来源范围。

### 合并复验

同步集成 `a105fad`，保留重新生成的独立证据、重分析和撤权检查。执行 `node node_modules/typescript/bin/tsc -b modules/memory/core modules/assistant/core services/ai-api`、`node scripts/check-deps.mjs` 及 `node --test --test-isolation=none --test-concurrency=1 modules/{memory,assistant}/core/test/*.test.mjs services/ai-api/test/{memory,assistant,branches,knowledge-scope,comparison,evidence,multi-turn,skills}.test.mjs`，构建、依赖和 47 项测试通过。Vue 类型检查、构建及 `node --test --test-isolation=none --test-concurrency=1 test/{chat,library}.test.mjs` 三项 Chrome 测试通过。复核 149 个本地链接与 OpenAPI 通过。
