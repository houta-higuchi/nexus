# 文件管理部署与恢复

适用于 [File 管理站点](../../../apps/file-admin/README.MD)、[API](../../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md)、[Worker](../../../aspnet-core/services/src/Nexus.File.Worker/README.md) 与 [File 专用迁移](../../../aspnet-core/services/src/Nexus.DbMigrator/README.md#file-迁移)。浏览器走 File 站点同源网关，API 与 Worker 共享 File 库和存储。只有迁移程序改动架构。Worker 无 HTTP 端口，队列由 PostgreSQL 持久化，无需另装 RabbitMQ。

## 生成同一版本的制品

使用仓库 [SDK 选择规则](../../../aspnet-core/global.json) 安装 .NET 10 SDK，目标机提供 ASP.NET Core 10 运行时。ABP 10.7.1、Npgsql 10.0.3、AWSSDK.S3 4.1.100.2 和 SkiaSharp 3.119.4 随工程还原，版本以[集中配置](../../../aspnet-core/Directory.Packages.props)为准。保留发布目录中的原生库，核实 Worker 运行平台能加载 SkiaSharp。

从仓库根目录进入 `aspnet-core/`。用本次独占的空目录收集制品，以下命令使用同一个 shell。

```sh
set -eu
release=$(mktemp -d)
echo "$release"
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx -c Release --no-restore -m:1
for project in services/src/Nexus.DbMigrator services/src/Nexus.File.HttpApi.Host services/src/Nexus.File.Worker gateways/src/Nexus.WebGateway; do
  name=${project##*/}
  dotnet publish "$project" -c Release --no-build -o "$release/$name" -m:1
  test -s "$release/$name/$name.dll"
done
```

进入 `apps/file-admin/`，用 Node 24、pnpm 10.33.4 构建，将整个 `dist/` 作为制品根目录下的 `file-admin/` 交付。保留上一版本的四个发布目录、静态资源及配置版本。

```sh
corepack pnpm install --frozen-lockfile
corepack pnpm typecheck
corepack pnpm build
test -s dist/index.html
```

## 首次部署与升级

**含文件识别迁移的制品仅限隔离环境。** 迁移程序会执行全部待处理项。使用这类制品前先按[识别部署指南](../recognition/deployment.md)排空标签转移并检查恢复条件。

1. **首次部署**先按[统一登录指南](../../iam/login/deployment.md)准备认证中心、Redis 7、File 应用及 `file-web` 客户端。已有这些资源时复用它们。使用 PostgreSQL 16，在确认过的目标集群中为 File 单独建库，库名建议为 `nexus_file`。迁移身份需要建表、索引、函数、过程及触发器权限。运行身份需要访问 File 表及执行相应数据库例程。为磁盘实例准备独立持久目录。此次不需要修改 IAM 表或轮换现有登录密钥。
2. **已有 File 库升级**先关闭入口，等活动上传、合并和数据库事务结束，暂停所有旧 API 和 Worker 副本。记录原存储实例与物理路径、桶、密钥版本的对应关系。旧实例在首次写入或连接测试时绑定位置，启动前需确认指向原位置。保持停写，按下节保存配套备份，再迁移。旧版本浏览器仍有待续传操作时保留站点域名和站点数据。
3. **两个场景都要执行 File 迁移**。只启动一个迁移进程，失败时保持入口关闭。首次会初始化默认磁盘实例。升级包含 `DeferBlockedArchive`、`CleanupInventory`，保留已脱离规则维护且无法确认人工配置状态的旧目录。不会为旧图片回填缩略图或重写历史 MIME。见[迁移说明](../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/README.md)。

### 停写备份和迁移

以下维护命令使用 PostgreSQL 16 客户端。通过受控环境为 libpq 配置 `PGHOST`、`PGPORT`、`PGUSER`、`PGDATABASE` 及受限的凭据文件。单独给迁移进程注入同一目标的 `ConnectionStrings__File`，禁止将连接串写入脚本或日志。先检查主机、库名和身份。升级时将 `BACKUP_DIR` 指向受限、独立且本次新建的备份目录。

```sh
psql -X -v ON_ERROR_STOP=1 -c 'SELECT current_database(), current_user, inet_server_addr(), inet_server_port()'
```

升级时从维护终端执行备份，确认目录可读后在隔离库演练还原。同步保存共享磁盘快照或私有桶版本清单及可还原对象，包括会话暂存数据。单独保存配置、保护密钥和证书的恢复引用。记录同一停写点，验证有权恢复所有版本后继续。

```sh
set -eu
umask 077
pg_dump -Fc -f "${BACKUP_DIR:?}/file.dump" "$PGDATABASE"
pg_restore --list "$BACKUP_DIR/file.dump" > "$BACKUP_DIR/file.list"
```

在制品根目录运行。**必须传入 `file`**。无参数入口用于 IAM 初始化。迁移程序只读取环境变量，不依赖 Nacos 或 IAM 初始密码。

```sh
set -eu
dotnet Nexus.DbMigrator/Nexus.DbMigrator.dll file
psql -X -v ON_ERROR_STOP=1 -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" DESC LIMIT 1'
```

从 `20261225021423_CleanupInventory` 升级时，按[助手隔离部署指南](../../ai/assistant/deployment.md)核对新增的五个迁移。助手版本末项为 `20261227060000_AssistantFiles`。含识别迁移的版本继续执行五项，末项为 `20261227152746_SchemeVersions`。迁移不会启用助手入口。重复执行同版迁移不会重复建表。成功后撤下迁移身份，改用运行身份。

## 运行配置与网络

按进程注入密钥和证书。Web 进程各自设置 `ASPNETCORE_URLS`、`ASPNETCORE_Kestrel__Certificates__Default__Path` 与 `ASPNETCORE_Kestrel__Certificates__Default__Password`，使用可信 HTTPS 和独立域名。生产环境保持 `Production`。代理保留外部 Host、Origin、Range 与 If-Range，按实际请求设置超时及大小上限。普通表单会占用 `ASPNETCORE_TEMP` 临时磁盘，建议大文件走默认 8 MiB 分片，预留分片和完整对象两份空间及重试、并发余量。产品单文件上限为 10 GiB，网关和代理各自的限制仍然生效。

| 进程 | 注入配置与检查重点 |
| --- | --- |
| API 与 Worker | `ConnectionStrings__File` 指向同一库。写入使用 PostgreSQL 会话锁，采用直连或会话级连接池，禁止事务级池，给并发写入和管理查询留足连接。`File__DiskRoot` 为各副本可读写的同一共享绝对路径。 |
| API | `Issuer` 为带尾斜线的认证中心 HTTPS 根地址。允许访问 `/auth/session?application=File` 复核 `File.Access`。匿名联调开关 `File__AllowAnonymousUpload` 默认关闭，仅 Testing 或 Development 可启用。`File__AsyncUploadCompletion` 默认关闭，启用前先启动 UploadMerge 组。 |
| File 网关 | `Site=File`，复用 `Issuer`、`File__Home`、`File__Secret`、`ConnectionStrings__Redis`、`KeyDirectory`、`KeyCertificate`、`KeyCertificatePassword`。配置 `File__Api` 指向内部 API 的 HTTPS 根地址，缺失时不会转发业务请求。认证中心须能回访站点的 `/bff/backchannel-logout`。 |
| Worker | `File__Worker__PollMilliseconds` 默认 1000，`File__Worker__LeaseSeconds` 默认 60。未设置 Groups 时每实例默认 Archive 4、Recalculate 1、MergeTags 1、Thumbnail 2、BatchFiles 2、Cleanup 1、UploadMerge 2。设置如 `File__Worker__Groups__Archive=4` 后只运行列出的组，0 表示关闭。分组部署须覆盖所有在用组。 |

- 需要[跨服务追踪](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md#跨服务追踪)时，为网关和 API 分别注入 `Nexus__HttpClients__Issuer__ClientCertificate` 和 `Nexus__HttpClients__Issuer__ClientCertificatePassword`，认证中心登记指纹。站点间不共用登录票据密钥目录。
- [Nacos](../../framework/configuration-center/deployment.md) 默认关闭。按[启动参数](../../../aspnet-core/framework/src/Nexus.Configuration.Nacos/README.md)为两个宿主分别设置 `Nacos__DataId`，同组副本使用相同配置。变更或回退均需重启。API 与 Worker 的 [UploadRetention](../../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md#上传请求恢复) 保持一致，默认空闲 24 小时，完成会话 7 天，成功请求映射及取消、过期终态各 30 天。
- [清理组](../../../aspnet-core/services/src/Nexus.File.Worker/README.md#清理和保留) 默认每 60 秒登记任务，回收站、任务明细、永久删除后的操作历史分别保留 30、90、180 天。最后版本引用消失 24 小时后才可物理回收。未登记完整对象仅报告，不自动删除。
- **多实例和 S3**按[存储配置](../../../aspnet-core/modules/file/src/Nexus.File.Storage/README.md#多实例管理)在所有副本注入一致的 `File__Locations__<别名>__DiskRoot` 或 `Endpoint`、`Bucket`、`Region`（默认 us-east-1）。管理 S3 时用密钥服务分发同一个 `File__StorageKey`，值为随机 32 字节的标准 Base64，独立备份。访问密钥通过 HTTPS 管理入口成对设置。专用私有桶需允许列举对象和分片上传、范围读写、复制分片、中止和删除。为未登记的 Multipart Upload 配置桶侧中止策略，期限必须覆盖允许的最长会话寿命和合并重试时间。成功写入新分片等操作会刷新空闲期限，不能直接把默认 24 小时当作会话总寿命。无法确认上限时先核实业务续传窗口，避免提前中止。禁止按对象年龄删除在用内容或将其转为归档存储。
- **可选预览**默认关闭。按[网络隔离要求](../../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md#可选的-kkfileview-预览)设置 `File__Preview__Renderer` 和直达签票副本的 `File__Preview__Origin`。限制 kkFileView 可信源及出站访问，专用回源路径不得经公网代理。超时 `File__Preview__TimeoutSeconds` 默认 30 秒，原件和输出各限 32 MiB。图片缩略图由 Worker 独立生成。

## 上海 COS 上线前检查

**当前禁止切换。** [本地集成验证](changes/0023-cos-implementation.md#候选版本与验证范围)覆盖磁盘和回环 SeaweedFS。候选 `175e7c07` 的 62 个项目构建通过，10 组共 303 次测试执行通过。[T07 上海实测](cos-acceptance.md#t07-上海内网实测)仍为 BLOCKED，尚缺专用环境和真实 COS 验证。下列操作只供获授权的运维在满足对应条件后执行。

首次部署按[初始化与迁移步骤](#首次部署与升级)建立 File 库，保留默认磁盘。已完成当前基线迁移的环境单独升级本功能时，无新增数据库迁移，无需重建存储实例、修改网关或发布授权清单。按[制品步骤](#生成同一版本的制品)准备同版 File API 和 Worker，先核对备份及共享位置，再按[启动顺序](#启动与验证)更新全部副本。保留原默认实例。普通 S3 未配置 `AddressingStyle` 时沿用 `Path`。任何副本仍运行仅支持路径式寻址的版本时，不启用上海位置。

1. 按[多实例配置](../../../aspnet-core/modules/file/src/Nexus.File.Storage/README.md#多实例管理)在每个 API 和 Worker 上用相同位置别名设置 `Endpoint=https://cos.ap-shanghai.myqcloud.com`、`Region=ap-shanghai`、`AddressingStyle=VirtualHost` 和完整 `Bucket`。仅业务部署指向已批准的私有标准存储桶 `nexus-files-<APPID>`。隔离验收只用专用测试桶。禁止登记、探测或清理备份桶。保持原有位置绑定。重启后逐个核对，禁止用新别名重绑同一桶。
2. 从密钥服务注入同一版 `File__StorageKey`。经 HTTPS 管理入口提交仅限当前桶对象操作的运行身份凭据，禁止使用建桶或备份身份。按需成对轮换并验证探测和历史版本读取。保留现存密文所需的保护密钥，禁止把凭据写入命令行、日志或证据。保持匿名上传关闭。
3. 各副本检查 DNS、代理与出口策略，在受限网络审计中按时间窗关联 API 上传下载和 Worker 合并清理的实际 TLS 主机与连接对端。主机应为 `<完整桶名>.cos.ap-shanghai.myqcloud.com`，仅出现一次桶名。核对实际对端均在批准的上海内网范围，且无备份桶访问。仅解析出内网地址、桶为私有或探测成功均不足以放行。代理后段无法核实时停止。
4. 按峰值并发汇总候选分片、合并中对象、已保留版本、失败重传和待回收对象。例如 1 GiB 的分片上传单次至少预留 2 GiB 的对象空间，另计重传、未中止分片和其他文件。管理页只统计已登记的 Blob，多个版本共享同一 Blob 时只计一份，候选分片和未登记的合并对象另计。另核算 API 临时盘、请求费用和当时有效额度。
5. 对照[集成结果](changes/0023-cos-implementation.md)和[同版复跑步骤](cos-acceptance.md)核实同一候选版本的 T01 至 T09。缺证据、目标漂移、权限异常、条件写冲突被覆盖、摘要不符或清场失败时保持原默认并停止。全部通过后，获授权的运维才可在目标部署登记实例，执行 `POST /api/file/storages/{id}/test`，复核默认未变，再显式执行 `POST /api/file/storages/{id}/default`。确认新会话与旧版本读取，发现异常先切回已验证可写的磁盘，再排空 COS。保留被引用位置、凭据和读取能力。

## 启动与验证

在制品根目录，先启动 Worker，再启动 API，最后启动 File 网关。以下三行分别由独立进程管理器运行，各自使用上表配置。完成验证后再开放入口。

```sh
dotnet Nexus.File.Worker/Nexus.File.Worker.dll
dotnet Nexus.File.HttpApi.Host/Nexus.File.HttpApi.Host.dll
dotnet Nexus.WebGateway/Nexus.WebGateway.dll --webroot="$PWD/file-admin"
```

从能访问内部 API 的维护终端检查。将 `File__Api` 设为同一 HTTPS 根地址。首项预期返回 Healthy，只验证进程存活。第二项无凭据应返回 401。

```sh
curl -fsS "${File__Api%/}/health"
curl -sS -o /dev/null -w '%{http_code}\n' "${File__Api%/}/api/file/files"
```

用具备 File 准入的测试账号从网关打开 `/#/explorer`。在存储配置中测试连接，确认当前默认实例可写，再按需显式切换。用独立样本上传并检查 V1、下载摘要、后台归档完成及文件历史。切换后需复核旧版本可读。上次会话仍绑定原实例。排空旧实例时先设 Draining，等待会话和活动写入结束后再设 ReadOnly。Disabled 同时拒绝读写。

在开发机的 `aspnet-core/` 用 Docker 隔离 PostgreSQL 验证发布版本的工程装配及重复迁移。预期架构检查与两个集成用例通过。真实登录、双存储和故障注入另按[集成测试说明](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#传输进程中断与真实站点)执行。

```sh
dotnet test test/Nexus.Architecture.Tests -c Release --no-build -m:1
dotnet test modules/file/test/Nexus.File.IntegrationTests -c Release --no-build -m:1 --filter 'FullyQualifiedName~MigrationTests|FullyQualifiedName~HostTests'
```

## 将新上传从 COS 切回磁盘

此处仅回退默认存储，保留 API、Worker 和两套位置。仍有 COS 会话或版本引用时，不得将任一宿主降级到仅支持路径式寻址的旧版本。切换生产前仍须满足[上线前检查](#上海-cos-上线前检查)。以下管理操作由已获授权的人员经 HTTPS 执行。

1. 在 `GET /api/file/storages` 核对两个实例的 ID、默认标记和状态。先确认各副本共享原磁盘挂载、剩余容量足够且实例为 `Enabled`，再执行 `POST /api/file/storages/{diskId}/test`。探测失败先修复，切勿先停用 COS。默认实例不可写时，两种新上传均返回 503，不会自动改投。
2. 执行 `POST /api/file/storages/{diskId}/default`，复查磁盘为唯一默认。用新请求标识上传小样本并核对落点。已创建的会话仍在原实例续传，重放同一请求标识也不会迁移会话。
3. 通过 `PUT /api/file/storages/{cosId}/status` 提交 `{"status":"Draining"}`。保留 COS 的读写权限和 UploadMerge 组，等待现有会话完成、取消或过期，确认分片写入、合并等在途写入已结束。保留失败会话的重试依据。客户端遇到 `Merged` 须再次请求完成。
4. 在同一接口显式提交 `{"status":"ReadOnly"}`。返回 409 时复核当前状态和剩余工作，仍在排空时等候后重试。成功后可继续读取历史版本。`Disabled` 连已有版本的读取也会阻断，仅供紧急停用。
5. 保留实例、位置绑定、受保护凭据及所有副本对应的 `File__StorageKey`。有 Blob、会话引用或在途写入时不可删除实例。在回退演练中重启 API 与 Worker，按同一文件 ID 核对两处历史版本及当前版本的下载摘要、受支持的预览与缩略图。只在隔离样本上演练恢复，确认追加版本且源版本仍可读。

在 `aspnet-core/` 构建后按[隔离测试说明](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#同一组传输测试切换磁盘和隔离-s3)准备环境，执行以下 T05 回归。PNG 预览使用回环服务模拟 kkFileView 透传，回源、下载和 Worker 缩略图走 File 实际实现。该测试不验证真实渲染器或上海 COS。

```sh
modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh virtual \
  'FullyQualifiedName~StorageRollbackTests|FullyQualifiedName~Drain_allows|FullyQualifiedName~Cancelled_session_with_inflight_part'
```

## 故障定位与回退

| 现象 | 处理 |
| --- | --- |
| 未登录或应用拒绝访问 | 401 重新登录，403 检查 File.Access、本站 Origin 和 X-Nexus-CSRF。认证服务不可用时核对 Issuer、证书与网络。 |
| 默认存储返回 503 | 核对默认实例状态、原路径或桶、访问凭据和写权限。系统不会自动切换到备用实例。 |
| 任务无进度或上传返回 202 | 检查任务组、数据库连接及租约。同步合并中断时等 15 分钟租约到期后重试。已到 Merged 的会话需客户端再次请求完成。关闭异步模式前先排空已受理的 UploadMerge 任务。 |
| 预览失败 | 核对回源是否直达签票副本、可信主机、文件大小和转换超时。可撤下预览配置并重启 API，浏览和传输仍可用。 |

制品或数据库回退先关闭入口，停止 API 和 Worker 并保存故障现场。仅配置或前端变动且旧制品与当前库兼容时，可恢复同版配置和站点。发生不兼容迁移时，在独立恢复目标用 `pg_restore --exit-on-error --dbname="$PGDATABASE" "$BACKUP_DIR/file.dump"` 将备份恢复至已核对的空库，配套恢复原存储快照、配置及密钥版本，确认文件引用后切回旧制品。恢复点之后的写入须先保全并核对，禁止直接覆盖。单独降级无法找回已清理的对象，也可能丢失历史、快照和目录保护标记。首次部署失败时保持入口关闭，保留新库和存储供排查。

本次为本地交付。[传输与双存储回归](changes/0018-review.md)使用磁盘和 SeaweedFS 4.59，[预览](../explorer/changes/0009-review.md)使用 kkFileView 5.0.3 与 LibreOffice 26.8.4.1 验证 PNG、PDF、DOCX。实传上限按约定测至 1 GiB，10 GiB 只验证逻辑边界。[全量容量结果](../organization/changes/0011-capacity.md)来自评审修复前，修复后复跑了[容量校准](../organization/changes/0012-review.md)。未执行生产部署或生产数据恢复。
