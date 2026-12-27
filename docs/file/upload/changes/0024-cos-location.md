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

首次 File HTTP 测试复现未知模式登记返回 200，预期 400。通过独立回环地址观测出站请求，原版会为未知模式发出请求，虚拟主机式请求缺少桶名前缀。调整后未知模式在发出请求前被拒绝。HTTPS 请求的目标为 `nexus-files-1234567890.localhost`，路径从 `/blobs/` 开始，签名地域为 `ap-shanghai`。测试端口未提供 TLS 服务，只验证请求构造。存储适配项目构建通过，零警告、零错误。完整 HTTP 回归及 T09 仍待验证。
