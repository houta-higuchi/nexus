# 0139 存量权限并行比对

## 变更背景

依据[实施批准](0002-implementation.md)和[工单 39](../../../../.scratch/iam-authorization/issues/39-grant-comparison.md)，按模块接管前需要从当前成员与授权重建基线，识别放宽、未解释的收紧和缺失的上下文。

## 变更内容与范围

在 IAM 内提供只读的存量权限比对，覆盖 IAM 与 File 准入、原有功能和候选清单版本。沿用 02 的有效清单与 06 的角色功能。通过 DbMigrator 独立离线命令输出报告，同步测试和迁移文档。

## 不涉及范围

不切换流量、写入授权、修改生产路径或合并许可。不接触真实业务库，不推断 File 归属规则，不实施 40、43 的切换与回退。

## 影响分析

沿用 IAM 权威数据和既有公开权限标识。只在隔离环境回放，不引入跨模块实现依赖、数据库结构变更或新 HTTP 入口。报告仅用于差异核对。

## 已确认测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与工单逐项红绿。T20 在隔离 PostgreSQL、Redis 上经真实 WebGateway 和管理 HTTP 操作核对准入、请求响应和到达次数。网关不返回迁移差异，通过本地只读比对入口核对版本、角色、原功能、目标操作和差异。T21 构建受影响工程并执行专项和架构检查。

## 最终实施结果

基线 `3bedbc6`。对照旧代码 `5448426`，核查 IAM 管理契约和 File 的用户入口，保留应用隔离、用户状态和现有管理权限的合取关系。

### 验证过程

- T20 首轮新增 [GrantComparisonTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GrantComparisonTests.cs) 编译失败 CS0246，缺少 GrantReport。增加本地比对服务，按独立可重复读事务核对基线、角色和生效清单。Replay_preserves 专项 1/1 通过，两个角色分别授予 IAM.Users、IAM.Roles 时真实网关分配返回 204。停用账号后返回 401，业务端收到请求的次数仍为 1。
- T20 调用尚未支持的 compare-grants 命令，进程报错 Expected recover-admin。增加 Testing 环境下的命令入口。按 `5448426` 静态对照，IAM 的 23 个管理操作按权限组合计数一致，File 的 60 条外部路由逐项一致。内部票据和匿名联调不加入角色矩阵。
- T20 File 网关与离线报告专项 1/1 通过。仅有 File.Access 时用户信息 200、工作台 403，候选意外允许列为 Expanded。补授 File.Workbench 后请求 200，离线命令导出的 JSON 为 Equivalent。测试通过 Bootstrap.RunAsync 启动 DbMigrator 模块。
- T20 新增和撤销专项先检查到差异类型缺少 UnresolvedScope，编译失败 CS0117。加入候选新增操作、数据范围未决和扩大分类后，专项 1/1 通过。用户列表缺少归属时无候选许可。撤销原权限后仍保留候选功能时标记扩大，再移除候选功能后双拒绝。
- T20 收紧与候选失效专项先检查到缺少 GrantReview，编译失败 CS0246。受信任的离线输入必须与主体、应用、模块、快照修订号、操作一致且提供非空确认编号，只能解释已明确拒绝的收紧。复测 1/1 通过。候选版本不存在与候选明确拒绝的同时各通过 WebGateway 创建一个角色，均返回 204，分别查询到一条记录。业务端累计收到 2 个写请求。新修订禁用候选入口后原确认编号失效。
- 集成项目构建出现既有 PositionApiTests.cs 第 67 行 CS8604，不在本工单修改范围。

### 验证结果

在 aspnet-core 下设 `DOTNET_PROCESSOR_COUNT=2`，清除 `Audit__RetentionDays` 并串行执行。只使用 Testcontainers 隔离 PostgreSQL、Redis。

- `3bedbc6` 分别还原 test/Nexus.Architecture.Tests 与 modules/iam/test/Nexus.Iam.IntegrationTests。逐轮先构建 Domain 和 DbMigrator，再编译集成项目并用方法筛选。领域和离线宿主构建均为 0 警告 0 错误。
- `dotnet build test/Nexus.Architecture.Tests --no-restore -m:1` 0 警告 0 错误。`dotnet test test/Nexus.Architecture.Tests --no-build -m:1` 159/159。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~GrantComparisonTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~BootstrapTests'` 10/10 通过，0 跳过。

- 快进至 27、33 集成点 `05b1594` 后，`dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 重建 IAM 集成工程与依赖，0 错误，1 处上述既有警告。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~GrantComparisonTests|FullyQualifiedName~IntegrationTests.Architecture'` 9/9 通过，0 跳过。受影响文档相对链接及 Git 空白检查通过。

本工单范围已完成。迁移负责人使用[离线报告](../grant-comparison.md)核对当前操作资格。数据归属或执行上下文无法证明时保留未决，确认记录由离线操作者提供，未对接外部审批。没有修改在线入口、数据库结构或部署，也没有执行全量后端及前端回归。
