# Nexus.File.Storage

[存储适配模块](NexusFileStorageModule.cs)依赖本模块 Domain。[磁盘提供程序](Disk/DiskFileStorageProvider.cs)使用有界缓冲写入临时对象，校验长度并生成 SHA-256，落盘后发布到同目录。配置说明见 [API 宿主](../../../../services/src/Nexus.File.HttpApi.Host/README.md)。S3 适配见后续工单。
