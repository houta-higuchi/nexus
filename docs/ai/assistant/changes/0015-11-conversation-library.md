# 0015 工单 11 个人会话管理

## 变更背景

基线 `6792f526` 已合入工单 10。[工单 11](../../../../.scratch/ai-assistant/issues/11-conversation-library.md)要求用户能在刷新后找回、整理与删除自己的会话。

## 变更内容与范围

在 Assistant 用例、NestJS HTTP 入口、Vue 个人助手及对应契约与测试中接入自动标题、重命名、置顶、归档、本人标题与正文检索和删除。对显式装配的 PostgreSQL 合成宿主保存会话历史与管理状态。

## 不涉及范围

不做共享、管理员代读、跨助手迁移、生产留存期限决策、真实 IAM 与 File 对接，不删除共享处理资源或独立审计记录。

## 影响分析

沿用 Assistant 自有 Schema、postgres 客户端与现有前端依赖。默认单进程合成宿主保持免数据库。合成样本采用零留存删除，执行中先停止或等待结束。重新检查当前权限后才投影标题和片段。

按[已确认入口](0002-spec.md)进行 T06 Integration Test。通过公开 HTTP 与 Chrome 合成 BFF 验证两个主体、同词搜索、刷新后管理状态、旧链接、撤权、删除与持久宿主重启。仅覆盖隔离样本，不证明真实授权与生产留存。Static Analysis 和 Build Verification 检查类型、依赖、契约、链接和构建。

## 最终实施结果

在 [Assistant](../../../../nodejs/modules/assistant/core/src/library.ts) 中，默认标题来自首问。搜索对有权查看的提问、补充和已投影回答做字面匹配，片段链接带分支末端。管理命令按请求标识去重，置顶和归档分别保存。浏览器打开[历史会话](../../../../apps/ai-assistant/src/ConversationLibrary.vue)时重新请求当前可见数据。

显式装配持久读取时复用工单 14 的连接与迁移。新增[会话和回答表](../../../../nodejs/modules/assistant/core/src/history.ts)，旧读取检查点可补齐会话。仅支持单 API 进程写入。普通轮次成功提交终态后可再次读取已投影文本、分支和原始引用。未提交轮次、队列、登录态和 SSE 回放窗口不恢复。合成策略不设置删除等待期，删除时同一事务移除本人任务与消息，保留共享处理。默认回环演示依然使用内存。

### 验收与复现

- [HTTP 集成测试](../../../../nodejs/services/ai-api/test/library.test.mjs)最初列表、变更、删除均返回 404。接入后同关键词的两个主体只能查到自己的片段。重命名、归档和置顶支持重试。知识库撤权隐藏整个会话，恢复后重新检查。最初重启无法通过正文找到已改名的合成手册会话，旧检查点也没有标题。接入 PostgreSQL 16 和迁移后 5 项均通过，覆盖重启、原始引用、删除后重启、拒绝删除等待任务及共享处理保留。
- [浏览器集成测试](../../../../apps/ai-assistant/test/library.test.mjs)最初找不到历史入口。接入后桌面和 375 像素宽的 Chrome 使用不同合成账户，通过同源 BFF 登录，验证标题与回答搜索、重命名、置顶切换、归档、刷新、点击返回、他人访问、删除与旧链接拒绝。
- 在两个工作区分别执行 `pnpm install --frozen-lockfile`。使用 Node.js 24.19.0、pnpm 10.33.4，`ASSISTANT_TEST_DB` 指向仅绑定回环的临时 PostgreSQL 16。后端先在 `nodejs/` 执行 `pnpm --filter @nexus/ai-api build` 和 `node --test services/ai-api/test/library.test.mjs`。前端在 `apps/ai-assistant/` 执行 `pnpm typecheck`、`pnpm build`、`node --test test/library.test.mjs`，均通过。
- BLOCKED 真实 IAM 应用登记、File 数据授权与生产留存策略尚未接通。隔离数据验证只覆盖工单 11，不代表 T06 其他故事或工单 31 的真实授权全链路验收。

### 回归

在 `nodejs/` 运行 `node scripts/check-deps.mjs`，分别对 `modules/assistant/core`、`services/ai-api` 执行 `node node_modules/typescript/bin/tsc -b <目录>` 和 `node node_modules/typescript/bin/tsc -p <目录> --noEmit`，均通过。为降低内存占用，使用 `node --test --test-concurrency=1 --test-isolation=none modules/assistant/core/test/*.test.mjs services/ai-api/test/*.test.mjs` 串行回归，64 项通过，无跳过。

在 `apps/ai-assistant/` 执行 `node --test --test-concurrency=1 test/*.test.mjs`，6 项 Chrome 测试通过，无跳过。核对本次 90 个 Markdown 相对链接、OpenAPI YAML 的本地引用和 15 个唯一操作标识、变更目录以及空白检查。

合入 `6003713`，沿用工单 20 的执行标识和来源复核，恢复读取任务时同时保留分支顺序和启动选择，普通轮次只保存实际引用的来源。执行 `pnpm install --offline --frozen-lockfile`、`node node_modules/typescript/bin/tsc -b services/ai-api`，随后 `node --test --test-concurrency=1 --test-isolation=none modules/assistant/core/test/*.test.mjs services/ai-api/test/{library,tasks,file-reads,launch,evidence,knowledge-scope}.test.mjs` 共 27 项通过，无跳过。再次核对 99 个相对链接、OpenAPI 本地引用和空白检查。
