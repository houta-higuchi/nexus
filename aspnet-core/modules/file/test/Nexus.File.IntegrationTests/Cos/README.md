# 上海 COS 首次实测（#298）

[T07](../../../../../../docs/file/upload/cos-spec.md#testing-decisions) 当前为 **BLOCKED**。常规 dotnet test 只跑离线保护测试，回环 S3 脚本不得用于云端。以下入口仅在 #293 通过、上海隔离环境获授权后运行。任何阶段失败都停止切换。

## 运行条件

- 在与目标部署相同的上海内网、DNS、路由与出口策略下运行。仅支持直连。禁止额外代理，出口策略只允许专用 COS 虚拟主机经 HTTPS 访问预先核准的内网对端，防止解析漂移。应用内观测在连接建立后生效，不能替代出口限制。
- 独占且空白的私有标准存储测试桶，未开启版本控制，无并发写入者。仅允许 `nexus-files-test-<APPID>`。受限身份只能访问此桶的对象和分片上传，需具备上传、下载、复制、合并、中止、列举和删除本轮样本的权限。不得使用业务、备份或建桶身份。
- .NET 10、Docker 本机引擎、PostgreSQL 16 测试镜像与支持 SigV4 的 curl。当前目录为 aspnet-core。先构建，再从密钥服务向本次进程注入 `COS_TEST_ACCESS`、`COS_TEST_SECRET`。禁止把值写入参数、代码、日志或构建环境。设置 `COS_TEST_BUCKET` 为完整测试桶名，`COS_TEST_PEERS` 为经网络管理员确认的精确 IPv4 列表（逗号分隔，限 10/8 或 100.64/10），不能直接信任 DNS 返回值。

```sh
file=modules/file/test/Nexus.File.IntegrationTests
dotnet build "$file" -m:1
dotnet test "$file" --no-build --filter 'FullyQualifiedName~IntegrationTests.Cos.'
# 仅限获授权的上海环境
NEXUS_FILE_COS_SMOKE=isolated-shanghai dotnet "$file/bin/Debug/net10.0/Nexus.File.IntegrationTests.dll" --cos-smoke
```

## 验收与失败处理

本入口通过 FileApiTestBase 启动全新 PostgreSQL 和进程内 File TestServer，使用测试登录会话。只切换临时库默认值。Worker 由单独进程启动，仅读取该测试库中的加密凭据。两个进程各自校验 DNS、代理及 .NET HTTP 连接事件，以连接 ID 将请求与 TLS 主机、实际内网对端对应。保留脱敏输出、代码版本、时间、环境批准记录和失败阶段。禁止保存请求头、原始 URL 或完整异常。

核对探测后没有未完成分片上传，回读普通文件与 Worker 合并版本的字节及 SHA-256，检查对象标准存储与冲突不发布。以存储侧同键写入补测普通 PUT 及分片 Complete 的原子保护。按目标 HTTPS 主机、精确对象键及带 `If-None-Match: *` 的原请求核对 412。普通写入须为 PUT，查询为空或仅含 SDK 的 `x-id=PutObject`，分片完成须为带单个非空 `uploadId` 的 POST。初始化、上传分片或其他请求的失败不能作为冲突证据。两条路径都要验证原件未变化。

独立 curl 只用于核对存储结果及定向清理。所有场景通过后才开始最终清场。API 和独立 Worker 分别记录成功条件写入的对象键摘要，由本轮 Worker 经进程管道交给父进程。删除前检查整份清单，每个对象都必须对应成功创建的精确键。观察端无法确认剩余上传标识的归属，因此任何残留上传、未知对象或清单不完整都会阻止清场。中断或失败时保持隔离，依据受限审计记录确认精确对象键和上传标识，只处置已确认归属的残留。禁止批删、按键中止所有上传，或在未重新核实空桶前重跑。通过本轮也不能代替 #299 全流程或触发生产切换。

## 完整验收

[同版复跑步骤](../../../../../../docs/file/upload/cos-acceptance.md#t07-上海内网实测)列出 #299 的前置条件、独立开关和断言范围。扩展入口重新执行首测，另含大文件、重启、回退和清理。禁止直接启动内部 Worker 命令。T07 仍为 BLOCKED。
