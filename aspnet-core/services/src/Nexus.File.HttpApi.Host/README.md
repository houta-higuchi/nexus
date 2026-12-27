# Nexus.File.HttpApi.Host

通过 [DbMigrator](../Nexus.DbMigrator/README.md) 迁移独立数据库。为宿主配置 `ConnectionStrings__File`。可按 [Nacos 启动配置](../../../framework/src/Nexus.Configuration.Nacos/README.md) 使用独立 Data ID，重启后生效。

在 aspnet-core 执行 `dotnet run --project services/src/Nexus.File.HttpApi.Host`。通过 `GET /health` 检查进程存活。启动不执行迁移，健康检查不探测数据库。

S3 实例的宿主配置见[存储适配器](../../../modules/file/src/Nexus.File.Storage/README.md)。两种存储共用以下传输接口，Worker 与 API 使用相同的实例配置。

[批量任务授权](../../../../docs/iam/authorization/task-identity.md#file-批量任务)使用独立的 IAM 决策地址和执行器凭据。与网关、Worker 一起配置。已接管的隔离副本按[退役步骤](../../../../docs/iam/authorization/file-migration.md#分批启动)同步目录版本和共享磁盘标记。未确定文件范围的操作不能仅凭应用准入执行。

## 磁盘普通上传联调

在独立测试环境执行 [File 迁移](../Nexus.DbMigrator/README.md#file-迁移)。迁移登记一个默认磁盘实例。为所有副本配置指向同一持久目录的绝对路径 `File__DiskRoot`，授予进程读写权限。已有内容时保持该目录与实例的对应关系，切换目录不会迁移数据。ASP.NET Core 表单缓冲超出内存阈值会使用临时磁盘，需为 `ASPNETCORE_TEMP` 或系统临时目录预留空间。

`File__AllowAnonymousUpload` 默认关闭，仅环境名为 `Testing` 或 `Development` 时可显式启用，重启生效。此开关只放行普通上传和分片会话操作，不创建用户身份。未登录且未启用联调时返回 401。携带 Authorization 的请求始终校验身份。联调仅绑定隔离网络或本机回环地址。

在 aspnet-core 目录设置好测试库连接串和 `File__DiskRoot` 后启动。另开终端，用本地文件执行第二条命令。

```sh
DOTNET_ENVIRONMENT=Testing File__AllowAnonymousUpload=true dotnet run --project services/src/Nexus.File.HttpApi.Host -- --urls http://127.0.0.1:5086
curl --fail-with-body -F 'file=@./README.md' http://127.0.0.1:5086/api/file/files
```

成功返回文件 ID、V1 和待归档状态。默认实例不可写时返回 503 和 `Nexus.File:DefaultStorageUnavailable`。归档由独立 Worker 异步执行，见[部署指南](../../../../docs/file/upload/deployment.md)。详见[传输设计](../../../../docs/file/upload/design.md)。

## 磁盘分片续传

先应用 ResumableUpload 迁移。沿用上述联调环境和开关。创建会话时提供原始名称、完整字节数及可选的 SHA-256 十六进制摘要。新文件元数据可提供 fileName、description 和 properties。以下示例需要 curl 与 jq。

```sh
base=http://127.0.0.1:5086/api/file/uploads
id=$(curl --fail-with-body -sS -H 'Content-Type: application/json' \
  -d '{"originalFileName":"example.txt","fileSize":3}' "$base" | jq -r .uploadId)
printf abc | curl --fail-with-body -X PUT -H 'Content-Type: application/octet-stream' --data-binary @- "$base/$id/parts/1"
curl --fail-with-body "$base/$id"
curl --fail-with-body -X POST "$base/$id/complete"
```

客户端从 1 开始编号，按创建时返回的 partSize 切分，末片只发送剩余字节。GET 返回已接收闭区间，重启后只补缺片。完成请求默认同步合并，另一个请求正在合并时返回 202，已完成时返回同一结果。取消未完成的会话用 `DELETE /api/file/uploads/{uploadId}`。分片写入与取消成功均返回空的 204。

两种入口均限制单文件最多 10 GiB。普通上传仅此路由放宽 Kestrel 请求限制至文件上限加 8 MiB，表单文件超过 64 KiB 缓冲阈值后写入临时磁盘。代理也需要相应的请求大小和超时配置。分片上传默认 8 MiB，临时对象位于 `parts/{会话 ID 无连字符}/`。请给分片与合并对象预留至少两份文件的空间，另计并行请求和重试开销。已完成及取消会话的临时数据由 [Worker 清理组](../Nexus.File.Worker/README.md#清理和保留)定期回收。

## 分片异步完成

先应用 FileTaskLeases 迁移并启用至少一个 [Worker](../Nexus.File.Worker/README.md) 的 UploadMerge 组，再在各 API 副本设置 `File__AsyncUploadCompletion=true` 并重启。普通表单上传维持同步。API 与 Worker 分别读取各自的 Nacos 启动快照，使用同一数据库、磁盘目录和保留期限。

分片完成返回 202 时按 uploadId 查询。成功后返回 Completed。若出现 completionError，先处理错误，再重新调用完成。Uploaded 需要再次合并，Merged 可复用已有完整对象。关闭选项前保留 Worker 直至排空已受理任务。详情见[传输设计](../../../../docs/file/upload/design.md#并发完成与冲突修正)。

## 上传请求恢复

先应用 UploadRequestRecovery 迁移。两种上传都可在 metadata 中提供 requestId，建议为每次新上传生成 UUID。普通上传会在已有的表单缓冲上计算 SHA-256，再登记请求。重放时必须使用首次创建参数。相同标识和不同内容返回 409。匿名联调请求共用测试范围。已登录用户按身份隔离请求标识，只有创建者能继续会话。

```sh
base=http://127.0.0.1:5086/api/file/uploads
request=$(uuidgen)
curl --fail-with-body -H 'Content-Type: application/json' \
  -d "{\"originalFileName\":\"sample\",\"fileSize\":3,\"metadata\":{\"requestId\":\"$request\"}}" "$base"
id=$(curl --fail-with-body -sS "$base/by-request/$request" | jq -r .uploadId)
curl --fail-with-body -X PATCH -H 'Content-Type: application/json' -d '{"fileName":"新名称"}' "$base/$id/metadata"
```

找回时若已完成，直接使用返回的文件和版本信息。新文件未完成时可修正 fileName、description、properties，省略的字段保留原值。提交遇到暂时故障且完整对象已落盘时，重试 `POST /api/file/uploads/{uploadId}/complete` 即可，无须再发送文件。普通上传未传完时重发原表单。取消或过期后改用新标识。

各副本使用同一组正整数配置，重启生效。空闲期限在创建和有效活动时写入，完成或取消保留期限在相应事件发生时写入。过期会话按原空闲期限加终态保留天数判断。超期记录不再可查，物理回收由 Worker 清理组处理。

| 环境变量 | 默认值 | 作用 |
| --- | ---: | --- |
| `File__UploadRetention__IdleHours` | 24 | 未完成会话的空闲小时数 |
| `File__UploadRetention__SessionDays` | 7 | 完成后按 uploadId 查询的天数 |
| `File__UploadRetention__ResultDays` | 30 | 完成后独立保留请求映射和结果的天数 |
| `File__UploadRetention__TerminalDays` | 30 | 取消或过期后保留终态的天数 |

## 网关登录与版本操作

站点按 [WebGateway](../../../gateways/src/Nexus.WebGateway/README.md) 配置 Site=File 和 File__Api。File API 设置同一 HTTPS 根地址 `Issuer`，并信任认证中心证书。API 以收到的 Bearer 请求 `GET /auth/session?application=File`，复核登录及应用准入。未登录返回 401，应用拒绝返回 403，认证依赖故障返回 503。联调开关不放行匿名下载和恢复。

使用[跨服务追踪](../../../gateways/src/Nexus.WebGateway/README.md#跨服务追踪)时，为 File API 单独配置 `Nexus__HttpClients__Issuer__ClientCertificate`、`Nexus__HttpClients__Issuer__ClientCertificatePassword`，在认证中心登记指纹。客户端证书仅用于同源 HTTPS 的 /auth/session。超时 `Nexus__HttpClients__Issuer__Timeout` 默认 10 秒。

先应用 VersionDescription 迁移。普通上传和分片上传均可在 metadata 传 fileId、baseVersion、可选 versionDescription 和 requestId。以 V3 为基础并发提交时只有一个 V4。失败方按 requestId 找回已合并会话，确认后用 `PATCH /api/file/uploads/{uploadId}/metadata` 发送 `{"baseVersion":4}`，再请求完成。追加保留已有文件属性，无须重新归档。

登录用户可用 `POST /api/file/files/{fileId}/versions/{versionId}/restore` 提交当前 baseVersion 恢复历史内容。下载当前版本用 `GET /api/file/files/{fileId}/download`，固定版本用 `GET /api/file/files/{fileId}/versions/{versionId}/download`。续传提供 Range 与前次 ETag 作为 If-Range。收到 200 时丢弃旧片段，只有 206 可按 Content-Range 拼接。详见[传输契约](../../../../docs/file/upload/openapi.yaml)。

## 虚拟目录与文件管理

[管理接口](../../../../docs/file/organization/openapi.yaml) 始终要求 File 应用登录和准入。新文件的上传元数据可指定 directoryId。分页浏览目录、文件及其来源时 page 默认 1，pageSize 默认 20、最大 100。非空目录删除需要 confirm=true，超过 500 个目录及文件关联时登记 [BatchFiles](../Nexus.File.Worker/README.md) 任务。

## 多存储配置

[上海 COS 位置](../../../modules/file/src/Nexus.File.Storage/README.md#上海-cos-位置)要求两个宿主均设 `File__Locations__<别名>__AddressingStyle=VirtualHost`，使用相同的 HTTPS 区域端点、完整桶名及 `Region=ap-shanghai`。普通 S3 省略寻址方式保持路径式。API 探测会创建并中止一次空分片上传，默认实例保持不变，Worker 读写另行验证。

API 和 Worker 共享同一数据库、受信任位置别名 `File__Locations__<别名>__…` 及 S3 凭据保护密钥 `File__StorageKey`。见[部署与密钥说明](../../../modules/file/src/Nexus.File.Storage/README.md#多实例管理)。配置变动后重启，原位置不可改作其他用途。写入并发占用对应数据库会话，预留管理请求连接。

## 可选的 kkFileView 预览

默认关闭。先部署[缩略图迁移与 Worker](../Nexus.File.Worker/README.md)，再按需启用文档预览。File API 的两个地址都必须是服务根地址，无用户信息、路径、查询和片段。配置通过各副本启动快照生效。

| 环境变量 | 含义 |
| --- | --- |
| File__Preview__Renderer | 私有 kkFileView v5.0.3，例如 https://preview.internal/ |
| File__Preview__Origin | kkFileView 回到**签发票据的 API 实例**的地址，例如 https://file-api-1.internal/ |
| File__Preview__TimeoutSeconds | 两次 HTTP 请求合计超时，1～120 秒，缺省或越界取 30 秒 |

只允许 API 访问预览服务和转换缓存。关闭演示、外部上传及非必要功能。kkFileView 使用 PDF 模式、LibreOffice、与 Renderer 一致的 base URL，将 KK_TRUST_HOST 限定到回源主机。网络出站只允许这些主机的回源端口和内部 Office，禁止任意跳转及外部取件。在私网入口仅允许 kkFileView 对 `/internal/file-preview/` 发起 GET，不将它暴露给 WebGateway 或公网。生产环境使用可信 HTTPS。多个副本分别配置直达实例的 Origin，不能随机负载均衡。仅限隔离本机联调使用回环 HTTP。

回源 URL 携带临时随机票据，转换结束立即撤销。关闭或脱敏 kkFileView 和代理中的请求 URL、查询和原始异常日志。按文件保留及删除策略清理私有转换缓存，浏览器永远通过 File 重新授权。升级 kkFileView 前验证模板、回源和转换文件名，适配器不跟随重定向或模板地址。见[预览设计](../../../../docs/file/explorer/design.md#kkfileview-预览与缩略图)。

## 隔离授权迁移

[File 存量入口切换与相容回退](../../../../docs/iam/authorization/file-migration.md)说明 Testing 环境的批次、版本、范围适配器和拒绝条件。未评审的操作保持关闭。迁移批次只支持无目录、无标签的新文件上传，分片合并在当前请求中完成。
