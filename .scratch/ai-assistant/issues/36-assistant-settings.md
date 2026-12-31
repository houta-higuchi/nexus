Status: ready-for-agent
Blocked by: 10, 33

# 36: 助手管理

**What to build**

按权限发布、回滚助手与提示词，下一次请求生效。

Phase 3 · 规格用户故事 17、60 · 验收 T19

**不涉及范围**　跨助手迁移历史会话和自动改写生产提示词。

## 验收条件

- [x] Integration Test · 管理员创建助手、修改提示词与允许范围并测试草稿，发布前现有会话不受影响。
- [x] Integration Test · 发布后同一会话下一次请求读取新修订，活跃任务保留绑定修订。紧急停用阻止新的受控调用。
- [x] Integration Test · 回滚后核对有效版本及审计记录，普通用户经界面和直接调用都无法变更配置。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `79ab877`，文件读取联调前快进至 `6003713`。参见[变更记录](../../../docs/ai/assistant/changes/0040-36-assistant-settings.md)、[发布契约](../../../docs/ai/assistant/admin.yaml)和[联调步骤](../../../apps/ai-admin/README.md)。

在 [nodejs](../../../nodejs/README.md) 使用 Node.js 24.19.0 与 pnpm 10.33.4，按说明将 `ASSISTANT_TEST_DB` 指向专用临时 PostgreSQL 16 数据库。以下命令从 Node 工作区运行。

```sh
corepack pnpm install --frozen-lockfile
node node_modules/typescript/bin/tsc -b modules/assistant/core
node node_modules/typescript/bin/tsc -b services/ai-api
node --test --test-concurrency=1 --test-isolation=none modules/assistant/core/test/*.test.mjs services/ai-api/test/{assistant-releases,assistant,admin,tool-release,tasks,file-reads,controls,knowledge-scope,retrieval,feedback}.test.mjs
node scripts/check-deps.mjs
node node_modules/typescript/bin/tsc -p modules/assistant/core --noEmit
node node_modules/typescript/bin/tsc -p services/ai-api --noEmit
```

在 [AI Admin](../../../apps/ai-admin/README.md) 应用目录运行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm typecheck`、`corepack pnpm test`、`corepack pnpm build`。

- [管理与会话](../../../nodejs/services/ai-api/test/assistant-releases.test.mjs)经真实 NestJS、Pi 和合成模型验证测试前禁止发布、修改重测、并发修订、同会话切换、发布中的旧指令、停用拒绝、回滚与审计。普通用户和仅有管理入口权限者均不能读写。
- [持久读取](../../../nodejs/services/ai-api/test/file-reads.test.mjs)验证恢复时绑定原提示词并保留证据规则。临时 PostgreSQL 中等待任务在助手停用后不再调用读取端。
- [浏览器](../../../apps/ai-admin/test/assistants.mjs)经回环 BFF 登录，创建、编辑并发布两版，检查回滚后的准入、提示词、模型及审计，再紧急停用。普通账号界面和写请求均被拒绝。

真实 IAM **BLOCKED**，缺少生产应用注册和受信授权凭据。管理状态为单进程合成演示，未验证生产持久化、集群或真实模型。

快进至工单 20 后，45 项后端测试通过，AI Admin 的 Chrome 测试、构建、类型与依赖检查通过。合入工单 11 后重新构建冲突包并复验 30 项会话、等待任务、管理与文件读取测试，另用两个独立登录的回环 BFF 核对停用结果。复验范围见[最终实施结果](../../../docs/ai/assistant/changes/0040-36-assistant-settings.md)。
