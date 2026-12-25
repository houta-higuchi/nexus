# 0049 工单 45 记忆范围与遗忘

## 变更背景

[工单 45](../../../../.scratch/ai-assistant/issues/45-memory-retention.md) 基线 `aa4a5d1` 已集成 31 与 44。显式偏好有修订与删除，推断偏好尚无确认和来源范围检查。

## 变更内容

异步提取合成会话的显示偏好候选，保留来源和修订。用户可控制提取并确认或放弃。按当前范围、权限、时效与用户指令过滤模型请求及派生历史。

## 变更范围

Memory、Assistant 及 AI API 装配、助手个人记忆面板、接口、测试和相关文档。

## 不涉及范围

自动发布组织规则，恢复历史授权，企业事实推断，真实 IAM 或 File 接入，改动 ADR 和历史记录。

## 影响分析

复用公开入口、存储和独立 Schema，无新增依赖。仅用合成数据。采用默认关闭提取，来源无法复核时不提供候选及其派生偏好。

## 验证设计

按[已确认入口](0002-spec.md)与 [T23](../tasks.md)，Unit Test 通过 Memory 公开用例与时钟验证到期、失效、删除、优先级和修订。Integration Test 通过个人会话 HTTP、SSE、Chrome 和实际模型请求验证开关、确认、敏感资料、临时会话、分支、范围与撤权。合成响应不证明真实权限与模型效果。Static Analysis 和 Build Verification 覆盖依赖、类型、受影响包、Vue、接口与文档。

## 最终实施结果

[个人记忆](../../memory/design.md)与[管理接口](../openapi.yaml)已接入会话及模型请求。原型只识别“我习惯用表格回答”等单一显示要求，默认关闭提取。进程内异步任务依赖本次成功完成，崩溃或设置竞争时可丢弃。推断偏好自提取起 30 天到期，手动保存无此期限。真实 IAM、File 和资料分级联调 **BLOCKED**，缺少身份与版本授权接入。未接触真实资料。

- [单元验证](../../../../nodejs/modules/memory/core/test/memory.test.mjs)从缺少提取入口、候选缺少期限开始。现保留初始修订，按时钟检查到期，区分停用和物理删除，迟到写入不覆盖新版本。隔离 PostgreSQL 验证开关、来源和跨实例确认。
- [实际请求](../../../../nodejs/services/ai-api/test/memory.test.mjs)最初没有候选，额度等待时停用也会完成外发。接入成功回调、历史与来源授权、出站修订复核后，覆盖临时、关闭、敏感、确认、同范围兄弟分支及缩小范围。检查长历史确实进入早期摘录。切到 A 并撤销 B 后保留独立的 A 祖先和偏好。PGlite 预热旧版、新版手册后再撤销旧版，检查新会话两次实际推理请求均不含旧内容和旧偏好。
- [Chrome 验证](../../../../apps/ai-assistant/test/library.test.mjs)最初找不到自动提取开关。手机尺寸页面现可开启、确认、查看来源、停止提取、停用和删除。

### 验证命令

在 nodejs 和 apps/ai-assistant 分别执行 `pnpm install --offline --frozen-lockfile`，使用 Node 24.19.0 和 pnpm 10.33.4。按[运行说明](../../../../nodejs/README.md)将 `ASSISTANT_TEST_DB` 指向专用回环 PostgreSQL 16，设置 `ANALYSIS_TEST_IMAGE` 为已有开发镜像 ID。在 nodejs 运行以下命令。

```sh
pnpm -r --filter '...@nexus/memory-core' --filter '...@nexus/assistant-core' --fail-if-no-match list --depth -1
for module in modules/memory/core modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -b "$module"
  node_modules/.bin/tsc -p "$module" --noEmit
done
node scripts/check-deps.mjs
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none --test-concurrency=1 modules/{memory,assistant}/core/test/*.test.mjs services/ai-api/test/*.test.mjs
node --test --test-isolation=none services/ai-api/test/memory.test.mjs
```

三个包独立构建、类型及依赖检查通过。首轮 133 项通过，加入预热检索和回环分支用例后复测记忆接口 8 项通过。Vue 应用执行 `pnpm typecheck`、`pnpm build` 和 `node --test --test-isolation=none --test-concurrency=1 test/{chat,library}.test.mjs`。仓库根目录执行 `uvx --offline openapi-spec-validator docs/ai/assistant/openapi.yaml` 并检查文档路径和链接。

Vue 类型和构建、4 项 Chrome 定向验证、OpenAPI 及 6 份文档的 113 条本地链接检查通过。

### 合并复验

同步集成 `75000a9`，保留索引换代与 HTTP 工具改动。重新执行离线锁定安装、`node_modules/.bin/tsc -b services/ai-api`、`node scripts/check-deps.mjs` 与 `node --test --test-isolation=none --test-concurrency=1 modules/memory/core/test/*.test.mjs services/ai-api/test/{memory,branches,comparison,knowledge-scope,retrieval}.test.mjs`，37 项通过。合并后 114 条本地链接有效。
