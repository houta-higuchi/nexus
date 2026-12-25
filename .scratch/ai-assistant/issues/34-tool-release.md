Status: ready-for-agent
Blocked by: 33

# 34: 工具发布与生命周期

**What to build**

测试、绑定、发布、停用和回滚，旧实例不能覆盖停用。

Phase 3 · 规格用户故事 49、52、53、54 · 验收 T17

**不涉及范围**　HTTP 导入、通用工作流引擎与高风险写操作。

## 验收条件

- [x] Integration Test · 管理员测试工具后授权绑定维修助手并启用，同一会话下一次请求可发现新版本，未绑定助手和无权用户不可调用。
- [x] Integration Test · 滚动发布时新旧实例共存，权限扩大和不兼容更新须重新审核。回滚只选择实际可用版本，记录发布人与修订。
- [x] Integration Test · 紧急停用后，已发现工具的后续执行被拒绝。旧实例重启、心跳和重新登记均不能覆盖停用。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `2fee49b`，会话联调前快进到 `c04e87d`。参见[变更记录](../../../docs/ai/assistant/changes/0038-34-tool-releases.md)、[发布接口](../../../docs/ai/tool/openapi.yaml)与[本地验证方式](../../../docs/ai/tool/design.md)。在 [nodejs](../../../nodejs/README.md) 中使用 Node.js 24.19.0 和 pnpm 10.33.4。

```sh
pnpm install --frozen-lockfile
pnpm check:deps
pnpm -r --filter '...@nexus/tool-core' --filter '...@nexus/assistant-core' --workspace-concurrency=1 --fail-if-no-match run build
pnpm -r --filter '...@nexus/tool-core' --filter '...@nexus/assistant-core' --workspace-concurrency=1 --fail-if-no-match run typecheck
node --test --test-concurrency=1 modules/{tool,assistant}/core/test/*.test.mjs services/ai-api/test/*.test.mjs
```

在 [apps/ai-admin](../../../apps/ai-admin/README.md) 应用目录执行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm test`、`corepack pnpm typecheck` 和 `corepack pnpm build`。

- [管理与会话](../../../nodejs/services/ai-api/test/tool-release.test.mjs)通过两个 NestJS 宿主和受控模型观察下一次 Pi 请求。维修助手同一会话依次无工具、调用版本 1、调用版本 2、停用后无工具。未绑定助手、未授权用户不可调用。风险和必填参数变化后拒绝直接发布，回滚目标失联不切换，修订历史保留管理主体。
- [单机滚动验证](../../../nodejs/modules/tool/core/test/stop.test.mjs)分别打开独立登记连接，验证当前版本停用后拒绝旧声明，以及心跳过期、重启、重放部署、过期修订和回滚。
- [浏览器](../../../apps/ai-admin/test/tools.test.mjs)经回环 BFF 登录，验证管理员测试、绑定、启用、回滚和紧急停用，普通助手账号无权管理。

Tool、Assistant、AI API 独立构建、类型和依赖检查通过，46 项后端测试通过。AI Admin 类型、构建和 Chrome 测试通过。

真实 IAM **BLOCKED**，尚无 AI Admin 应用注册与授权凭据。仅使用隔离合成身份和业务数据，未验证生产数据库或多机部署。HTTP 工具归工单 35。

合入工单 15（`2c9e1e8`）后复用每轮发现回调。工作区执行 `node node_modules/typescript/bin/tsc -b services/ai-api`、`node scripts/check-deps.mjs` 与 `node --test --test-concurrency=1 modules/{tool,assistant}/core/test/*.test.mjs services/ai-api/test/{admin,multi-turn,tool-release}.test.mjs`，21 项通过。复跑 AI Admin 的 `corepack pnpm test`，Chrome 发布场景通过。
