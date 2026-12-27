# Nexus.File.Storage

[存储适配模块](NexusFileStorageModule.cs)依赖本模块 Domain。[磁盘提供程序](Disk/DiskFileStorageProvider.cs)使用有界缓冲写入临时对象，校验长度并生成 SHA-256，落盘后发布到同目录。配置说明见 [API 宿主](../../../../services/src/Nexus.File.HttpApi.Host/README.md)。[路由](Providers/StorageRouter.cs)依据实例的 Provider 在 Disk 与 S3 之间选择，未知类型拒绝操作。

[磁盘适配](Disk/DiskFileStorageProvider.cs) 写入单个分片时生成独立对象键，合并按编号串行读盘。每次复制使用 64 KiB 缓冲，同步核对分片及完整文件的 SHA-256。

重试完成时，`GetVerifiedDigestAsync` 按原对象键读取完整内容，核对长度和完整摘要。未登记完整摘要时，按已确认的各片长度和摘要逐段检查，不依赖临时分片对象。

`OpenReadAsync` 接收版本所在存储实例、对象键、偏移和长度。[磁盘读取流](Disk/DiskReadStream.cs) 直接定位到目标偏移，每次读取量最多是剩余区间长度，提前遇到 EOF 时终止传输。流由调用方释放。

## S3 兼容存储

[S3 适配器](S3/S3StorageProvider.cs)使用 AWSSDK.S3 和预先创建的私有桶。API 与 Worker 使用同一配置。实例的 Provider 为 `S3`，RootSetting 指向配置节，例如 `File:S3`。迁移仍创建默认磁盘实例。不要改写已有物理内容的实例。管理接口创建的实例另见下文。

| 宿主环境变量示例 | 含义 |
| --- | --- |
| `File__S3__Endpoint` | HTTPS 服务根地址，回环测试可用 HTTP |
| `File__S3__Bucket` | 私有桶名 |
| `File__S3__Region` | 默认 us-east-1 |
| `File__S3__AddressingStyle` | 省略或 `Path` 沿用路径式，`VirtualHost` 使用虚拟主机式 |
| `File__S3__AccessKey`、`File__S3__SecretKey` | 通过宿主密钥配置注入，禁止提交真实值 |

存储身份须能读、写、删除对象，区分缺失对象和拒绝访问，支持条件写入、Range、创建、复制分片、完成及中止 Multipart Upload。客户端仅调用 File HTTP API。

普通上传按最多 8 MiB 分块处理，大于一块时上传到 S3 Multipart Upload。分片会话把远端上传标识保存在会话扩展属性。每次分片请求写入独立候选对象，避免同编号并发重传覆盖已确认内容。完成时按数据库登记的对象键顺序执行 UploadPartCopy 并合并，全程不把整个文件装入内存。空文件直接写入空对象。API 和 Worker 用[同一校验逻辑](Providers/StoredObjectVerifier.cs)流式核实完整对象。未提供整文件摘要时按已登记的分片逐段校验，ETag 只用于 S3 合并。

普通写入和分片完成均要求目标不存在。恢复时，只有 GET 返回 HTTP 404 且存储错误码为 `NoSuchKey` 才能按对象缺失处理。拒绝、超时、桶缺失及未识别的 404 均返回 `Nexus.File:UploadUnavailable`，不改写目标或切换存储。上线前确认兼容服务在读取缺失对象时能返回该错误码。

