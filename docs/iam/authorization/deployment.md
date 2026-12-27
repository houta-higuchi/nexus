# IAM 统一授权部署与恢复

适用于[统一登录](../login/deployment.md)和[文件服务](../../file/upload/deployment.md)已有站点。先按两份基础指南配置身份、证书、数据库及存储，再应用本文差异。**升级 IAM 库结构与切换授权清单是两个步骤。** 当前只在隔离副本验证过接管流程，禁止在正式库执行演练命令。协议仍是 [1.0.0-draft](openapi.yaml)。

## 同版本制品

使用 [SDK 选择规则](../../../aspnet-core/global.json)指定的 .NET 10 和 ASP.NET Core 10 运行时，依赖见[集中版本](../../../aspnet-core/Directory.Packages.props)。准备 PostgreSQL 16、Redis 7。使用 Node 24、Corepack 与 pnpm 10.33.4。以下命令从仓库根目录执行，子 shell 分别切换到应用和后端目录。保存版本号和制品校验值，保留上一个相容版本。

```sh
set -eu
release=$(mktemp -d)
echo "$release"
for site in iam-admin sso file-admin; do
  (cd "apps/$site" && corepack pnpm install --frozen-lockfile && corepack pnpm build && test -s dist/index.html)
  cp -R "apps/$site/dist" "$release/$site"
done
(
  cd aspnet-core
  dotnet restore Nexus.slnx -m:1
  dotnet build Nexus.slnx -c Release --no-restore -m:1
  for project in services/src/Nexus.DbMigrator services/src/Nexus.AuthServer services/src/Nexus.Iam.HttpApi.Host services/src/Nexus.File.HttpApi.Host services/src/Nexus.File.Worker gateways/src/Nexus.WebGateway; do
    name=${project##*/}
    dotnet publish "$project" -c Release --no-build -o "$release/$name" -m:1
    test -s "$release/$name/$name.dll"
  done
)
```

WebGateway 用相同制品分别启动 IAM 和 File 两个站点。六个新增列表采用分页对象，需要同步更新 IAM Admin 和其他调用方。SSO 和 File Admin 保留原站点绑定。不得发布隔离商品、检索或工厂上报测试宿主。

## 配置与连通性

由部署系统按进程注入受保护配置。原有域名、Issuer、签名与加密证书、网关会话密钥环、客户端密钥和 Redis 票据库继续沿用。只对外开放三个 HTTPS 站点。网关须能通过可信 HTTPS 访问目标 API，API 须能回访认证中心。限制内部接口和数据库来源，配置双向 TLS 时同步核对证书链及接收端指纹。启用配置中心时核对[启动配置](../../framework/configuration-center/deployment.md)再重启各副本。

