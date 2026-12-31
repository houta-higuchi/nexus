Status: ready-for-agent
Blocked by: 09

# 33: AI Admin 能力目录

**What to build**

登录 AI Admin 区分已登记、开放、当前可用及原因。

Phase 3 · 规格用户故事 49、50、52 · 验收 T17、T19

**不涉及范围**　任意用户资料访问、工作流设计器或正式发布操作。

## 验收条件

- [x] Integration Test · 管理员单独登录 AI Admin，普通助手用户访问页面或直接请求管理操作均被拒绝。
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

2026-12-26 · 在 `7cc828ce` 登记[补充变更](../../../docs/ai/assistant/changes/0058-33-sso.md)，合入工单 10 共享适配后按[独立站点步骤](../../../apps/ai-admin/README.md#隔离-iam-登录)复验。实际 AuthServer、IAM、WebGateway、NestJS 和 Chrome 联调通过，解除首项登录阻塞。站点、角色和设备均在隔离环境创建。

- 仅有助手入口的账号无法进入 AI Admin，登录被拒绝，未取得本站票据的目录请求返回 401。已获管理站点准入但没有目录功能的账号看到拒绝页面，伪造权限头和服务直调均返回 403。未登记的发布写操作返回 404。网关拒绝的请求没有到达服务。
- 目录管理员可见合成设备，不能读取发布状态或执行发布。撤销读取后刷新立即拒绝，页面清除旧条目，原凭据直调返回 403。允许和拒绝审计均已核对。仅覆盖隔离只读目录，未接通其他管理能力、企业资料或生产站点。

2026-12-26 · 在 `79c6b770` [复审](../../../docs/ai/assistant/changes/0059-review.md)中统一两站点路由提取和用户决策字段检查，未增改清单、权限或开放范围。按[联合验收说明](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)运行 AiAdminSsoTests，通过只读目录、未登记写入拒绝、原凭据撤权和审计复验。
