# 14 持久任务与恢复

## 背景

基线 `2c9e1e82`。03 验证了 Pi 断点，13 的个人会话仍随进程结束丢失任务。按 [ADR 0003](../../adr/0003-execution.md) 实现隔离合成读取。

## 内容与范围

Assistant 自有 PostgreSQL 检查点、共享处理引用、独立 Worker 恢复与授权复核，接入个人会话、任务列表、完成通知和 Vue。同步契约与复现说明。

## 不涉及范围

不接入真实文件、真实 IAM 任务身份、通用工作流、外部模型、站外通知或普通会话全量持久化。

## 影响分析

Assistant Core 新增 PostgreSQL 客户端 postgres。显式装配时需要独立数据库与迁移，默认入口保持关闭。按[已确认入口](0002-spec.md)做 T03、T06 Integration Test。通过 HTTP 与 Worker 的公开处理、通知、授权和模型边界验证独立取消、登记、重入、失租、补充、错误和撤权。Vue 浏览器关闭页面，重启 Worker，从任务页返回并核对唯一通知。测试使用临时 PostgreSQL 和合成身份，不能证明真实委派或资料访问。

## 最终实施结果

合成路径通过三项工单验收，Vue 类型、构建和四项 Chrome 测试通过。

### 实施与测试过程

- Assistant Core 新增 `postgres@3.4.7`。只在显式演示下使用隔离 PostgreSQL 16 的 `assistant` Schema。登记只读计划和共享处理引用后，Worker 复核身份、额度、补充条件与版本，恢复原调用。通过 `continueRead` 重建新 Pi Agent 的工具历史。默认入口保持原状。
- [任务集成测试](../../../../nodejs/modules/assistant/core/test/tasks.test.mjs)从缺少 `openReadTasks`、未复核主体及缺共享处理入口开始。重开连接，已完成的 A 不重复读取。补充令旧租约失效，旧答复迟到不能覆盖新结果。两名用户共享两项处理，仅登记 A 和 B 各一份。取消其中一人不影响另一人。通知确认后重复投递不再产生未读。另覆盖缺参数、错版本、预算和失败分类。
- [API 测试](../../../../nodejs/services/ai-api/test/tasks.test.mjs)初次重启后找不到运行记录。接入恢复后验证命令、幂等提交、单活跃限制、任务归属及撤权后的访问控制。[Pi 测试](../../../../nodejs/packages/agent-runtime/test/continue.test.mjs)观察完整的同批结果、原调用标识与新补充在一次续答中生效。
- [Chrome 测试](../../../../apps/ai-assistant/test/tasks.test.mjs)最初看不到等待状态。联调发现 204 确认已读响应被当成 JSON 解析，阻断返回会话。改为直接处理空响应后，在 375 像素宽页面验证关闭页面、终止独立 Worker、重启对账、重复唤醒和未读确认。站内通知按 Run 展示一条，回到原会话仅有一份答复。
- 实施范围限于受信调用计划与合成阅读，不恢复普通会话历史或正在执行的模型内部状态。真实 IAM 任务身份与 File 授权联调仍为 BLOCKED，不能由合成身份替代。失租约束仅保证有效提交，不承诺已经发出的模型请求不计费。

### 验证命令

Node.js 24.19.0、pnpm 10.33.4。临时 Docker PostgreSQL 16 仅暴露在回环随机端口，设置 `ASSISTANT_TEST_DB`。两端独立执行 `pnpm install --frozen-lockfile`。

在 `nodejs/` 执行 `pnpm check:deps`。首次发现运行记录与检查点之间的类型循环，将公用进度类型归到执行记录后通过。运行以下命令，覆盖 Assistant Core、Agent Runtime、Tool Core 与 ai-api 的独立构建、类型检查和 61 项自动化测试，全部通过，无跳过。

```sh
for step in build typecheck test; do
  pnpm -r --workspace-concurrency=1 --filter '...@nexus/assistant-core' --filter '...@nexus/agent-runtime' --fail-if-no-match run "$step"
done
```

在 `apps/ai-assistant/` 执行 `pnpm typecheck`、`pnpm build` 与 `node --test --test-concurrency=1 test/*.test.mjs`。按功能目录检查变更记录，逐个解析本次 Markdown 相对链接与 OpenAPI YAML 的本地引用。

### 合入集成分支后的复验

合入 `4609449`，保留 18 的来源校验和 19 的证据投影，任务列表同时按当前可用助手过滤。重新按锁文件安装，执行 `node scripts/check-deps.mjs`、`tsc -b services/ai-api`、Assistant Core 与 ai-api 的 `tsc -p <目录> --noEmit`，均通过。执行 `node --test --test-concurrency=1 modules/assistant/core/test/*.test.mjs services/ai-api/test/{tasks,launch,controls,evidence}.test.mjs`，18 项通过，无跳过。变更文档 90 条相对链接与 OpenAPI YAML 本地引用通过。

在 Vue 应用重跑类型检查、生产构建与全部 5 项 Chrome 集成测试，均通过，无跳过。

合入 `7250f8b` 后保留知识库授权与恢复入口。指定知识库仍走原有授权路径，持久计划不接管。复跑 `tsc -b services/ai-api`、`node --test --test-concurrency=1 services/ai-api/test/{tasks,knowledge-scope}.test.mjs` 和 Vue 应用的 `node --test --test-concurrency=1 test/{chat,tasks}.test.mjs`，4 项后端、2 项 Chrome 均通过。复查 94 条相对链接与 OpenAPI 本地引用均通过。