| 使用方 | 新增或需核对的配置 |
| --- | --- |
| IAM 网关与 IAM API | `Site=IAM`，`IAM__Api` 指向内部 HTTPS 根地址。生成独立高熵文本，在网关注入 `IAM__GatewayCredential`，在 API 注入其 UTF-8 原文 SHA-256 的 64 位十六进制摘要 `Authorization__Gateway__Sha256`。无通用默认凭据。按[预判规则](api-permission.md#iam-管理入口接入)配对更新。 |
| IAM API、AuthServer | 可选 `ConnectionStrings__AuthorizationRedis`，与票据隔离，缺省回源 PostgreSQL。IAM API 的 `Authorization__Notifications__Enabled` 默认关闭，启用前配置 RabbitMQ 连接、交换机、客户端与最小授权，见[变更通知](policy-engine.md#p1-应用与角色授权)。 |
| IAM API 与清单发布者 | 按[发布约定](registration.md)为每个 `Authorization__Publishers__<名称>__` 配置 Application、Module 和 TokenHash。原凭据只交给对应发布者。发布、准入、角色授权分别办理。 |
| 机器、委派和任务（按需） | 逐项登记 [MachineExecutors](machine-identities.md)、[Delegations](delegated-calls.md) 及[任务凭据](task-identity.md)。网关、服务和任务的凭据分离。启用委派或用户任务时，IAM API 各实例共享独立的 `Nexus.Iam.UserTasks` 密钥环，在 `Nexus__DataProtection__` 下注入 KeyDirectory、KeyCertificate 和 KeyCertificatePassword。保留历史解密证书。 |
| File 网关、API、Worker | 仅在已批准的隔离接管中按[批量任务](task-identity.md#file-批量任务)设置 `File__Authorization__Authority`、`File__Authorization__Revision` 及各端独立凭据。旧 `File__Authorization__Migration` 已停用。匿名上传默认关闭。 |

## 首次安装及已有库升级

1. 首次安装按统一登录指南创建独立 IAM 库，向迁移进程注入 `ConnectionStrings__Default`、临时 `AdminPassword`、`IAM__Home`、`File__Home`、`IAM__Secret`、`File__Secret`。如需新建 File 库，按 File 基础指南单独初始化。从统一授权基线升级到含助手的版本时，另按[助手隔离部署指南](../../ai/assistant/deployment.md)核对 File 的五个新迁移。
2. 已有环境先停止转发和新任务，排空请求与在途写入，暂停旧服务及 Worker。保存授权版本、角色、审计和最近撤权依据，备份证书、密钥环、配置版本与 File 存储。使用受限目录和 PostgreSQL 工具备份，凭据由服务配置和受保护的密码文件提供。核对 `PGSERVICE` 对应的目标，逐库指定不同的空备份文件。另在隔离库演练恢复。

   ```sh
   umask 077
   pg_dump --dbname="service=${PGSERVICE:?}" --format=custom --file="${BACKUP_FILE:?}"
   pg_restore --list "$BACKUP_FILE" >/dev/null
   ```

3. 在制品根目录用单一执行者运行 `dotnet Nexus.DbMigrator/Nexus.DbMigrator.dll`。核对目标库、退出码和 EF 迁移历史。统一授权的 [15 个 IAM 迁移](../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/)从 `20261225045032_PermissionManifests` 到 `20261225174804_MachineFactory`。含助手的本版另有 `20261226143637_FileQaCalls`，应核对至该项。迁移和种子分开提交，种子失败先核实已提交的版本再重试。初始管理员仅保留原九项授权，补授新权限须独立审批。移除临时密码，首次登录后改密。已有库不得通过重新初始化恢复已撤销的授权。
4. 从制品根目录分别启动下列常驻进程，逐个注入所属配置和监听地址。先确认认证中心及 API 可用，再启动所需 Worker 和网关。Worker 无 HTTP 端口。未接入 File 的环境跳过 File 进程。核对拒绝与撤权行为后再恢复流量。

```sh
dotnet Nexus.AuthServer/Nexus.AuthServer.dll --webroot="$PWD/sso"
dotnet Nexus.Iam.HttpApi.Host/Nexus.Iam.HttpApi.Host.dll
dotnet Nexus.File.HttpApi.Host/Nexus.File.HttpApi.Host.dll
dotnet Nexus.File.Worker/Nexus.File.Worker.dll
Site=IAM dotnet Nexus.WebGateway/Nexus.WebGateway.dll --webroot="$PWD/iam-admin"
Site=File dotnet Nexus.WebGateway/Nexus.WebGateway.dll --webroot="$PWD/file-admin"
```

## 隔离演练与回退

只对脱敏副本使用 Testing。先[比对存量授权](grant-comparison.md)，核对每个主体的有效操作、范围、字段和最后管理员的可用权限。遇到未解释的扩大或收紧时停止。按[IAM 管理和资料批次](iam-migration.md)分批演练，保留外部评审依据及历史修订。按[File 切换步骤](file-migration.md)同时保留 FileCutover 清单与共享磁盘的 `.nexus-file-cutover` 目录。仅 S3 部署不接管。文件范围适配器只在隔离测试注入，缺失时拒绝，目录和标签规则仍[暂缓](../../file/authorization/changes/0002-defer.md)。

失败时关闭入口并暂停派发，保存日志和最新授权状态。先回退到能读取当前数据、仍执行最新撤权的相容 API 和 Worker，再配套恢复网关和前端，核对目录版本和授权后重启。接管后不得删除标记、清空配置或切回旧裁决器。仅在数据库损坏或无法相容升级时考虑恢复，在独立副本核对备份并重放备份后的撤权、审计及任务变化。不能证明权限未扩大时保持关闭。丢失任务密钥后需重新提交，不能从用户编号重建证明。

## 验证和排障

在源码仓库根目录使用上述前端构建产物和本地 Chrome、开发证书及 Docker 隔离容器，按[测试说明](../../../aspnet-core/docs/testing.md)执行。不要将测试连接指向部署库。

```sh
(cd apps/iam-admin && corepack pnpm typecheck && corepack pnpm test)
(cd aspnet-core && unset Audit__RetentionDays && DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 dotnet test Nexus.slnx -m:1 -- xunit.parallelizeTestCollections=false)
```

有权的用户列表请求应返回 200。401 检查会话，403 核对应用准入、操作、组织和字段，404 核对路由及资源可见性。网关拒绝的请求不应到达业务服务。503 先查凭据配对、IAM 与数据库可达性、票据 Redis、执行器和目录版本。不得以旧缓存继续放行。撤权后下一次独立请求和已生成文件的下载均应重新校验。

[功能验证记录](changes/0002-implementation.md)列出全量、复测、跳过及未接通范围。[主线集成记录](changes/0007-deployment.md)单列收尾验证。本文未执行真实部署、数据恢复或生产切换。
