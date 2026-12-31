Status: ready-for-agent
Blocked by: 34

# 35: HTTP 工具动态接入

**What to build**

导入受信 OpenAPI 操作并从助手调用指定投影。

Phase 3 · 规格用户故事 51、52、53、55、56 · 验收 T17

**不涉及范围**　任意 URL 访问、自动开放整份 API 或业务写入。

## 验收条件

- [x] Integration Test · 从受信服务导入 OpenAPI，明确选择只读操作、默认参数、凭据引用和结果投影，测试后仅发布该操作。
- [x] Integration Test · 在受控助手请求中查询设备，目标服务收到最小授权范围和映射参数，模型仅得到允许的字段及来源，不能指定其他目标、重定向或凭据。
- [x] Integration Test · 变更上游 Schema 只提示差异，未审核字段不自动开放。超时、部分成功和拒绝按工具协议分别呈现。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `fce02a7`，见[功能变更记录](../../../docs/ai/assistant/changes/0039-35-http-tools.md)、[管理接口](../../../docs/ai/tool/openapi.yaml)和[约束及联调说明](../../../docs/ai/tool/design.md)。Node 24.19.0，pnpm 10.33.4。在 [nodejs](../../../nodejs/README.md) 执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm check:deps
pnpm -r --workspace-concurrency=1 --filter '...@nexus/tool-core' --fail-if-no-match run build
pnpm -r --workspace-concurrency=1 --filter '...@nexus/tool-core' --fail-if-no-match run typecheck
node --test --test-concurrency=1 --test-isolation=none modules/tool/core/test/*.test.mjs services/ai-api/test/*.test.mjs
```

在 [apps/ai-admin](../../../apps/ai-admin/README.md) 应用根目录执行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm test`、`corepack pnpm typecheck` 和 `corepack pnpm build`。

[Chrome 场景](../../../apps/ai-admin/test/tools.test.mjs)通过，管理员可在移动宽度选择查询、凭据引用、条数及字段并测试审核发布。[回环 Integration Test](../../../nodejs/services/ai-api/test/http-tools.test.mjs)五项全部通过，覆盖默认拒绝、设备范围、已发布操作的 Pi 出站投影、重定向、拒绝、部分结果、超时及接口差异。两包 106 项通过，23 项非本票 PostgreSQL 与 Runner 回归因未配置环境跳过。构建、类型与依赖检查通过。生产 IAM 委派和真实业务接口 **BLOCKED**，无可用凭据。
