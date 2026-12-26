# 0144 退役已接管入口的旧授权

## 变更背景

按[工单 44](../../../../.scratch/iam-authorization/issues/44-retire-legacy.md)和[已批准的 P9 范围](0002-implementation.md)，[IAM](0140-iam-migration.md) 与 [File](0143-file-migration.md) 已在隔离环境通过逐批演练。File 原来只按配置决定是否检查新授权，删除配置重启会恢复旧许可。

## 变更内容与范围

盘点网关、HTTP、应用服务直调、任务及离线比对入口。隔离候选和接管分支，移除已接管操作对旧裁决的依赖，复用 IAM 发布历史区分 File 部署阶段。保留相容回退，更新当前文档与工单。

## 不涉及范围

不操作生产、共享库或真实用户。不删历史、修改架构决策或为 File 引入新业务权限。不移除仍在使用的未迁移入口、候选比对、匿名上传联调和内部预览票据。

## 影响分析

沿用现有公开清单、站点会话和决策协议。网关和服务须以当前权威状态核对接管范围，删除本地配置不能让已撤权主体重新获准。保持模块边界，任务重新核对证明，其他应用不受影响。

## 已确认的测试边界

按[规格](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T11 通过源码与依赖检查寻找运行时旧裁决调用，不能替代业务回放。T20 在隔离副本经真实 WebGateway 观察响应和目标到达次数，补测直连、直接应用服务及任务入口，核对来源、撤权、管理保护、故障、相容回退与历史审计。T21 构建受影响的 .NET 工程并执行架构和专项测试。

## 最终实施结果

已通过工单范围验证。基线 `a002455a`，最终同步至 `be47df86`。IAM 已接管管理操作和资料沿用当前契约，File 按当前批次和目录版本鉴权，保留相容回退、原始授权、历史来源及恢复依据。仅在 Testing 磁盘副本演练，前提为受控的共享存储根目录。S3 单独部署不在本次切换范围内。未改前端，未操作生产或执行全仓回归。

### 入口盘点与测试先行

- T11 首次扫描在 IamMigration 中查到离线基线 LegacyOperations 的运行时依赖。去除该依赖后，只有 GrantComparison 读取冻结矩阵。IAM 的管理批次从内置管理清单确定操作，当前会话和角色目录按契约的 OperationPermission 获取门槛。服务与网关复用 AdminDecision，管理与资料批次接管后找不到本批操作即拒绝。
- 核实 RecycleTests.Direct_access_requires_the_verified_file_grant_for_the_same_subject、SiteSessionTests 和 DiskUploadTests 仍有未迁移的合法调用者。保留旧站点准入、独立部署直调、联调上传和未迁移的普通任务。仅对已接管部署停用。
- File 会话读取 IAM 当前发布记录。无站点会话的服务直调和 Worker 以隔离部署原有 File:DiskRoot 持久化一次性退役标记。磁盘根目录须由部署方控制、挂载到同一存储并随备份保留，不引入 File 表或跨库读取。

### 分项验证

- T11 补查旧字符串入口。全仓只有 IAdminAccess.RequireAsync 和 AdminAccess.RequireAsync 的声明，没有调用者。先发现二者可在没有操作契约时直接按权限名裁决，再删除。当前管理决策对无契约调用拒绝。检查发现 File 应用注册、宿主、会话过滤器和 FileEntry 仍读取旧开关。现仅保留网关与 API 启动时拒绝旧设置，操作按当前会话和目录版本执行。批量请求仍独立核对动作和提交资格。
- T20 首轮 `Published_cutover` 在真实站点返回 200，预期 503。加入 FileCutover 发布记录后，重新验证旧票据、旧服务、丢失版本的重启、直调与网关目标到达数。测试副本显式以空清单发布批次并创建本地退役目录。
- T20 Worker 公开入口首次未抛异常，未配置授权的实例在退役后仍可执行无证明任务。增加退役判断后 `A_worker_without_settings` 1/1 通过，回调只在退役前执行一次。
- T21 首轮增量构建与增加 FileCutover 类型同时发生，宿主报 CS0103。重建 File.Application 成功。变更后在 aspnet-core 以 `DOTNET_PROCESSOR_COUNT=2`、`-m:1` 执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore`，包括 WebGateway、AuthServer、IAM API、File API、File Worker 和 DbMigrator，0 错误，保留 PositionApiTests.cs:67 的既有 CS8604。随后执行 `dotnet build modules/file/test/Nexus.File.IntegrationTests --no-restore --no-dependencies` 成功。
- T11 执行 `dotnet test test/Nexus.Architecture.Tests -m:1 --no-restore` 通过 178/178。新增[静态检查](../../../../aspnet-core/test/Nexus.Architecture.Tests/Solution/ArchitectureTests.cs)覆盖生产项目中的旧矩阵引用、配置开关和无操作契约的字符串入口。
- T20 使用隔离 PostgreSQL 与 Redis，以 `dotnet vstest` 选择 IAM 集成测试中的 FileMigrationTests、SiteSessionTests、FileBatchAuthorizationTests、IamMigrationTests、Assignment_retains、GrantComparisonTests、IntegrationTests.Architecture。首轮 21/22 通过。唯一失败为 Unavailable_or_restricted_candidate 在 PostgreSQL 迁移历史读取前报 Npgsql SSLRequest 收到 H，未到达业务断言。其他用例验证了双权限、撤权、当前资料范围、历史角色与审计、相容回退、管理员保护及离线恢复、File 工作台与上传、下载、批量任务、最新撤权和其他应用隔离。
- T20 File 集成测试按 Anonymous_upload_requires、Ordinary_upload_publishes、Direct_access_requires_the_verified_file_grant、File_session_validation_isolates 筛选，5/5 通过。原部署的可信直调、匿名联调、携带身份的上传和生产匿名拒绝均保持。
- T20、T21 同步至 `eb50fc8e` 后重新构建 IAM 集成工程，0 错误，同一既有警告。增强重启用例，清除整个 File:Authorization 和 File:GatewayCredential 后仍应关闭工作台、上传、直连与直调。使用 `dotnet vstest` 选择 Unavailable_or_restricted_candidate、Published_cutover、Transfer_requires_a_current_operation、A_worker_without_settings、Management_switch_tracks，5/5 通过，无跳过。上轮数据库握手失败的用例已在新的隔离副本上完成。
- 检查本次 9 份 Markdown 的 123 个相对链接及锚点、JSON 示例和变更目录，执行 `git diff --cached --check`。
- 最终同步至 `be47df86`，重新执行 `dotnet test test/Nexus.Architecture.Tests -m:1 --no-restore`。引用工程构建成功，架构 183/183 通过，无跳过。
