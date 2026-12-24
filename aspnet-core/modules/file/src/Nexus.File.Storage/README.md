# Nexus.File.Storage

[存储适配模块](NexusFileStorageModule.cs)依赖本模块 Domain。[磁盘提供程序](Disk/DiskFileStorageProvider.cs)使用有界缓冲写入临时对象，校验长度并生成 SHA-256，落盘后发布到同目录。配置说明见 [API 宿主](../../../../services/src/Nexus.File.HttpApi.Host/README.md)。[路由](Providers/StorageRouter.cs)依据实例的 Provider 在 Disk 与 S3 之间选择，未知类型拒绝操作。

[磁盘适配](Disk/DiskFileStorageProvider.cs) 写入单个分片时生成独立对象键，合并按编号串行读盘。每次复制使用 64 KiB 缓冲，同步核对分片及完整文件的 SHA-256。

重试完成时，`GetVerifiedDigestAsync` 按原对象键读取完整内容，核对长度和完整摘要。未登记完整摘要时，按已确认的各片长度和摘要逐段检查，不依赖临时分片对象。

`OpenReadAsync` 接收版本所在存储实例、对象键、偏移和长度。[磁盘读取流](Disk/DiskReadStream.cs) 直接定位到目标偏移，每次读取量最多是剩余区间长度，提前遇到 EOF 时终止传输。流由调用方释放。

## S3 兼容存储

[S3 适配器](S3/S3StorageProvider.cs)使用 AWSSDK.S3、路径式寻址和预先创建的私有桶。API 与 Worker 使用同一配置。实例的 Provider 为 `S3`，RootSetting 指向配置节，例如 `File:S3`。迁移仍创建默认磁盘实例。不要改写已有物理内容的实例。存储管理由工单 12 接入。

| 宿主环境变量示例 | 含义 |
| --- | --- |
| `File__S3__Endpoint` | HTTPS 服务根地址，回环测试可用 HTTP |
| `File__S3__Bucket` | 私有桶名 |
| `File__S3__Region` | 默认 us-east-1 |
| `File__S3__AccessKey`、`File__S3__SecretKey` | 通过宿主密钥配置注入，禁止提交真实值 |

存储身份须能读、写、删除对象，区分缺失对象和拒绝访问，支持条件写入、Range、创建、复制分片、完成及中止 Multipart Upload。客户端仅调用 File HTTP API。

普通上传按最多 8 MiB 分块处理，大于一块时上传到 S3 Multipart Upload。分片会话把远端上传标识保存在会话扩展属性。每次分片请求写入独立候选对象，避免同编号并发重传覆盖已确认内容。完成时按数据库登记的对象键顺序执行 UploadPartCopy 并合并，全程不把整个文件装入内存。空文件直接写入空对象。API 和 Worker 用[同一校验逻辑](Providers/StoredObjectVerifier.cs)流式核实完整对象。未提供整文件摘要时按已登记的分片逐段校验，ETag 只用于 S3 合并。

为候选对象和最终对象预留至少两份空间。已登记的临时对象按会话清理，定期回收由工单 13 接入。为创建后未能完成登记的远端上传配置桶侧中止策略，期限需覆盖允许的最长会话时长。禁止对有版本引用的完整对象按对象年龄清理。测试见[集成测试说明](../../test/Nexus.File.IntegrationTests/README.md)。
