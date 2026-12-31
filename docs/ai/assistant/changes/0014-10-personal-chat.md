# 0014 工单 10 首个个人会话

## 变更背景

基线 `ca0c751` 已合入 04、07。[工单 10](../../../../.scratch/ai-assistant/issues/10-personal-chat.md)要在可信登录后打通从个人会话到回答的主路径。

## 变更内容

新增独立 Vue 应用、Assistant 用例与 NestJS 入口，按同源 BFF 登录、授权助手绑定、模型选择、幂等提交、个人快照与受控 SSE 回答联调。同步 OpenAPI 草案。

## 变更范围

仅本票前端、Node.js 业务包与宿主、相应测试、文档、清单与锁文件。

## 不涉及范围

不改 IAM、File、ADR 和旧原型，不实现共享、文件检索、长期记忆、分支编辑、任务控制或跨进程恢复。

## 影响分析

新增 @nexus/assistant-core，使用 Model 契约，由宿主装配受控模型和 Pi。前端独立使用 Vue、Vite、TypeScript、vue-tsc、Playwright Core 和本机 Chrome。依赖 IAM 应用登记、WebGateway 和 AuthServer 会话验证。未接通时仅在隔离回环环境使用合成数据。

按[已确认入口](0002-spec.md)，Integration Test 从浏览器和公开 API 验证 T06 两人隔离、临时会话、助手绑定、双标签并发及刷新，从快照、SSE 和受控模型观察 T04 的分段回答与 T08 的获准模型。替身不能证明真实 IAM、供应商或跨进程恢复。Static Analysis 与 Build Verification 覆盖包边界、类型、链接和构建。

## 最终实施结果

已交付本地合成链路，真实 SSO 联调 BLOCKED。

### 验证步骤与结果

- 在 `nodejs/` 使用 Node.js 24.19.0 和 pnpm 10.33.4，执行 `pnpm install --frozen-lockfile`、`pnpm --filter @nexus/assistant-core build`、`pnpm --filter @nexus/ai-api build`、`pnpm build`、`pnpm typecheck`、`pnpm check:deps` 和 `pnpm test`。基线加本票 44 项通过。新增创建幂等单元测试 1 项，宿主 HTTP 与会话验证集成测试 4 项。
- [宿主测试](../../../../nodejs/services/ai-api/test/assistant.test.mjs)从尚无入口开始，提交最初得到 404，增加接口后并发同参请求取得同一 Run 和输入消息，受控模型只收到一次请求。异参及独立并发请求返回 409。第二用户读取会话、执行或订阅均得到 404。最初向通用助手直接指定深度模式得到 202，改为按助手校验后该模式和未授权的具体模型都返回 403，模型未收到请求。普通会话的写作指令与上一轮输入只出现在本会话追问中。临时会话与普通会话都未接入长期记忆，无法验证未来 Memory 实现。
- [前端浏览器测试](../../../../apps/ai-assistant/test/chat.test.mjs)使用 Google Chrome 与独立回环宿主。Vite 的默认代理改写 Host，登录最初被 CSRF 检查拒绝，保留原始 Host 后可用两个合成账号分别登录。在 `apps/ai-assistant/` 执行 `pnpm typecheck`、`pnpm build`、`pnpm test` 通过。Chrome 在 1280 与 375 像素宽的独立上下文中选助手、模式、临时会话和提问，验证多段回答、双标签同参重试、异参冲突、刷新无 POST 及跨用户拒绝。
- 使用 openapi-spec-validator 检查 [OpenAPI](../openapi.yaml)，并核对 Markdown 相对链接与变更目录。
- **BLOCKED** 当前环境没有已登记的 Assistant 应用、网关站点及配套密钥与证书。未验证实际 AuthServer 登录、跨站点免登与撤权。隔离端口仅加载两名合成用户、固定样本和单进程存储，不能用于生产或证明长期保存与真实模型表现。操作步骤见[运行说明](../../../../apps/ai-assistant/README.md)。

合入 `f79ec46` 后在 `nodejs/` 再次执行 `pnpm install --frozen-lockfile`、`node node_modules/typescript/bin/tsc -b services/ai-api` 和 `node --test --test-concurrency=1 modules/assistant/core/test/personal.test.mjs services/ai-api/test/assistant.test.mjs`，构建和 5 项定向测试通过。前端冻结安装、类型和生产构建复测通过。变更文档共检查 44 个本地链接。
