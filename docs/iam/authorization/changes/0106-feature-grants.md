# 0106 角色功能与共享 API

## 变更背景

按[实施批准](0002-implementation.md)与[工单 06](../../../../.scratch/iam-authorization/issues/06-feature-grants.md)，管理员按业务功能授予共享入口。调整普通关联也必须保留分配用户角色的双权限门槛。

## 变更内容与范围

IAM 角色详情读取、授予清单功能并展示只读关联入口。在 IAM 网关预判、目标服务与应用契约检查清单要求和既有强制权限。补充 IAM Admin、迁移、测试及现行说明。

## 不涉及范围

不向角色直接授予 API，不做行级过滤，不切换旧权限，批量目录管理留在 07。不接触共享数据库。

## 影响分析

角色功能按应用隔离，不能冒充平台权限或应用准入。沿用现有全局入口，组织角色仅在组织边界内可见。保留授权变更版本及审计，不引入跨模块实现依赖。

## 已确认测试边界

依[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿验证。T05 在隔离库通过真实网关、IAM 管理接口与页面观察共享详情、双权限门槛、嵌套条件、覆盖与撤权。用直连及应用契约补齐网关无法覆盖的复核。T21 构建受影响工程，执行专项自动化、架构检查及 IAM Admin 测试、类型检查和构建。

## 最终实施结果

已按工单范围实现并验证。管理员可在[角色页](../../../../apps/iam-admin/src/views/roles/index.vue)按应用授予清单功能，查阅关联 API、普通与强制要求。选用只返回角色标识、名称的[角色详情](../api-permission.md#角色功能与共享详情)承载共享入口，清单缺失时拒绝。分配用户角色保留原契约双权限，并在登记后叠加清单要求，退役后不恢复原入口。管理覆盖仅扩展单条普通关联，批量和独立目录管理仍留在 07。

[增量迁移](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225065054_FeatureGrants.cs)单独保存清单功能。本人视图按应用和功能显示 `IAM:Team.View` 形式的授权上限，限定组织的来源不改变全局管理权限。角色页使用拦截响应的 Chrome 测试，服务端另经真实网关与隔离 PostgreSQL、Redis 验证，未执行生产部署及全量后端回归。

### 验证过程

- 在 `13d69da` 通过 `dotnet restore Nexus.slnx -m:1` 和 `dotnet build Nexus.slnx -m:1 --no-restore`，0 警告、0 错误。首个 [FeatureGrantTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FeatureGrantTests.cs) 经 WebGateway 验证 Reader 只有准入时访问共享角色详情，预期 403，实际 404。
- 增加角色详情和功能读写契约。一次 DbMigrator 构建期间新增 DTO，构建未包含新增文件导致 CS0246。重新构建通过。EF 工具 10.0.10 生成迁移时提示运行时为 10.0.11。
- 通过同一 WebGateway 复测首例 1/1。仅有 IAM.Access 时 403，分别授予 Team.View 和 Directory.View 后均返回名称，未披露权限明细。查看者直连写入被拒绝。撤销最后一项后，网关与直连均拒绝，业务端累计只收到两次有效查看请求。
- 分配角色首轮写入因夹具缺少同源 Origin 返回 403。补齐后，两个角色分别授予 IAM.Users、IAM.Roles 可以执行，撤销任一均拒绝。发布附加要求后预期首次无功能调用返回 403，实际 204，复现了清单条件未参与既有入口判定。
- 给契约绑定 API 编码，网关和服务执行同一普通及强制功能表达式。复测 `Assignment_retains_both_contract_permissions_and_the_published_requirements` 1/1，验证缺失复核、缺失查看分支、全部有效三种结果。拒绝均未增加业务端收到的请求。
- 扩展共享详情验收，先复现角色页读取 available 时缺键。补齐清单功能和入口投影、审计展示白名单及本人视图后，该例通过。试图授予裸 API 返回 400，用过期版本写入返回 409，重读审计与本人功能范围一致。
- 同步 02 后端 `e0ef1db` 后移除本分支未交付的临时迁移，在 ManifestOverrides 版本的快照基础上重新生成增量。
- [角色页面专项](../../../../apps/iam-admin/tests/role-features.test.mjs)起初找不到业务功能操作，期望 1、实际 0。接入 useForm 和 useModal 后，Chrome 拦截 HTTP 专项通过 1/1，核对勾选回填、共享入口、强制条件、版本冲突保留输入和仅提交功能与版本。持久化和真实网关放行由后端集成测试覆盖。
- 同步 02，向原有覆盖接口提交合法 linkedFeatures 首次返回 400。加入可选普通关联、整份生效清单再校验和升级兼容检查后，复测 1/1。非法引用仍返回 400。原来满足嵌套条件的调用方在调整后失去权限。只获得新的普通功能仍不可分配，通过额外复核后允许，再撤销角色管理权即拒绝。角色页取数接口仍报告 Review、IAM.Users 与 IAM.Roles。测试反序列化数组产生一处可空参数警告，已处理。
- 同步 09 集成点 `676db06`，将网关和服务端功能判定接入 [AdminDecision](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application/Authorization/AdminDecision.cs)，沿用其独立决策及服务执行快照。迁移按后续工单依赖先行提交为 `b5d16f9`。
- 在 apps/iam-admin 使用 Node 24.19.0 运行 `corepack pnpm install --frozen-lockfile --offline`、`corepack pnpm typecheck`、`corepack pnpm test` 和 `corepack pnpm build`。类型检查无错误，39 项自动化测试通过，0 跳过，生产构建成功。apps/sso 同样离线安装并完成生产构建。
- 同步 09 后全解决方案构建无警告、无错误。补测退役功能，在已授予功能的情况下移除整份清单中的 API 和功能，原本人视图仍含 IAM:Team.View。调整查询，按本人的授权来源确定应用，再一次读取各应用当前模块定义，排除已移除功能。历史授权与审计不变。

### 验证结果

- 在 aspnet-core 设置 `DOTNET_PROCESSOR_COUNT=2`，先执行 `dotnet build Nexus.slnx --no-restore -m:1`，0 警告、0 错误。退役功能修正后以 `--no-restore --no-dependencies -m:1` 依次重建 IAM EF 与 IAM 集成测试项目，两者均 0 警告、0 错误。
- `NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1` 使用下列筛选，22/22 通过，0 跳过。包含共享详情、退役功能、角色分配、清单升级、网关、直连、快照、组织角色和契约装配。
  `FullyQualifiedName~FeatureGrantTests|FullyQualifiedName~RequestSnapshotTests|FullyQualifiedName~GatewayAuthorizationTests|FullyQualifiedName~RoleTests.Assignment_requires|FullyQualifiedName~ScopedRoleTests.Role_assignments|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~ManifestTests`
- 在 aspnet-core 分别执行 `dotnet test <项目> --no-build -m:1`，通用架构 158/158，IAM Domain 17/17、Application 20/20、EntityFrameworkCore 5/5。受影响文档相对链接和 Git 空白检查通过。
