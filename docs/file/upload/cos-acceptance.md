# 上海 COS 候选版本复跑

[接入规格](cos-spec.md#testing-decisions) · [验收矩阵](tasks.md) · [部署与回退](deployment.md#上海-cos-上线前检查) · [本轮结果](changes/0030-cos-acceptance.md)

**T07 和 [#299](https://github.com/houta-higuchi/nexus/issues/299) 仍为 BLOCKED。** 完整实测须等 #294 至 #298 的前置验收通过，并取得上海隔离环境、独占测试位置和受限身份。禁止在生产执行。以下命令均从干净的同一候选提交的 `aspnet-core/` 目录运行。不得拼接不同候选的测试结果。

## T09 构建与 T08 静态检查

使用完整工作树、.NET 10 SDK、Bash。先在无云凭据和宿主配置的独立环境运行本地检查。保留当前提交、UTC 时间、SDK、平台、构建输出和每个项目的测试结果。检出新提交后重新构建。

```bash
set -eu
umask 077
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3 NEXUS_FILE_TEST_VIRTUAL_HOST
test -z "$(git status --porcelain)"
git rev-parse HEAD
date -u
dotnet --info
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx --no-restore -m:1
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 --logger trx
base=8830a4e0b12e7d9a3a00a9f8a6b01a04b11fa164
git merge-base --is-ancestor "$base" HEAD
git diff --check "$base" HEAD
git diff --exit-code "$base" HEAD -- modules/file/src/Nexus.File.HttpApi \
  modules/file/src/Nexus.File.Application.Contracts ../docs/file/upload/openapi.yaml \
  ../docs/file/authorization ../docs/iam/authorization gateways/src
git diff --name-status "$base" HEAD -- modules/file/src services/src ../deploy
git grep -n -E 'AWSSDK.S3|using Amazon.S3' -- modules/file/src
```

基线取本次 COS 实施登记前的提交。缺少该提交时先取齐历史。对照[操作与权限](cos-spec.md#操作与权限)和[授权接入](../../iam/authorization/integration.md)核对路由、清单、发布主体、映射和实际配置差异。代码中的 S3 SDK 只应在 File 存储适配层出现，生产配置不得携带密钥、引入新入口或扩大授权。架构检查、差异检查和代码审查结论分别记录。差异超出登记范围时停止并追查。

## T01 至 T06 隔离回归

按 [File 集成测试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md)和 [IAM 授权测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)准备本机 Docker、PostgreSQL 16、Redis、HTTPS 开发证书、SeaweedFS 4.59、Python 3、OpenSSL、支持 SigV4 的 curl。保证 `localhost` 和任意测试桶的 `<桶名>.localhost` 只解析至回环，至少预留 4 GiB 可用临时空间。沿用上节环境和 Debug 构建。

```bash
set -eu
file=modules/file/test/Nexus.File.IntegrationTests
iam=modules/iam/test/Nexus.Iam.IntegrationTests
test -f "$iam/Gateway/FileStorageAuthorizationTests.cs"
test -f "$file/Storages/S3LocationTests.cs"
dotnet test "$file" --no-build -m:1 --logger trx
dotnet test "$iam" --no-build -m:1 --logger trx \
  --filter 'FullyQualifiedName~FileStorageAuthorizationTests|FullyQualifiedName~FileMigrationTests|FullyQualifiedName~FileBatchAuthorizationTests'
"$file/Fixtures/run-s3.sh" probe
"$file/Fixtures/run-s3.sh" virtual probe
"$file/Fixtures/run-s3.sh"
"$file/Fixtures/run-s3.sh" virtual
"$file/Fixtures/run-s3.sh" virtual \
  'FullyQualifiedName~StorageRollbackTests|FullyQualifiedName~Drain_allows|FullyQualifiedName~Cancelled_session_with_inflight_part'
"$file/Fixtures/run-s3.sh" cleanup
"$file/Fixtures/run-s3.sh" virtual cleanup
```

磁盘回归会跳过需要专用桶的用例。T05 另在虚拟主机式回环桶执行[跨实例回退](deployment.md#将新上传从-cos-切回磁盘)。T06 两次 `cleanup` 调用各自启动独占回环桶，执行[跨页清理与删除重试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Files/S3CleanupTests.cs)。分别核对这三次专项的 TRX。

脚本生成回环专用凭据、临时数据目录和独占桶。**禁止提供云地址、真实凭据或改指共享实例。** 默认 TRX 位于各测试项目的 `TestResults/`，S3 脚本输出到 File 集成工程的 `obj/s3-results/`。逐条保存命令、退出码、对应 TRX 和通过、失败、跳过数量。零匹配或必需用例跳过均不能通过。按各工单的同版说明补跑专用筛选或依赖外部服务的用例。

| 编号 | 核对重点 |
| --- | --- |
| T01 | StorageManagement、StorageCredentials、S3Location，探测无残留，不自动切换。轮换、重启、未知别名和位置漂移。 |
| T02 | Resumable、Version，空文件、129 MiB、1 GiB、乱序补片、请求重放、版本摘要、206 和 416。 |
| T03 | Recovery、Resumable，合并中断、登记失败、相符重试、同长度冲突、拒绝、超时和缺失，无备用位置误写。 |
| T04 | FileStorageAuthorization、FileMigration、FileBatchAuthorization，网关和直调、未登录、无准入、撤权、授权依赖故障、无误写和日志脱敏。 |
| T05 | StorageManagement、Version、Preview，跨实例读取和恢复、预览与缩略图、活动会话、回退和停用。 |
| T06 | Recycle、Cleanup，独立 Worker 的取消、过期、分片中止、共享引用、保留期、孤立对象和失败重试。 |

## T07 上海内网实测

先从相同候选构建并按[首测说明](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Cos/README.md)在获授权环境单独完成 #298。确认已清场，再用新的进程复跑扩展场景。仅可用无并发写入、未启用版本控制的空白私有测试桶 `nexus-files-test-<APPID>`。禁止使用业务、备份或建桶身份。提前批准请求费用与临时空间，1 GiB 样本至少需要候选与合并对象两份空间，另计普通上传、故障样本和重试。预置测试镜像与依赖。

**仅限获授权的上海隔离进程。** 独立注入 `COS_TEST_BUCKET`、批准的精确内网 IPv4 列表 `COS_TEST_PEERS`、密钥服务提供的 `COS_TEST_ACCESS` 和 `COS_TEST_SECRET`。保留直连限制和出站白名单。禁止调试回显、代理、外部宿主配置、AWS、S3 或回环测试环境变量。此处不运行构建、回环夹具或常规测试。

```bash
set +x
set -eu
umask 077
file=modules/file/test/Nexus.File.IntegrationTests
NEXUS_FILE_COS_SMOKE=isolated-shanghai NEXUS_FILE_COS_ACCEPTANCE=isolated-shanghai \
  dotnet "$file/bin/Debug/net10.0/Nexus.File.IntegrationTests.dll" --cos-acceptance
```

[扩展入口](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Cos/CosAcceptance.cs)在新 PostgreSQL、File TestServer、独立 Worker 进程中重跑首测，覆盖普通 PUT 和分片 Complete 冲突保护。随后自动检查以下结果。

- 空文件、129 MiB 普通上传、1 GiB 乱序分片。停掉接收首批分片的 API 宿主，启动新宿主后按请求标识仅补缺片。核对合并、重复完成和查回结果、完整 SHA-256、尾部 3 字节及越界响应。
- 使用测试会话验证未登录、无准入与授权依赖故障。磁盘 V1 追加 COS V2，在有活动会话时切回磁盘，排空期间提前转只读应返回 409。原会话完成后转只读，恢复旧版追加 V3。停用 COS 时 V2 不可读，重新启用后再次核对内容。
- 取消会话后确认远端上传已中止且候选分片仍在。独立观察端对同一静止清单以每页两键执行 ListObjectsV2，检查续页、重复和遗漏。Cleanup Worker 完成后确认候选消失且已引用内容可读。全部断言通过后才进行最终清场。清单必须完整、无未完成上传，每个键与本次 API 或独立 Worker 的成功条件写入证据匹配后才允许删除。删除后复查清单为空。

**扩展入口返回 0 只证明已执行断言。** 分页观察端不能证明 Worker 已跨过 500 键的业务分页边界。TestServer 使用测试会话，不能证明已部署网关和真实撤权。结合 T01 至 T06 同版自动化证据逐项核对。仍缺少的真实 COS 对应断言（如故障恢复、预览及缩略图、过期与共享引用回收）须补充专用隔离自动化，禁止把破坏性回环用例改指 COS。未补齐时保持 BLOCKED。

## 判定与清场

记录两个进程的脱敏主机、批准范围内的实际连接对端、请求数、冲突状态、下载长度和摘要、完成与清理任务结果。结合独立网络与存储审计核对直连、复制分片、范围读取和未访问备份桶。禁止以 DNS、健康检查、探测、回环成功或人工确认代替运行证据。

若异常退出，不自动清场。保留阶段、退出码、最后成功证据和 `cleanup OK` 是否出现。清场失败或被中断时隔离该测试位置，通过受限审计关联本轮精确样本和上传标识，无法确认归属的对象保留并报告。禁止清空桶、按前缀批删或在有残留时直接重跑。无论是否清场，任一必要断言失败都停止切换。

按 T01 至 T09 分项记录候选 SHA、环境、自动化命令、断言范围、缺项、清场和证据位置。原始 TRX 和网络记录受限保存，公开摘要不得包含访问凭据、令牌、完整桶名、对象键、内网地址或原始异常。不得将通过验收视作生产切换指令。
