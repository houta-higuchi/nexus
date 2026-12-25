# 20 指定版本的文件处理与等待

## 变更背景

基线 `987ec06`。[工单 20](../../../../.scratch/ai-assistant/issues/20-file-wait.md) 需要衔接文件启动、共享解析与可复核的持久答复，遵循 [ADR 0002](../../adr/0002-evidence.md)。

## 变更内容与范围

Knowledge 按共享范围和版本处理文本，Assistant 保留等待、证据与通知，宿主显式装配隔离的读取和 Worker。同步演示、验收及说明。

## 不涉及范围

不改 IAM、File、ADR 或授权策略，不接入企业资料、私有附件、其他格式、索引或即时解析。

## 影响分析

Knowledge Core 使用工作区已有的 postgres 3.4.7，独立 Schema。默认宿主关闭。按[确认入口](0002-spec.md)做 T10、T12、T16 的工单子集。通过浏览器与公开 HTTP、SSE、任务执行、授权、文件和模型边界做 Integration Test，覆盖固定版本等待、打开原文、共享、独立取消、重启、重复投递、撤权与错误分类。隔离合成资料不能证明真实 File、IAM 委派与下载。

## 最终实施结果

IAM 集成分支 `8dfc502` 中的委派样例仅适用于单记录受控附件，未启用 File 多目录授权。真实 T10 仍为 BLOCKED。

- [Knowledge 测试](../../../../nodejs/modules/knowledge/core/test/processing.test.mjs)从缺少处理入口开始，覆盖并发租约、一次解析、重连、共享范围隔离。未就绪输入最初被误送入解析器，增加独立等待和故障处理后两项通过。
- [API 测试](../../../../nodejs/services/ai-api/test/file-reads.test.mjs)从缺少文件装配和对账入口开始。接入持久任务、原始启动范围与证据登记，重启后可按同一 Run 和证据标识核验版本与行号。两名用户独立取消，重复通知只产生一条未读。等待时撤权的用户没有读取、模型出站和交付。无匹配、错版、解析失败与依赖故障各有独立原因。七项通过。
- [浏览器测试](../../../../apps/ai-assistant/test/tasks.test.mjs)最初访问独立演示模式返回 404。接入受控启动与 Worker 后，测试等待页面显示选中版本再输入，防止登录初始化清空输入。375 像素宽 Chrome 验证等待期间刷新、独立 Worker 重启与打开 v3 第 3 行。
- 真实服务条件缺失，按阶段要求只装配隔离样本。实际确认的是同版源行，不含真实 File 预览与下载，也没有验证完整 T16。

### 合并与验证

合入 `6792f52` 和 `79ab877`，保留反馈与检索装配。沿用 26 的 text.ts 归置文本适配器。静态检查将最初的证据方法 `book.publish` 判作遥测出口，改名 `verifyForStorage` 说明实际用途，未改动检查规则。

Node.js 24.19.0，pnpm 10.33.4。两端分别执行 `pnpm install --frozen-lockfile`，设置 `ASSISTANT_TEST_DB` 指向仅回环可达的临时 PostgreSQL 16。以下命令从 nodejs 执行。

```sh
node scripts/check-deps.mjs
for module in modules/knowledge/core modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -b "$module"
  node_modules/.bin/tsc -p "$module" --noEmit
done
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/{assistant,knowledge}/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

依赖检查与三个受影响包的构建、类型检查均通过。上述 78 项后端测试与遥测检查全部通过，无跳过。文件处理使用临时 PostgreSQL，混合检索回归使用工单 26 的 PGlite 配置。检查本次变更的 Markdown 本地链接 79 条，均可解析。

在 apps/ai-assistant 执行 `pnpm typecheck`、`pnpm build`，均通过。浏览器执行 `node --test --test-concurrency=1 test/*.test.mjs`。
六项 Chrome 回归通过，无跳过。覆盖双用户会话、补充和停止、断线重连、来源校验、离线任务与指定版本原文。
