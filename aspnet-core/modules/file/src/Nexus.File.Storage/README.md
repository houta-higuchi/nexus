# Nexus.File.Storage

[存储适配模块](NexusFileStorageModule.cs)依赖本模块 Domain。[磁盘提供程序](Disk/DiskFileStorageProvider.cs)使用有界缓冲写入临时对象，校验长度并生成 SHA-256，落盘后发布到同目录。配置说明见 [API 宿主](../../../../services/src/Nexus.File.HttpApi.Host/README.md)。S3 适配见后续工单。

[磁盘适配](Disk/DiskFileStorageProvider.cs) 写入单个分片时生成独立对象键，合并按编号串行读盘。每次复制使用 64 KiB 缓冲，同步核对分片及完整文件的 SHA-256。

重试完成时，`GetVerifiedDigestAsync` 按原对象键读取完整内容，核对长度和完整摘要。未登记完整摘要时，按已确认的各片长度和摘要逐段检查，不依赖临时分片对象。

`OpenReadAsync` 接收版本所在存储实例、对象键、偏移和长度。[磁盘读取流](Disk/DiskReadStream.cs) 直接定位到目标偏移，每次读取量最多是剩余区间长度，提前遇到 EOF 时终止传输。流由调用方释放。
