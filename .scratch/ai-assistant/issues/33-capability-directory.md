Status: ready-for-agent
Blocked by: 09

# 33: AI Admin 能力目录

**What to build**

登录 AI Admin 区分已登记、开放、当前可用及原因。

Phase 3 · 规格用户故事 49、50、52 · 验收 T17、T19

**不涉及范围**　任意用户资料访问、工作流设计器或正式发布操作。

## 验收条件

- [ ] Integration Test · 管理员单独登录 AI Admin，普通助手用户访问页面或直接请求管理操作均被拒绝。
- [x] Integration Test · 部署合成设备查询，目录展示来源、修订、健康实例、最近登记时间、风险和助手范围。同版同摘要重放不新增定义，同版异摘要拒绝覆盖。
- [x] Integration Test · 让工具处于待启用、已开放但实例失联和可调用三种状态，管理员能看见对应原因，管理页面不泄漏凭据。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `f79ec46`。见[实施记录](../../../docs/ai/assistant/changes/0037-33-capability-directory.md)和[目录契约](../../../docs/ai/tool/openapi.yaml)。先在 [nodejs](../../../nodejs/README.md) 中执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/tool-core build
pnpm --filter @nexus/ai-api build
pnpm check:deps
pnpm --filter @nexus/tool-core typecheck
pnpm --filter @nexus/ai-api typecheck
node --test --test-concurrency=1 modules/tool/core/test/*.test.mjs services/ai-api/test/*.test.mjs
```

在 [apps/ai-admin](../../../apps/ai-admin/README.md) 根目录依次执行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm test`、`corepack pnpm typecheck`、`corepack pnpm build`。

[NestJS 集成测试](../../../nodejs/services/ai-api/test/admin.test.mjs)验证匿名 401、缺权限 403、无法确认身份 503。重复登记刷新时间、异定义拒绝覆盖。实例失联后已有声明执行受阻，重新登记健康实例后可查询。

[Chrome 测试](../../../apps/ai-admin/test/tools.test.mjs)通过独立 BFF 切换账号，普通用户页面被拒且伪造管理头仍返回 403。管理员筛选已登记、已开放、可调用分别看到 3、2、1 项，失联、待启用原因和风险范围可见，未回显测试凭据。

真实 IAM 登录 **BLOCKED**，缺少 AI Admin 应用注册、网关站点与凭据。独立合成登录只用于本地验证，未修改 IAM。正式发布留给工单 34。
