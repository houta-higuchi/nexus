Status: ready-for-agent
Blocked by: 08, 33

# 37: 模型管理

**What to build**

管理员配置部署、路由、配额和价格，核对审计与用量。

Phase 3 · 规格用户故事 46、47、48、60、61、62、63 · 验收 T19

**不涉及范围**　财务账单、自动模型训练和绕过数据策略的降级。

## 验收条件

- [x] Integration Test · 按提供方、模型、部署和用途配置主备路由，测试能力后发布，允许用户选择的模型范围与实际调用相符。
- [x] Integration Test · 修改资源池并发、配额和价格，验证限流、用量及价格修订。回滚配置不重写历史计量。
- [x] Integration Test · 普通用户无法管理部署，界面与响应均不回显密钥。停用受限部署后不得回退到未获准目标，配置变更可追溯。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `75000a9`。见[变更及验证记录](../../../docs/ai/assistant/changes/0041-37-model-admin.md)。使用 Node.js 24.19.0、pnpm 10.33.4，在 nodejs/ 执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm check:deps
pnpm -r --workspace-concurrency=1 --filter '...@nexus/model-core' --filter '...@nexus/assistant-core' --fail-if-no-match run build
pnpm -r --workspace-concurrency=1 --filter '...@nexus/model-core' --filter '...@nexus/assistant-core' --fail-if-no-match run typecheck
OTEL_TRACES_SAMPLER=always_off node --test --test-concurrency=1 --test-isolation=none modules/model/core/test/*.test.mjs modules/assistant/core/test/*.test.mjs services/ai-api/test/*.test.mjs
```

在 [AI Admin](../../../apps/ai-admin/README.md) 根目录执行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm typecheck`、`corepack pnpm build`、`node --test --test-concurrency=1 test/*.test.mjs`。

- [模型管理集成测试](../../../nodejs/services/ai-api/test/model-admin.test.mjs) 六项通过。发布后实际调用命中受限部署，向量和重排执行分别受控。紧急停用拦截后续轮次与能力测试。跨用途优先级、并发与配额生效，价格回滚不改写明细。
- [浏览器](../../../apps/ai-admin/test/models.test.mjs) 通过双入口验证普通用户拒绝、模型发布、会话用量、审计、回滚与停用。前端两项通过，后端 127 项通过。构建、类型、依赖、契约与本地链接检查通过。
- 真实 IAM 与供应商联调 **BLOCKED**，缺少注册、授权与供应商配置。仅使用同进程回环演示，未验证跨实例存储。其他回归中 26 项因未提供隔离 PostgreSQL 或 Runner 镜像跳过。

合入 `84b2e20` 后复验模型、记忆、会话、检索与温度分析，38 项通过，独立 Runner 用例跳过。管理端模型 Chrome 测试通过。命令见变更记录。
