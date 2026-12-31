# 文件智能识别与治理的隔离部署与恢复

**仅使用隔离库、独立存储与合成样本。** 本版会改变既有标签的写入规则，即使未开放识别接口，运行迁移仍会保护存量关联。禁止连接生产环境。

本版覆盖存量来源、范围标签、识别定义、方案草稿、版本试运行和只读归档预演。未通过独立评审的 [#309](https://github.com/houta-higuchi/nexus/issues/309) 和 [#344](https://github.com/houta-higuchi/nexus/issues/344) 保持关闭。不得登记新用途、开放直调或查询、发布真实方案、自动落标或接入 AI。上传不触发识别。验收范围见[集成记录](changes/0010-integration.md)与[授权边界](authorization.md)。

## 制品和依赖

使用 .NET 10 SDK、ASP.NET Core 10 运行时和 PostgreSQL 16。范围唯一索引使用 PostgreSQL 15 起支持的 `NULLS NOT DISTINCT`。在仓库的 `aspnet-core/` 目录构建，保留以下命令输出的制品根目录。

```sh
set -eu
release=$(mktemp -d)
echo "$release"
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx -c Release --no-restore -m:1
for name in Nexus.DbMigrator Nexus.File.Worker Nexus.File.HttpApi.Host; do
  dotnet publish "services/src/$name" -c Release --no-build -m:1 -o "$release/$name"
done
```

- 首次安装按[文件管理部署指南](../upload/deployment.md)准备隔离认证中心、Redis 7、File 网关、站点和独立空库。初始化默认磁盘实例由 File 迁移完成。无需识别种子、IAM 迁移或新增队列。
- 升级沿用既有网关、站点、身份和证书。API、Worker、迁移程序使用同版制品。没有新增配置、端口或后台任务组。按[运行配置与网络](../upload/deployment.md#运行配置与网络)沿用可信 HTTPS、内部 API 和会话级数据库连接。保持 `File__AllowAnonymousUpload` 默认关闭。
- 通过密钥服务向三个进程分别注入指向同一隔离库的 `ConnectionStrings__File`。仅迁移身份有建表、索引、函数与触发器的权限。API 和 Worker 共用隔离的 `File__DiskRoot` 或已有隔离存储配置。证书、存储密钥与凭据单独保管。

## 升级前停写与备份

首次空库跳过本节。已有库先核对[助手迁移基线](../../ai/assistant/deployment.md)，确认当前末项为 `20261227060000_AssistantFiles`。更早版本先核对中间各版的升级条件。关闭入口，停止新任务提交，让旧版 Worker 完成待转移的标签关联。待上传、合并等写入结束，停掉全部 API 与 Worker 副本，禁止新旧版本混跑。

在维护终端按[停写备份和迁移](../upload/deployment.md#停写备份和迁移)准备 PostgreSQL 客户端环境和凭据文件。以下查询应指向预期隔离库，待转移数应为零。否则暂停升级，经旧版正常流程排空后重新停写检查。

```sh
psql -X -v ON_ERROR_STOP=1 <<'SQL'
SELECT current_database(), current_user, inet_server_addr(), inet_server_port();
SELECT count(*) AS pending FROM "Tags" t JOIN "FileTags" f ON t."Id" = f."TagId"
WHERE t."MergeSource" AND t."MergeTaskId" IS NOT NULL;
SQL
```

用本次新建的受限目录保存备份。同步保存同一停写点的对象版本、暂存文件、审计记录及配置、证书和密钥的恢复引用。在另一空库演练还原并核实文件版本可读后再继续。

```sh
set -eu
umask 077
pg_dump -Fc -f "${BACKUP_DIR:?}/file.dump" "${PGDATABASE:?}"
pg_restore --list "$BACKUP_DIR/file.dump" > "$BACKUP_DIR/file.list"
```

## 迁移与启动

在制品根目录核对客户端和迁移程序的目标库一致。只启动一个[迁移程序](../../../aspnet-core/services/src/Nexus.DbMigrator/README.md#file-迁移)，必须传 `file`。失败时保持停写。

```sh
set -eu
dotnet Nexus.DbMigrator/Nexus.DbMigrator.dll file
psql -X -v ON_ERROR_STOP=1 <<'SQL'
SELECT "MigrationId" FROM "__EFMigrationsHistory"
WHERE "MigrationId" > '20261227060000_AssistantFiles' ORDER BY "MigrationId";
SELECT count(*) AS missing FROM "FileTags" t LEFT JOIN "LegacyTagSources" s
ON s."FileTagId" = t."Id" WHERE s."FileTagId" IS NULL;
SQL
```

首次迁入此版且未恢复写入时，缺失来源应为零。按顺序核对[迁移目录](../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations)中的五项。

| 迁移 | 预期变化 |
| --- | --- |
| `20261227102447_ScopedTagValues` | 保留无范围旧值，按分类、可空范围和区分大小写的原值判重 |
| `20261227105011_TagRecognitionProfiles` | 按一级标签保存定义及并发修订 |
| `20261227110000_LegacyTagSources` | 锁定标签与关联表，按关联回填历史来源并保护撤回记录 |
| `20261227145142_SchemeDrafts` | 保存方案草稿及修订 |
| `20261227152746_SchemeVersions` | 保存不可变版本、当前指针、隔离试运行及候选 |

撤下迁移身份。在制品根目录由进程管理器分别执行以下两行，先 Worker 后 API。最后按[启动与验证](../upload/deployment.md#启动与验证)启动或恢复隔离网关。

```sh
dotnet Nexus.File.Worker/Nexus.File.Worker.dll
dotnet Nexus.File.HttpApi.Host/Nexus.File.HttpApi.Host.dll
```

从维护终端检查内部 API。预期依次为 `Healthy` 和 `401`。另核对 Worker 任务进度和合成上传样本的历史，确认未触发识别或自动落标。健康检查无法证明授权已接入。

```sh
curl -fsS "${File__Api%/}/health"
curl -sS -o /dev/null -w '%{http_code}\n' "${File__Api%/}/api/file/files"
```

## 故障与恢复

- 出现 `Drain pending tag transfers before migration` 时检查待转移数与迁移历史。若已有部分迁移提交，先恢复兼容基线再排空。不要删除源关联或手改迁移历史。
- 出现 `protected legacy file tag` 时排查旧写入进程和人工撤回的当前许可。禁止停用触发器、手动设置操作者或绕过审计。
- 历史来源迁移拒绝降级，存在范围值时也无法还原旧唯一索引。先关入口，停 API 和 Worker，保全现场及恢复点后的写入。首次安装失败时保留隔离库供排查。升级失败时按[故障定位与回退](../upload/deployment.md#故障定位与回退)将备份恢复到另一空库，配套恢复存储、配置及密钥版本。核对文件、标签、撤回记录和审计差异，处理恢复点后的写入后再切回原制品。仅替换二进制无法恢复历史数据。

## 已验证范围

在代码提交 `2498b98a` 上，按[集成复验命令](changes/0010-integration.md)完成 Node 依赖构建与 .NET Debug 全解构建。应用[锁等待测试修正](changes/0011-trial-lock-test.md)后，六组串行专项共 342 项通过，无跳过。未执行上述 Release 发布、现场启动或生产恢复，未验证新增权限或真实业务接入。
