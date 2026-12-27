# 0028 取消上传与安全回收

## 变更背景

[#297](https://github.com/houta-higuchi/nexus/issues/297) 要求在虚拟主机式 S3 下验证临时对象和共享 Blob 的回收。沿用[接入变更](0023-cos-implementation.md)，按功能变更登记。前置 [#293](0024-cos-location.md) 已在两种寻址模式验证 HTTP 首次读写，T09 待汇总。

## 变更内容与范围

复用 File 的 RecycleTests、隔离 PostgreSQL、回环 S3 和真实 Cleanup Worker，按 [T06](../cos-spec.md#testing-decisions) 核对会话取消和过期、残留分片、分页、引用和保留期、孤立对象报告及失败后的重试与实例隔离。核对运行配置，更新[部署说明](../deployment.md)。

## 不涉及范围

不访问云端，不修改线上生命周期、保留策略、备份任务或生产存储。无新增路由、角色权限、清单发布、数据库变更或跨模块依赖。

## 影响分析

沿用[现有入口与主体](../cos-spec.md#操作与权限)的上传、取消、回收站、恢复、永久删除、下载及内部清理任务，按实例限制存储操作。仅在回环夹具中注入故障，核对 HTTP 响应、持久化状态、任务和存储侧结果。部署需区分 Blob 统计与暂存占用，避免桶侧生命周期误删仍在使用的内容。

## 最终实施结果

### 实施与复验范围

- 在 [RecycleTests](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Files/RecycleTests.cs) 中由回环 HTTP 服务返回标明后续页但缺失游标的响应。修改前实际 Worker 在两种列举下都把会话误标为已清理。修正 [S3 适配器](../../../../aspnet-core/modules/file/src/Nexus.File.Storage/S3/S3StorageProvider.cs)，每次最多请求 500 项，续传令牌或分片上传的组合游标无法推进时保留重试依据。沿用既有任务失败与实例隔离机制。
- [回环专项](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Files/S3CleanupTests.cs)使用独占临时桶、真实 PostgreSQL、File HTTP 和独立 Worker。通过[存储观察夹具](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Fixtures/CleanupBucket.cs)签名创建残留样本和列举实际对象。旧会话、Blob 和任务截止时间仅在本轮隔离库调整，凭据仅在测试桶对应的存储实例上更换。
- Static Analysis 核对 File 存储适配、API 和 Worker 运行配置及部署目录，未发现指向备份桶的配置。SDK 引用仍只在 File 存储适配项目，未新增路由、契约、角色权限、清单项或配置项。已补充[部署说明](../deployment.md)中桶侧期限、归档限制及 Blob 统计口径。实际部署和云端策略未核对。

### 验证结果

File 集成测试工程及引用的 API、Worker、存储适配项目构建通过，零警告、零错误。通过真实 PostgreSQL 和 Worker 复验缺失游标的两个用例，修正前均失败，修正后 2/2 通过。已检查 Bash 语法、相对链接、目录与差异。

在 `aspnet-core/` 使用 SeaweedFS 4.59 和隔离 PostgreSQL 16 执行 `modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh virtual cleanup`，2/2 通过，未跳过。测试只运行 Cleanup 组，以存储端独立列举和读取、HTTP 结果、任务和持久化记录核对以下行为。

- 取消会话的 501 个候选对象和 501 个残留分片上传跨页清空。另一过期会话的目标上传和候选分片已回收。活动会话保留原分片，提交后下载内容一致。完整对象清单在 500 个非 File 键之后的孤立对象由第二轮报告并保留。
- 两个文件共享 Blob，永久删除一份后另一份能从回收站恢复并下载。最后引用消失 23 小时后仍可从存储读取。满 24 小时时用错误的临时密钥触发 S3 删除失败，保留删除中登记和待重试任务，磁盘实例仍完成回收。恢复凭据后原任务完成，目标对象消失，磁盘上仍在用的内容可读。未在任务响应、任务记录和 Worker 输出中发现配置的回环凭据或保护密钥。

路径式兼容性和同版 T09 的最终结果由[集成记录](0023-cos-implementation.md)汇总。上述结果不代表上海真实 COS 验收。
