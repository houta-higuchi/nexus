# 0022 工单 18 从 File Admin 发起提问

## 变更背景

[工单 18](../../../../.scratch/ai-assistant/issues/18-file-launch.md) 基于集成分支 c04e87d。工单 12 已支持合成资料范围，[工单 17](0021-17-file-authorization.md) 的真实授权联调仍为 BLOCKED。File Admin 与 File 公开接口未提供已确认的受信启动契约。

## 变更内容

仅在隔离环境由服务端创建短期启动上下文，验证登录回跳后按用户、应用、期限和逐版本授权固定提问范围。失效时提示重选，生产入口保持关闭。

## 变更范围

Assistant 用例、个人会话 API 装配、回环演示与助手 Vue 应用、测试及相关文档。

## 不涉及范围

不改 IAM、File、File Admin、已批准 ADR 和权限规则。不上传、内嵌、接入企业数据或提供文件检索。真实启动契约及 T10 未交付前不启用跨应用入口。

## 影响分析

复用现有依赖。按[已确认入口](0002-spec.md)，Integration Test 从回环合成来源经登录进入助手，检查桌面和小屏版本、范围和实际提交。通过个人会话 HTTP 与受控模型出站验证过期、跨用户、来源目标错误、失效、撤权与篡改拒绝。不能证明真实 File Admin、SSO 或 File 权限联调。Static Analysis、Build Verification 覆盖受影响包、调用方、应用及文档。

## 最终实施结果

[合成启动](../../../../nodejs/modules/assistant/core/src/launch.ts)使用仅受信进程可调用的签发函数，选择来自固定合成身份。短期标识随机生成，在内存中保存两分钟，最多 1000 条。助手地址只传标识。登录后通过[会话 API](../openapi.yaml)创建并固定范围，快照返回文件名、版本和标识。提问、编辑和追问只能按相同顺序传递选定版本。选择不可确认时关闭提问并提示重选。

- [API 集成测试](../../../../nodejs/services/ai-api/test/launch.test.mjs)从缺少启动接口开始，先接通明确版本选择。测试曾复现换用户仍能创建（201）和撤权后仍能提交（202）。加入身份、应用、期限与逐版本确认后，三项通过。受控模型收到手册 v3 与记录 v1，拒绝路径没有出站。
- [浏览器集成测试](../../../../apps/ai-assistant/test/launch.test.mjs)从合成来源 404 开始，经合成登录核对桌面与小屏、刷新及实际提问。直接传文件标识与版本最初未提示重选，已增加拦截。
- Node.js 24.19.0、pnpm 10.33.4。在 nodejs 和 apps/ai-assistant 分别执行 `pnpm install --frozen-lockfile`。Node 先构建 `pnpm --filter @nexus/ai-api build`，每次变更执行 `node node_modules/typescript/bin/tsc -b services/ai-api` 与 `node --test services/ai-api/test/launch.test.mjs`。前端执行 `pnpm typecheck`、`pnpm build` 和 `node --test --test-concurrency=1 test/*.test.mjs`。OpenAPI 使用 openapi-spec-validator 校验。
- T11 真实联调 **BLOCKED**。File Admin 和受信后端缺少双方确认的短期上下文服务，T10 和真实 SSO 联调尚未通过。按前置条件只在显式开启的回环演示模拟来源页面，未改生产 File Admin。待受信契约和授权就绪后在真实隔离部署重跑三项，合成演示不能替代。

前端类型检查、生产构建和四项 Chrome 集成测试通过。手册 v3、记录 v1 在 1280 和 375 像素视口可见，刷新保留范围，消息与展示一致。直接传文件参数、空标识和换账号时提示重选。

### 合并复验

同步集成分支 `f6b481e`，保留多轮查询计量、维修助手权限和工具发布约束。仅自动范围加载设备和手册工具。按受影响依赖图筛选 Assistant Core 和 AI API，使用单进程串行测试控制内存。在 nodejs 执行以下命令，依赖检查、两个包的独立构建与类型检查、44 项测试均通过。

```sh
pnpm check:deps
pnpm -r --workspace-concurrency=1 --filter '...@nexus/assistant-core' --fail-if-no-match run build
pnpm -r --workspace-concurrency=1 --filter '...@nexus/assistant-core' --fail-if-no-match run typecheck
node --test --test-isolation=none --test-concurrency=1 modules/assistant/core/test/*.test.mjs services/ai-api/test/*.test.mjs
```

在 apps/ai-assistant 复验 `node --test --test-concurrency=1 test/chat.test.mjs test/launch.test.mjs` 两项通过。检查 42 个 Markdown 相对链接、变更目录、OpenAPI 和 Git 空白通过。
