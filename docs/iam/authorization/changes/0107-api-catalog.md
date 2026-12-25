# 0107 API 管理与动态启停

## 变更背景

依据[实施批准](0002-implementation.md)和[工单 07](../../../../.scratch/iam-authorization/issues/07-api-catalog.md)，共享入口需让管理员查阅授权来源并按当前版本调整。网关热目录须感知停用及恢复。

## 变更内容与范围

IAM 目录查询、批量覆盖和审计，网关目录版本确认，IAM Admin 独立管理页面，相关测试与当前文档。

## 不涉及范围

不编辑部署目标，不改认证回调、票据及专用入口，不开放尚未接入的调用方式。不实现选择器、委派、机器身份或行级授权。不操作共享数据库。

## 影响分析

复用清单历史与应用事务锁。批量写入按模块、应用目录版本提交。沿用角色功能、内置权限与网关协议，无跨模块内部引用。授权变更可能触发热目录刷新。

## 已确认验证边界

依[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)按行为逐项红绿验证。T04 从真实 WebGateway 断言目标到达次数、刷新和恢复边界，用管理与发布 HTTP 补测声明上限。T02 从管理接口验证并发、原子性和升级，用 IAM Admin 浏览器验证检索、关联角色、批量与版本差异。T21 验证受影响工程构建、专项测试、架构和前端类型检查。本工单不执行完整集成回归。

## 最终实施结果

按工单实施并通过专项验证。参见[API 管理](../api-permission.md#api-管理)。管理端按应用、模块读取目录，分组与关键词在模块快照内检索。批量写入限定同一模块，每批最多 100 个编码。角色列显示单个角色满足的用户功能条件，不代表某个用户的最终准入。网关部署路由与实际代理目标保持原有来源，清单版本用于通知重新匹配。未接入的调用方式保持关闭。未改共享数据库，未执行后端全量回归。

### 实施与验证过程

- 基线 `1645180`，确认已包含 02 的覆盖存储、06 的角色功能及 09 的目录重试。复用单个模块快照保存一次批量操作，沿用应用目录版本，不新增迁移。
- 在 aspnet-core 下设置 `DOTNET_PROCESSOR_COUNT=2`，清除 `Audit__RetentionDays`，执行 `dotnet restore Nexus.slnx -m:1`。首次专项构建显示既有 PositionApiTests.cs 第 67 行 CS8604 警告。
- T04 · [共享角色详情](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FeatureGrantTests.cs)使用真实 WebGateway 及隔离 PostgreSQL、Redis。停用后目录读取预期 2 次，实际 1 次。路由指纹叠加应用清单版本后，以 `--filter FullyQualifiedName~FeatureGrantTests.Enabled_status` 复测 1/1。停用及恢复各更新一次目录，停用时直连和网关均拒绝。缺少功能的管理员在恢复后仍被拒绝，撤销 Reader 功能后请求没有到达业务服务。
- T02 用例设计以同一目录版本同时向两个宿主提交相同批量修改。先混入不存在的编码并确认原版本及覆盖都没变，再验证成功、冲突各一次。解除停用后升级兼容清单，复查主体、普通关联和成功审计条数。批量修改只替换请求指定属性，保留未指定属性，避免单纯恢复入口时误删主体限制。
- T02 · [批量并发](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/ManifestTests.cs)首次提交均为 404。补充批量覆盖入口后 `--filter FullyQualifiedName~ManifestTests.Batch_overrides` 通过 1/1。混入未知入口整批未保存，双实例结果分别为 200 和 409，兼容升级后两项主体及关联覆盖均在，成功批量审计两条。
- 同步集成提交 `3fe9696`。新增[目录专项](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FeatureGrantTests.cs)，未获授权的用户查询目录应为 403，首次实际为 404。补齐 IAM 目录查询、角色功能投影与权限检查，复用已有 FeatureRule 检查生效角色。
- IAM Admin 在应用根目录用 Node 24.19.0、pnpm 10.33.4 离线安装依赖并确认 Vben stub 已生成。首次执行 [Chrome 专项](../../../../apps/iam-admin/tests/api-catalog.test.mjs)未找到 API 管理入口。接入查询及批量表单后，冲突面板列出了未变的入口。只展示变化后复测 `corepack pnpm exec node --test tests/api-catalog.test.mjs` 通过 1/1，覆盖分组、角色、路由参数、批量停用、冲突比较、重读及成功刷新。这里拦截管理 HTTP 响应，真实持久化由 IAM 集成用例验证。执行 `corepack pnpm typecheck` 无报错。
- T21 · 同步后在 aspnet-core 执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore`，含 IAM 服务、数据库、WebGateway 等依赖，0 错误。仍有 1 条基线 PositionApiTests.cs 的 CS8604 警告。专项集成执行以下命令，13/13 通过，0 跳过。验证管理权限、六类入口主体上限、匿名及目标改写拒绝、未部署操作不转发、收紧主体后生效角色消失、普通与强制关联、动态启停、连续目录冲突 503、双实例批量、装配及 HTTP 契约。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 \
  --filter 'FullyQualifiedName~FeatureGrantTests|FullyQualifiedName~ManifestTests.Batch_overrides|FullyQualifiedName~GatewayAuthorizationTests|FullyQualifiedName~IntegrationTests.Architecture'
```

- T21 · 在 apps/iam-admin 执行 `corepack pnpm test`，Chrome 41/41 通过，无跳过。运行已有用户管理场景时 Vite 报 ResizeObserver 通知，未导致用例失败。`corepack pnpm build` 生产构建通过。
- Static Analysis · 在 aspnet-core 执行 `dotnet test test/Nexus.Architecture.Tests -m:1 --no-restore`，158/158 通过，无跳过。文档相对路径和 Git 空白检查通过。