为候选对象和最终对象预留至少两份空间。[Cleanup](../../../../services/src/Nexus.File.Worker/README.md#清理和保留) 按会话前缀分页列举并删除候选对象，覆盖未登记分片和远端残留上传。每页最多请求 500 项，标明有后续页却无法推进游标时保留会话供重试。Worker 需要专用桶的对象列举、删除、列举分片上传和中止权限。为创建后未能完成登记的远端上传配置桶侧中止策略，期限需覆盖允许的最长会话时长。禁止对有版本引用的完整对象按对象年龄清理或转归档。测试见[集成测试说明](../../test/Nexus.File.IntegrationTests/README.md)。

## 多实例管理

[配置接口](../../../../../docs/file/upload/openapi.yaml) 要求 File 准入。原始默认实例仍使用 `File__DiskRoot`，旧版通过宿主配置的 S3 保持兼容。已有数据的配置键、路径和桶须与上线前一致。升级前核对并备份，旧版行的物理位置在首次写入或连接测试时绑定，之前的真实位置无法从旧表反推。

1. 在 API 和所有 Worker 中以相同别名配置允许的位置，重启生效。磁盘示例为 `File__Locations__archive__DiskRoot`，值为共享绝对路径。S3 示例为 `File__Locations__cold__Endpoint`、`File__Locations__cold__Bucket` 和可选 `File__Locations__cold__Region`。只允许受信任的根地址和专用桶，禁止复用指向相同数据的符号链接或别名。
2. 管理 S3 时，通过宿主的密钥注入机制为所有进程设置相同的 `File__StorageKey`。值是由安全随机源生成的 32 字节密钥的标准 Base64。单独备份，禁止写入仓库、日志或数据库。丢失或直接更换将使旧密文不可用。存储访问凭据可通过管理接口成对轮换，保护密钥更换需协调重新设置全部实例的访问凭据。
3. 向 `POST /api/file/storages` 提交名称、提供程序和位置别名，例如 `{"name":"归档磁盘","provider":"Disk","location":"archive"}`。S3 还要经 HTTPS 提交 accessKey 和 secretKey。管理实例固定位置，访问前核对实际路径或端点和桶，配置不一致时拒绝操作。两项凭据以 AES-256-GCM 一起加密，关联实例 ID 与位置。查询省略凭据、密文和物理位置。
4. 对 Enabled 实例调用 `POST /api/file/storages/{id}/test`。磁盘在对象和分片目录中创建自动删除的临时文件。S3 创建并立即中止一次空的分片上传。测试只检查相应连接和写入能力，读取历史对象还需要读权限。成功后按需调用 `POST /api/file/storages/{id}/default`。切换前后由运维确认各副本访问同一份数据。

### 上海 COS 位置

在 API 和 Worker 上配置同一个允许的位置，例如别名 `shanghai`。用实际账号的数字 APPID 替换占位符。仅登记已批准的私有业务桶，备份桶不得登记或探测。上海验收另用专用隔离测试桶 `nexus-files-test-<APPID>` 和独立凭据。

| 环境变量 | 值 |
| --- | --- |
| `File__Locations__shanghai__Endpoint` | `https://cos.ap-shanghai.myqcloud.com` |
| `File__Locations__shanghai__Region` | `ap-shanghai` |
| `File__Locations__shanghai__Bucket` | `nexus-files-<APPID>` |
| `File__Locations__shanghai__AddressingStyle` | `VirtualHost` |

向管理入口提交 `location=shanghai` 和 `provider=S3`，不要提交 URL。虚拟主机式的端点是服务根地址，不能包含桶名或路径。桶名为单个 DNS 标签。SDK 把桶名放在主机名最前面一次。未知模式、错误的 COS 端点或签名地域会被拒绝。普通 S3 省略寻址方式或指定 `Path` 时仍用路径式，包括使用其他桶名的既有腾讯云路径式位置。上海业务桶和专用测试桶必须显式指定 `VirtualHost`，禁止登记备份桶。寻址方式不改变已绑定的端点与桶，不能通过新别名重复登记。配置或保护密钥不一致时先恢复原配置。

探测不会切换默认实例。通过后仍须按[上海内网验收](../../../../../docs/file/upload/cos-spec.md#testing-decisions)核对两个进程实际对端、条件写入和文件传输，完成验收后再由运维显式切换。轮换访问凭据时经 HTTPS 对同一实例提交一对新凭据，重新探测并核对历史版本可读。

写入使用 PostgreSQL 会话锁，须使用直连或会话级连接池，按同时写入数量预留连接并保留查询及管理余量。正在写入的连接不持有长事务。切换矩阵、查询统计口径和错误见[设计](../../../../../docs/file/upload/design.md)。

Cleanup 在专用存储内按页检查 blobs 前缀，S3 需要 ListObjectsV2 权限。磁盘与 S3 均只报告未登记的完整对象。适配器删除及枚举使用任务取消令牌。见[一致性检查](../../../../../docs/file/upload/design.md#存储清理和一致性检查)。
