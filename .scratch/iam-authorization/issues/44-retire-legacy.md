Status: ready-for-agent
Blocked by: 40, 43

# 44: 退役旧授权路径

**What to build**

在 IAM 和 File 两批迁移验证通过后，确认旧授权路径已无调用者，退役已接管的重复裁决与兼容开关，保留历史授权和恢复依据。

阶段 P9 · 规格用户故事 71 · 验收 T11、T20、T21

**不涉及范围**　不删改授权历史、已批准决策或仍有合法调用者的协议，不在此处引入新业务授权。

## 验收条件

- [x] Static Analysis · T11　检查已迁移模块的 HTTP、直接服务调用、网关和后台任务均不再依赖退役裁决器。任一残余调用都会阻止删除对应路径。
- [x] Integration Test · T20　回放迁移前后角色矩阵、双权限、无授权、实时撤权和管理员保护。新路径故障时不再落回旧许可，其他应用保持原行为。
- [x] Integration Test · T20　验证授权来源和历史审计仍可查询。回退演练使用相容版本保留最新撤权，不能恢复旧放行结果。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-26 · [0144 变更记录](../../../docs/iam/authorization/changes/0144-retire-legacy.md)、[IAM 接管](../../../docs/iam/authorization/iam-migration.md#退役检查)与 [File 切换步骤](../../../docs/iam/authorization/file-migration.md#分批启动)。保留历史、原有未迁移部署、离线恢复与限定的匿名上传。只在隔离副本执行。
- T11 · [架构检查](../../../aspnet-core/test/Nexus.Architecture.Tests/Solution/ArchitectureTests.cs) 初次 178/178，同步 `be47df86` 后 183/183。旧授权矩阵仅限离线比对，已删除无调用者的字符串授权入口，旧配置只能阻止启动。
- T20 · [IAM 演练](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/IamMigrationTests.cs)、[File 演练](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMigrationTests.cs)、[批量任务](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Tasks/FileBatchAuthorizationTests.cs)覆盖撤权、旧票据、直接服务调用、双权限、管理员保护、历史审计与相容回退。File 独立部署与匿名边界 5/5。
- T21 · 受影响的 IAM、File 集成工程及引用构建成功。PositionApiTests.cs:67 的既有 CS8604 保留。未改前端。
- T20 · IAM 专项首轮 21/22，唯一失败发生在隔离 PostgreSQL 握手。同步 `eb50fc8e` 后重建，失败用例、IAM 管理接管、删除整个 File 授权配置和网关凭据的重启、传输操作与无证明任务复测 5/5。无跳过。
