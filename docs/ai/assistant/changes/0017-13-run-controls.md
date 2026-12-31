# 0017 工单 13 执行过程控制

## 变更背景

基线 `a839173` 已合入 10。个人会话缺少控制和自动断线恢复，按[工单 13](../../../../.scratch/ai-assistant/issues/13-run-controls.md)验证 T04 和 T06 的相关行为。

## 变更内容

在个人会话接入 Pi 安全边界补充、按序追问和取消。以授权快照、水位和有限事件窗口恢复订阅，Vue 提供操作及状态反馈。

## 变更范围

仅 Assistant 用例、API 宿主、Vue 助手及对应测试、文档和工单。

## 不涉及范围

不改 ADR、IAM、File、原型，不接入跨进程检查点、文件解析队列或真实资料。

## 影响分析

沿用现有 Pi、Model、NestJS、Vue 和 Chrome 环境，无新增依赖。按[已确认入口](0002-spec.md)从浏览器验证命令交互与断线恢复，从公开 HTTP、SSE、受控模型和工具端口验证补充轮次、队列顺序、授权、幂等、事件水位和终态竞态。仅证明合成环境下的单进程行为。另做类型、依赖、链接和构建检查。

## 最终实施结果

在 Node.js 24.19.0 和 pnpm 10.33.4 环境，前后端分别执行 `pnpm install --frozen-lockfile`。无新增依赖。按计划交付单进程合成路径，真实 SSO 联调沿用工单 10 的 BLOCKED，缺已登记站点、凭据及证书。未接入真实模型、企业资源或后台任务身份。

- 在 `nodejs/` 运行 `pnpm check:deps`，使用 `pnpm -r --filter '...@nexus/assistant-core' --fail-if-no-match run` 分别执行 `build`、`typecheck` 和 `test`，覆盖 Assistant 与 ai-api。通过 [6 项控制测试](../../../../nodejs/services/ai-api/test/controls.test.mjs)。起初缺少命令路由，补充返回 404。随后验证补充生效于 Pi 下一轮，合并同轮条件消除多余调用，排队时保留条件，跨主体访问拒绝。追问启动前授权过期时未发起模型调用。取消已传至受控模型和工具，迟到结果未写入或重开任务，后续排队项继续执行。失效游标由返回 200 修正为 410，快照水位之后可继续订阅。
- 在 `apps/ai-assistant/` 运行 `pnpm typecheck`、`pnpm build` 和 `pnpm test`。新增 [Chrome 集成测试](../../../../apps/ai-assistant/test/controls.test.mjs)以 375 像素宽操作真实页面，验证替换过期回答、排队两问和停止回执与终态。模拟重复 SSE 片段及 410 后，原生 EventSource 新建连接缺水位，改用 fetch 按协议读取单行 JSON，观察到两次按水位 1 续订，旧片段被快照清除。
- 使用 openapi-spec-validator 检查 [OpenAPI](../openapi.yaml)，核对变更目录、Markdown 相对链接及空白。

合入 `35f73cb` 后保留工单 12 的分支及资料范围复核，排队追问沿用所选范围并指向前一成功回答。因主机负载高，采用串行定向复测。在 `nodejs/` 执行 `pnpm install --frozen-lockfile`、`pnpm --filter @nexus/ai-api build`、`node --test --test-isolation=none --test-concurrency=1 modules/assistant/core/test/*.test.mjs services/ai-api/test/{assistant,controls,branches}.test.mjs`，16 项通过。在前端运行类型检查、构建及 `node --test --test-concurrency=1 test/controls.test.mjs`，2 项通过，含队列继承“仅 A”。OpenAPI 与 29 个本地链接复验通过。
