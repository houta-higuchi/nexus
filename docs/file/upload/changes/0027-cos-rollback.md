# 0027 跨实例版本读取与回退

## 变更背景

[#296](https://github.com/houta-higuchi/nexus/issues/296) 要求切换和回退默认实例时保留版本与在途上传。沿用[接入变更](0023-cos-implementation.md)，按功能变更登记。前置 [#293](0024-cos-location.md) 的 HTTP 验收尚待补齐。

## 变更内容与范围

在 File 集成测试中补充磁盘与虚拟主机式回环 S3 的切换、排空、历史读取与恢复，更新[部署说明](../deployment.md)。按[现有入口与主体](../cos-spec.md#操作与权限)复用存储管理、普通上传、分片会话、版本下载与恢复、预览、缩略图以及 Worker 合并与缩略图任务。

## 不涉及范围

不迁移历史 Blob，不删除实际存储，不接入云端或调整生产默认实例。无新增路由、权限、清单发布、跨模块依赖或数据库变更。

## 影响分析

切换仅影响新会话。误停用或丢失配置、密钥将导致历史内容不可用。测试保持两类位置并存，使用隔离库、临时凭据与样本，沿用原授权检查。

## 测试设计

沿用[Testing Decisions](../cos-spec.md#testing-decisions)约定的边界。

- T05 经 File HTTP 和独立 Worker 核对会话、各实例统计、版本历史与下载摘要、PNG 预览及缩略图。补充核对隔离磁盘实际落点。验证排空、只读和停用的拒绝结果及重启后读取。隔离测试不能证明上海 COS 兼容性。
- T09 由集成工作树统一构建 .NET 解决方案，验证宿主和测试工程编译。

## 最终实施结果

[切换回退测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Storages/StorageRollbackTests.cs)从磁盘创建 PNG 版本和上传会话，在 S3 成为默认后接续磁盘会话、向同一文件追加 S3 版本。切回磁盘并排空 S3 后重启 API 和 Worker，验证原会话、下载摘要、预览回源、缩略图、历史恢复及停用保护。预览使用回环服务模拟 kkFileView 的 PNG 透传。[在途写入测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Storages/StorageManagementTests.cs)增加非默认实例的删除冲突断言。部署说明补充切换顺序和排空条件。

两个测试类和所用夹具以 .NET 10 C# 编译器引用已有构建输出编译通过，直接编译产生两条 xUnit 引用版本警告 CS1701。Docker 磁盘已满，等待临时库启动时中止首次运行。在隔离副本将数据库启动改为独立的本机 PostgreSQL 16.16，按用例新建空库，使用回环虚拟主机式 SeaweedFS。

首次本机 PostgreSQL 运行在重启后的 S3 会话合并阶段失败。为定位失败，增加 Worker 退出和合并错误码的独立提示。复跑采用 #293 的回环代理调整，测试进程与独立 Worker 都显式绕过本机代理访问桶域名。`NEXUS_FILE_TEST_WORKER_SECONDS=600`，VSTest 仅筛选 `StorageRollbackTests`，1 项通过，0 项跳过，耗时 11 分 57 秒。未实测外部 kkFileView 或上海 COS。

[部署说明中的组合回归](../deployment.md#将新上传从-cos-切回磁盘)还包括默认不可写时两种上传拒绝且不改投、分片写入过程中禁止删除实例和转只读。受宿主负载限制，本轮未复跑这两项。文档相对链接、锚点和差异格式检查通过。T05 尚未全量通过，前置 #293 验收与 T09 待汇总，保持 BLOCKED。
