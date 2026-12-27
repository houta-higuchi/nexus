# 0026 File 分片续传与失败重试

## 变更背景

[工单 #295](https://github.com/houta-higuchi/nexus/issues/295) 对应[接入规格](../cos-spec.md) T02、T03、T09。S3 目标读取失败时必须区分对象缺失、依赖异常和内容冲突。首次写入须防止覆盖同时提交的目标。

## 变更内容与范围

功能变更，限于 File 存储校验、传输与故障恢复的集成测试及说明。复用 File HTTP 的普通上传、会话补片、完成与请求找回、版本下载和独立 Worker 合并，按[操作与权限](../cos-spec.md#操作与权限)保留既有应用、主体、归属及操作校验。补充回环 S3 对象冲突和故障分类证据。

## 不涉及范围

不改变接口、清单、角色、授权、任务身份、数据模型或跨模块依赖。不新增备用写入、客户端直传和容量压测。不接触云端或变更生产配置。

## 影响分析

只有可信的对象缺失结果允许走重建路径。存储不可用时客户端需在恢复后显式重试。已确认的分片及目标对象保持原样，错误不得包含请求签名及凭据。

## 验证计划

- Integration Test 按规格 Testing Decisions 的 File HTTP 边界复用 ResumableTests、VersionTests、RecoveryTests，观察响应、下载、持久化和任务结果。磁盘、路径式及虚拟主机式回环 S3 分别记录运行范围。
- Integration Test 以实际存储效果和 S3 HTTP 响应补充验证条件写入和缺失分类，不能替代端到端和上海 COS 实测。
- Build Verification 在集成工作树构建 .NET 解决方案。

## 最终实施结果

当前为 BLOCKED。工作树基线为 `ca309c5d`。前置 #293 仍待验收，以下仅记录已执行部分。

- [S3 恢复测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Storages/S3RecoveryTests.cs)用真实 SDK 访问回环 HTTP 故障服务。修改前 `404 NoSuchEndpoint` 导致一次意外写入请求。改为仅接受 `404 NoSuchKey` 后，`NoSuchEndpoint`、`NoSuchBucket`、`403 AccessDenied` 和服务端 `400 RequestTimeout` 均返回 `Nexus.File:UploadUnavailable`，无写入请求，异常不包含服务端敏感标记。未模拟客户端等待超时。
- 复用回环脚本的隔离 SeaweedFS 启动段。路径式与虚拟主机式均验证缺失对象返回 `NoSuchKey`。以 3 字节和 8 MiB 加 1 字节分别触发同一目标的普通 PUT 和分片完成，各收到 412，按区间重新读取的原始三个字节一致。测试删除本次样本，脚本退出时移除临时桶。
- 受宿主高负载及 Docker 存储不足影响，使用 .NET 10 SDK 的 C# 编译器直接编译存储项目源码与相关测试，以临时入口调用上列测试方法。引用已构建的集成测试依赖，有 xUnit 程序集版本统一警告。检查文档相对链接及变更目录。未将直接编译计为 T09。
- [版本下载测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Files/VersionTests.cs)增加空版本下载、指定版本存储端区间和 416 断言。待复跑磁盘和隔离 S3 的 File HTTP 全流程，含 129 MiB 普通上传、1 GiB 重启补片、重复提交、登记故障、Worker 接管、显式重试及版本下载，待集成工作树执行 T09。未验证真实 COS。
