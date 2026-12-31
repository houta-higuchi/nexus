# 0024 S3 存储位置寻址与首次读写

## 变更背景

[#293](https://github.com/houta-higuchi/nexus/issues/293) 需要在现有 File 管理操作中支持上海 COS 虚拟主机式寻址。沿用[功能变更](0023-cos-implementation.md)和[接入规格](../cos-spec.md)。

## 变更内容

按受信任位置选择 S3 寻址方式。校验位置、签名地域与桶名，保留旧配置和物理位置绑定。补充两宿主配置、连接探测说明和回环测试。

## 变更范围

File 存储适配和集成测试。沿用[现有入口与主体](../cos-spec.md#操作与权限)的存储登记、轮换、查询、探测、切换、上传、版本下载及 Worker 合并，无新增入口或授权。

## 不涉及范围

不修改数据库结构、公开契约、角色及发布清单，不改生产默认实例，不访问云端、业务桶或备份桶。T07 留待上海独立实测。

## 影响分析

API 和 Worker 必须部署相同的位置与保护密钥。沿用 File 存储适配的 SDK，不增加模块依赖。不将寻址方式纳入物理位置身份。无效位置须在存储访问前拒绝。

## 测试设计

沿用[Testing Decisions](../cos-spec.md#testing-decisions)指定边界。

- T01 通过 File HTTP、真实 PostgreSQL、独立 Worker 和回环 SeaweedFS 核对登记、探测、默认实例、轮换及持久化与日志脱敏。存储侧仅补充请求目标和残留上传等 HTTP 响应无法证明的事实。不推断生产网络或权限。
- T02 通过 File 普通上传和下载核对版本、长度和摘要。大文件与故障恢复由后续工单验证。
- T08 检查架构、配置、路由、契约和授权范围，不能替代实际文件传输。
- T09 构建 .NET 解决方案，验证 API、Worker 与测试工程编译，不证明生产可用。

## 最终实施结果

已在 S3 适配器中加入受信任位置的 `AddressingStyle`，默认 `Path`，显式 `VirtualHost` 交给 SDK 生成域名。上海 COS 限定 HTTPS 区域端点、签名地域、业务或专用测试桶名。两宿主复用[部署配置](../../../../aspnet-core/modules/file/src/Nexus.File.Storage/README.md#上海-cos-位置)。已扩展[回环夹具](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#同一组传输测试切换磁盘和隔离-s3)。

首次 File HTTP 测试复现未知模式登记返回 200，预期 400。通过独立回环地址观测出站请求，原版会为未知模式发出请求，虚拟主机式请求缺少桶名前缀。调整后未知模式在发出请求前被拒绝。HTTPS 请求的目标为 `nexus-files-1234567890.localhost`，路径从 `/blobs/` 开始，签名地域为 `ap-shanghai`。测试端口未提供 TLS 服务，只验证请求构造。另对回环 SeaweedFS 执行真实分片初始化、候选写入、复制合并和下载校验，结果一致。

### T01、T02 小文件

- 通过 File HTTP 操作。路径式和虚拟主机式各跑 [S3LocationTests](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Storages/S3LocationTests.cs) 与 [StorageCredentialsTests](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Storages/StorageCredentialsTests.cs) 两项，分别通过 2/2，无跳过。两次均在独占桶签名列举，确认没有残留分片上传。
- 未知模式、未知或非法别名、地域错配、重复桶名前缀、无效桶及重复物理位置均被拒绝。失效凭据探测返回 503，成对轮换并改名后探测成功。探测后默认磁盘不变，显式切换后普通上传得到 V1 和 3 字节。重启 API 后指定版本下载 SHA-256 为 `ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad`。改指其他桶时拒绝下载和上传，恢复位置后原版本可读。独立 Worker 成功合并新内容。响应、持久化记录及 API 和 Worker 日志未发现明文凭据。
- Docker 虚拟磁盘已满，临时容器初始化返回 `No space left on device`。内存盘重试也遇到容器启动与回收超时。最终在测试产物的独立副本中仅替换数据库启动夹具，用 SHA-256 校验过的 PostgreSQL 16.16 本机程序创建临时集群，每个用例单独新建空库，执行相同迁移。未改共享数据库、Docker 服务或仓库公共测试基座。通过 `NEXUS_FILE_TEST_WORKER_SECONDS=900` 给独立进程预留启动时间。
- 首次虚拟主机式回归中，子进程清空环境后使用了系统代理。实测系统默认代理绕过 `localhost`，没有绕过 `<桶名>.localhost`。隔离脚本和测试子进程改为显式绕过回环地址，其他请求使用不可达的回环代理，重跑通过。该变更仅用于本地夹具，不能证明上海内网路径。

### T08、T09

检查差异、项目引用和文档链接，SDK 仍仅由 File 存储适配项目引用。无路由、契约、授权清单、生产配置或跨模块依赖变更。存储适配和集成测试工程分别构建通过，零警告、零错误。由于同机资源紧张，局部编译关闭共享编译与分析器。完整解决方案构建和架构测试由[集成验证](0023-cos-implementation.md)统一执行，本记录不提前认定 T09 通过。
