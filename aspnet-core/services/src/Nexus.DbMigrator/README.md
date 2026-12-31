# Nexus.DbMigrator

ABP 模块入口为 [NexusDbMigratorModule](NexusDbMigratorModule.cs)。

这是一次性运行的控制台程序。部署时先启动 PostgreSQL，再串行执行迁移程序，成功退出后启动对应业务宿主。所有命令均从 `aspnet-core/` 执行。

## File 迁移

通过环境变量 `ConnectionStrings__File` 指定独立 PostgreSQL 目标库 `nexus_file`，核对主机和库名，升级前备份。仅迁移 [FileDbContext](../../../modules/file/src/Nexus.File.EntityFrameworkCore/README.md) 时执行以下命令。

```sh
dotnet run --project services/src/Nexus.DbMigrator -- file
```

此命令要求显式提供 File 连接串，无需 IAM 数据库或种子凭据。初始迁移建立 EF 迁移历史，后续重复运行只应用未登记的迁移。API 和 Worker 启动时不迁移数据库。

## IAM 存量库升级

在已初始化的 IAM 库上使用以下命令。只需配置 `ConnectionStrings__Default`，只执行待应用的 EF Core 迁移，保留现有账号、客户端、密钥和授权。执行前按[迁移保护要求](../../../../docs/platform/cicd/backup-recovery.md)核对版本和停写条件。

```sh
dotnet run --project services/src/Nexus.DbMigrator -- iam-schema
```

## IAM 首次部署

[Program.cs](Program.cs) 中的 `Nexus.DbMigrator.Bootstrap.Main` 读取环境变量并启动 [MigrationCommand](Commands/MigrationCommand.cs)。默认命令通过 [MigrationRunner](../../../framework/src/Nexus.EntityFrameworkCore/Migration/MigrationRunner.cs) 先运行 [IAM 模块](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md) 的 EF Core 迁移，再在独立事务中执行 [InitialSeed](Seeding/InitialSeed.cs)。迁移和种子写入分开提交，若种子失败，应检查配置和数据库当前状态后再重试。

| 环境变量 | 用途 |
| --- | --- |
| `ConnectionStrings__Default` | PostgreSQL 目标库连接串。执行前核对主机和库名，升级既有库前做好备份。 |
| `AdminPassword` | 首次创建 admin 的临时密码，15～128 个字符，首次使用须改密。 |
| `IAM__Home`、`File__Home` | 两个应用各自的 HTTPS 根地址。登录回调固定为本站 `/bff/callback`。 |
| `IAM__Secret`、`File__Secret` | 两个独立的客户端密钥，分别与对应网关配置一致。 |

通过部署环境注入配置。确认目标库后执行以下命令。

```sh
dotnet build services/src/Nexus.DbMigrator/Nexus.DbMigrator.csproj
dotnet run --project services/src/Nexus.DbMigrator
```

初始化会创建 admin、系统管理员角色、IAM 和 File 应用，以及 `iam-web` 和 `file-web` 客户端。首次创建 admin 时仅授予 [InitialSeed](Seeding/InitialSeed.cs) 明列的首期九项权限，包含 IAM 准入、用户、角色、应用、客户端、会话、审计和原有的 File 准入与工作台。此后新增的权限定义不随平台管理资格自动授予。重复运行会跳过已存在的种子对象，不会轮换密码或密钥。只要受保护的系统管理员角色还在，接任后删除或重命名初始账号也不会重新创建 admin。完成后撤下迁移进程的初始凭据。继续按[部署指南](../../../../docs/iam/login/deployment.md)启动各服务。

## 存量授权比对

迁移负责人在隔离 IAM 副本运行 [compare-grants](../../../../docs/iam/authorization/grant-comparison.md#生成隔离报告)。此命令需要 `DOTNET_ENVIRONMENT=Testing` 和 `ConnectionStrings__Default`。它按用户、应用、模块和快照修订号输出新建 JSON 报告，不启动迁移、种子或恢复流程。

[IAM 管理操作迁移演练](../../../../docs/iam/authorization/iam-migration.md)复用同一隔离环境。使用 `migrate-iam stage|switch|rollback` 分批处理 IamManagement 和 IamProfiles。该命令会写入清单修订与审计，禁止连接真实业务库。请先备份隔离基线、核对当前目录版本和离线评审记录。

## 离线恢复

[OfflineRecovery](Commands/OfflineRecovery.cs) 仅用于恢复唯一启用的系统管理员。授权运维人员关闭业务入口后，按[离线恢复步骤](../../../README.md)注入 `RecoveryPassword` 并执行 `recover-admin`。此模式独立于正常迁移，重置后撤销旧会话，要求下次登录改密，并记录 `OfflineAdminRecovery`。

## 验证

以下测试使用 Docker 隔离数据库，覆盖重复初始化、凭据保留和管理员恢复。

```sh
dotnet test modules/file/test/Nexus.File.IntegrationTests --filter FullyQualifiedName~MigrationTests
dotnet test Nexus.slnx --filter 'FullyQualifiedName~BootstrapTests|FullyQualifiedName~Admin_must_replace'
```
