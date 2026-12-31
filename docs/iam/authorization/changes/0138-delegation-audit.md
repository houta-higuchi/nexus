# 0138 跨服务委派链审计

[工单 38](../../../../.scratch/iam-authorization/issues/38-delegation-audit.md) · [批准范围](0002-implementation.md) · [两跳委派](../delegated-calls.md)

## 变更背景

工单 33 已保存委派决策。按单次请求筛选无法还原其他请求中的上下游决策，也缺少管理委派下的披露限制。

## 变更内容与范围

复用现有 IAM 安全审计、委派判定和管理端页面。按决策或关联请求查到对应委派链，展示身份、应用与版本、操作、结果及原因。限定管理员仅见授权范围内的必要信息。包括普通列表和检索入口。

## 不涉及范围

不改变凭据、调用证明、判定规则或审计保留期，不记录业务数据、令牌和密钥，不调整生产配置或历史数据。

## 影响分析

沿用 IAM.Audit 及接管后的 IAM.Audit.List 对应操作授权，复用管理委派边界和已有安全日志，不新增跨模块依赖。追踪标识仅供检索。

## 验证边界

遵循[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)及工单 T18、T21。隔离宿主上从真实内部调用入口及管理 HTTP 查询验证判定、持久化、脱敏、分页与访问资格，不依赖私有方法或 SQL 形态。管理端浏览器验证检索与展示，不代替后端访问验证。补充架构检查、受影响工程构建和前端类型检查。

## 最终实施结果

已完成 T18、T21 专项。IAM Admin 安全审计可[按决策或请求还原委派链](../delegated-calls.md#检索委派链)。管理范围按原始用户与两端应用同时命中处理。普通审计列表和链查询执行同一裁剪。新委派事件保存当时已核对的授权版本指纹。历史记录未补写。沿用原有存储和保留期，链查询需要解析保留期内委派事件的 JSON，未新增索引或表。

### 逐项红绿

基线 `e0892468`。主机使用共享串行队列，先写公开行为测试并逐项检查对应契约和界面，运行时验收另列。

- T18 [委派审计集成用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Machines/DelegatedCallTests.cs) 的 Audit_follows 先验证源端、目标成功、撤权后同一证明被拒和另一条链的隔离。首轮公开签名检查报 IAuditAppService GET audit missing decisionId。加入 decisionId 与 chainRequestId 后契约及控制器检查通过。补充真实 WebGateway 检索以及未授权时目标请求数为零的断言。
- 加入授权版本断言后，事件字段检查报 delegated audit payload missing authorizationVersion。补充成功和拒绝共用的授权版本摘要后字段检查通过。新摘要不含业务记录标识，已有执行快照的语义不变。
- Audit_requires_permission 增加管理委派收窄、普通列表与链查询一致性、无权访问和原始审计无秘密的断言。首轮查询契约检查报 audit data query contract lacks management scope，传递当前管理范围、数据库分页前过滤并对输出做白名单投影后契约检查通过。
- 先写[页面测试](../../../../apps/iam-admin/tests/delegation-audit.test.mjs)，首轮检查缺少「按决策标识查委派链」。接入审计表单、委派详情和授权版本后控件检查通过。

### 自动化验证

在 aspnet-core 下清除 Audit__RetentionDays，设置 DOTNET_PROCESSOR_COUNT=2。重型构建、浏览器和容器使用共享串行队列。仅用测试夹具的隔离库。

- `dotnet restore Nexus.slnx -m:1` 通过。执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~Audit_follows` 通过 1/1，保留已有 PositionApiTests.cs:67 的 CS8604。未授权时真实网关返回 403，业务请求数为零。取得权限后两种检索都返回源端成功、目标成功和用户范围撤销后目标拒绝。两次允许的授权版本一致，拒绝时变化。无追踪上下文可正常判定，伪造请求和决策标识不影响结果。另一次调用未混入，第二页为空，混用参数返回 400。
- 执行 `dotnet test modules/iam/test/Nexus.Iam.Application.Tests --no-restore -m:1 -p:BuildProjectReferences=false` 和同参数的 Nexus.Iam.EntityFrameworkCore.Tests，分别通过 22/22 和 5/5。
- 在 apps/iam-admin 使用 Node 24.19.0、pnpm 10.33.4 执行 `corepack pnpm install --offline --frozen-lockfile` 成功。Vue 模板编译及浏览器测试脚本语法检查通过。
- `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 增量构建成功，`dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 通过 176/176。用 `dotnet vstest` 执行同一集成程序集，筛选 Audit_requires_permission_and_trims、Audit_requires_current_grant、Proof_requires_the_exact_upstream、IntegrationTests.Architecture、Personal_login_history_is_only，9/9 通过，无跳过。受限管理员两种查询的输出均不含机器、客户端、执行器、快照或资源用途，移除目标应用或人员后无结果，平台审计仍见原记录。核对安全日志及查询响应不含用户与机器令牌、上游证明和附件内容。
- 在 apps/iam-admin 执行 `corepack pnpm typecheck`、`corepack pnpm build` 和 `corepack pnpm exec node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/delegation-audit.test.mjs "$PWD"/tests/migration.test.mjs`。类型检查、生产构建与 2/2 项测试通过，覆盖 Chrome 实际页面对两种检索、受限返回和拒绝清理的响应以及接管后的菜单权限。页面测试替代网络响应，真实服务端由上述隔离集成测试覆盖。
- 快进至 `b047e7f1`（工单 22）后，IAM 集成工程增量构建通过，保留 PositionApiTests.cs:67 既有 CS8604，应用层单测复跑 22/22 通过。工单 22 未修改本次审计入口和界面，未重复容器与浏览器验收。检查变更文档和工单的相对链接、锚点、目录位置与 Git 空白。
