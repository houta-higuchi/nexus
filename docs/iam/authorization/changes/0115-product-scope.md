# 0115 商品行级自动过滤

## 变更背景

按[工单 15](../../../../.scratch/iam-authorization/issues/15-product-scope.md)和[实施批准](0002-implementation.md)落实 P4。功能和组织授权已能按来源查询，尚不能把角色范围落实到业务查询。

## 变更内容与范围

角色功能设置按资源、操作、用途与贡献功能保存本人、授权组织、子树或全部范围。框架在查询入口执行可翻译的行过滤。测试环境在 IAM 宿主装配独立商品服务，通过真实 WebGateway 和服务分别决策。

## 不涉及范围

不发布商品模块，不改变原 Framework 样例，不接入生产数据库，不扩展到写入、字段规则、任务或其他工单的查询方式。

## 影响分析

复用清单发现、角色功能版本、任职来源和执行快照。在 IAM 角色功能表增加范围配置，原记录默认无数据范围。商品只依赖公开契约与框架，在隔离数据库运行。选中组织仅收窄范围，保留宿主租户边界。

## 已确认测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，先从角色功能管理 HTTP 验证配置与回读，再通过网关 HTTP 验证 T09 分页、聚合、详情与不同用途，T05 功能组合和 T03 双实例变更。T11 检查业务代码与租户隔离，页面测试覆盖配置提交。T21 执行受影响工程构建、专项与架构测试、前端类型检查和构建。不绑定具体 SQL 或内部调用顺序。

## 最终实施结果

已按批准范围实现，并通过本工单专项及联合验证。测试服务与 IAM 同宿主装配，单独使用隔离数据库。配置复用角色功能接口和并发版本。未修改原 Framework 示例，未执行生产迁移。没有范围偏差。

第一轮保存范围。角色功能 HTTP 先因响应没有 contributions 失败。接入清单贡献项、读写校验、审计及迁移后，以 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~ProductScopeTests` 复测 1/1 通过。隔离 PostgreSQL 由迁移初始化。DbMigrator 构建 0 警告、0 错误。EF 工具 10.0.10 提示运行时 10.0.11，核对增量及快照仅含角色范围列。

- EF 持久化专项 `Nexus.Iam.EntityFrameworkCore.Tests` 筛选 PersistenceTests，5/5 通过，包括迁移快照与运行时模型。
- Node 20 离线安装无法加载本机 rolldown 绑定。按项目要求在 iam-admin 改用 Node 24.19.0 与 corepack pnpm 10.33.4 后冻结安装成功。角色功能浏览器用例先未找到「本人」，增加按用途回填和选择后 1/1 通过，含冲突后重试。vue-tsc 类型检查通过。
- 首轮列表构建缺少商品仓储与显式端点过滤器。接入后网关专项 1/1 通过，伪造组织与租户请求头时总数 3、数量 13、分页结果 C 和 D，选中二厂后仅 C。首轮详情和导出授权配置因清单缺少对应用途返回 400。
- 隔离商品清单增加详情、编辑加载、可见性判断和导出声明后，`Detail_edit_and_export` 专项 1/1 通过，隐藏与不存在均为 404，可见但无编辑许可返回 403。纯页面参数不会扩权。同步工单 12、13 后核对岗位与临时授权仍经过原有效来源查询。
- 组合用例先因缺少第二实例和关联切换入口无法构建。使用独立 TestServer、共享隔离 Redis 与 PostgreSQL，不启动通知发布。补齐后 `Combined_contributions` 专项 1/1 通过。合取为 B、C，析取为 A、B、C、D。收窄主管范围后另一实例首个请求返回 B、C、D。子树包含车间 F，组织分配的全部仍不越界，只有准入功能时结果为空。

### 接入路径

- [隔离夹具](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/ProductFixture.cs)通过真实 IAM 管理接口准备任职、授予功能和范围并切换关联。[网关查询验收](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductQueryTests.cs)覆盖当前查询入口和响应。
- [契约](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/IProductAppService.cs)按用途声明功能与字段上限。[商品仓储](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductRepository.cs)把记录的组织和所有者属性交给[通用行过滤](../../../../aspnet-core/framework/src/Nexus.Application/Authorization/RowAuthorization.cs)。
- [IAM 决策](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application/Authorization/RowGrants.cs)从有效来源和清单生成范围。角色页提交的键由[角色功能](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Roles/Entities/RoleFeatures.cs)校验。此阶段仅生成查询条件，未实施其他工单的写入和逐行字段许可。

### 集成验证

- 已同步集成基线 `3fe9696`。在 apps/iam-admin 下串行运行 `corepack pnpm test`、`corepack pnpm typecheck`、`corepack pnpm build`。浏览器 40/40 通过，无跳过，类型检查和生产构建通过。浏览器控制台出现一次 ResizeObserver 提示，用例结果未受影响。
- 在 aspnet-core 下设置 `DOTNET_PROCESSOR_COUNT=2` 并清除 `Audit__RetentionDays`。通用架构工程 `dotnet build test/Nexus.Architecture.Tests -m:1 --no-restore` 成功，0 警告、0 错误。对生成的 DLL 执行 `dotnet vstest`，159/159 通过，含商品方法静态检查。
- IAM 集成工程使用 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~Combined_contributions` 完成依赖构建与双实例专项。最终复核以 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --no-dependencies -m:1` 构建测试程序集，0 错误，保留工单 12 的 `Organizations/PositionApiTests.cs:67` 可空参数警告 CS8604。对 DLL 运行 `dotnet vstest`，筛选 `FullyQualifiedName~IntegrationTests.Products|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Gateway.FeatureGrantTests|FullyQualifiedName~Gateway.RequestSnapshotTests`，14/14 通过，无跳过。
- 核对变更内 Markdown 文件的本地链接、功能目录和 `git diff --check`。未重复执行解决方案全量回归。
