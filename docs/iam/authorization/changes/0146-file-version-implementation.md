# 0146 实施 File 指定版本的逐份分配决策

## 变更背景

用户已明确回复「批准 01，按评审稿实施并验证」。基于 `0ecb6559` 的[评审稿](../../../file/authorization/version-grants-review.md)、[决策契约](../file-version-decisions.draft.yaml)和[工单 01](../../../../.scratch/ai-file-qa/issues/01-version-grants.md)实施。

## 变更内容与变更范围

IAM 对七项新操作校验清单、执行器与真实主体，在网关预判并为 File 服务返回逐份分配。新增时核验目标。登记审计，补测试与文档。

## 不涉及范围

不增加跨服务委派、机器内容读取、任务和角色同步，不改动既有 File 授权范围，不发布到共享环境。

## 影响分析

单独新增受保护服务决策接口，File 仅按已批准的公开 HTTP 契约依赖 IAM。独立发布身份，七项新入口默认关闭，角色、行、字段和机器种类需显式配置。

## 验证范围

按已批准工单和增量规格的测试决策，测试公开判定接口、网关、实际服务、管理界面，查询回读与审计检查副作用。受影响工程构建及架构分析。

## 最终实施结果

已按批准范围接入隔离站点。启用差异和验证结果见下文。

### 首发和启用

[清单模板](../../../file/authorization/version-grants.json)默认七项均关闭。经[发布检查](../registration.md)及 [ManifestUpgrade](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Manifests/Policies/ManifestUpgrade.cs) 确认，模块已发布为 disabled 后不能直接通过升级重开。管理员撤销停用只会恢复清单声明。因此隔离验收在该模块首次发布前逐项显式选择启用，绑定当前应用基线，由受限发布者提交完整版本。没有配置角色和数据范围时仍拒绝。生产不做发布或切换。

### 先行测试

- Static Analysis 首次核对缺失 version-grants.json。新增后，按 IAM Manifest 模式检查七项默认关闭的清单，逐项核对路由、方法、业务操作及唯一贡献功能。
- 真实 IAM 决策端点初次返回 404，预期无执行器凭据返回 401。
- [IAM 决策测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/VersionGrantTests.cs)补充受限决策端点后通过无凭据、未获授权、显式授权和下一次撤权判定。索引专机新增时先收到 403，补齐独立机器网关、受众、执行器、当前角色和专用客户端绑定后通过授予、核验与撤销。
- 受损响应仅用于拒绝测试。IAM 在每次请求上读取实际作用域和当前目录，按执行器与主体绑定返回逐份分配，不保存任何文件许可。File 校验未知强制约束、缺失来源、错误主体、修订和用途，拒绝后再次回读仍有原记录。

### 权限影响

仅在 File 与 VersionGrants 的清单发布身份下登记新入口。专用服务执行器只允许新协议，用户与机器网关只得到预判。索引机器、安全日志和 File 管理入口均不复用 IAM 个人管理权限。撤回只核对管理人的当前资格和 File 旧记录，不要求被撤回的角色仍具备读取资格。详见 [File 隔离部署](../../../file/authorization/version-grants.md)。

### 复验范围

- `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore` 在已还原工程上构建 IAM、File、WebGateway、AuthServer、DbMigrator 和测试宿主，零警告、零错误。架构测试 `dotnet test test/Nexus.Architecture.Tests -m:1` 通过 183/183。
- 在 Node 24.19.0 下用冻结依赖构建既有 @nexus/file-access，设置 `NEXUS_NODE_FILE_ACCESS=1`。IAM 集成工程的 Architecture、FileMigrationTests、GatewayTests、MachineIdentityTests 共 18/18 通过，含旧 Node 机器不能下载版本的拒绝用例。未改变 Node 服务或发布权限。
- 两份公开 OpenAPI 通过模式检查，七项入口与 File 控制器、清单、执行器分派和按钮提示对应。核对 IAM 清单发布身份独立，File 仅持当前决策和本地许可，无跨模块代码引用。
- 设置 `NEXUS_BROWSER=1` 复跑 [VersionGrantTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/VersionGrantTests.cs) 3/3 通过，覆盖网关到达计数、独立服务直调、错误主体与执行器、真实组织分配、专机资格、持久化和 IAM 允许及拒绝审计。仅验证工单 01 的隔离范围，不证明 T10 整体或生产可用。
