# Nexus.File.IntegrationTests

用隔离 PostgreSQL 测试 File 迁移与宿主、普通上传、并发重复内容和归档提交故障。需本机 Docker，执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests`。常规验证使用 `--filter 'NexusSuite!=IsolatedS3&FullyQualifiedName!~CapacityTests&FullyQualifiedName!~Isolated_renderer'`，专用环境另行验证。

[续传测试](Uploads/ResumableTests.cs) 还需可绑定随机端口的本机回环地址，以及至少 3 GiB 可用临时空间。Kestrel 实传样本分别为 129 MiB 普通上传和 1 GiB 分片上传。

[恢复测试](Uploads/ResumableTests.cs) 使用 Kestrel、隔离 PostgreSQL 和临时磁盘。四种故障组合在合并结果登记或归档事务提交时通过延迟触发器模拟临时数据库错误。重启 API 之前移除故障和分片临时文件，测试只靠完整对象重试提交。另测映射在完成会话移除后独立找回，以及取消和过期终态在分片移除后仍生效。

[版本与下载](Files/VersionTests.cs) 使用隔离 PostgreSQL、临时磁盘与测试宿主。通过测试 HTTP 处理器提供认证中心公开会话响应，检查请求身份隔离和应用拒绝。覆盖两种入口追加、并发版本冲突与修正、恢复、版本归属、强 ETag 续传和范围响应。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~VersionTests`。

[Worker 测试](Tasks/WorkerTests.cs) 通过隔离数据库和多宿主验证领取、续租、接管、游标恢复、失租回滚、分类重试、七组并发和实例配置隔离。使用受控处理器占满各组，覆盖续租周期和重启。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~WorkerTests`。分片异步完成见[续传测试](Uploads/ResumableTests.cs)。

[目录测试](Directories/DirectoryTests.cs) 共用[文件 API 测试宿主](Fixtures/FileApiTestBase.cs)。覆盖目录、上传目标、分页、剪切、复制、并发来源、非空删除及 Worker 分批处理。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~DirectoryTests`。

[资源管理器测试](Files/ExplorerTests.cs) 在 File HTTP 入口验证分页前的目录精确名称、转义路径段、列表去重、排序、标签与版本页。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~ExplorerTests`。

[标签测试](Tags/TagTests.cs) 验证 PostgreSQL 关联约束、并发同值、两种上传、元数据修正、生命周期、文件标签修订、归档登记和副本。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~TagTests`。

[范围标签测试](Tags/ScopedTagTests.cs)验证受控数据下的范围与文件配对、旧接口隔离、应用服务直调和归档路径规划。[迁移测试](Tags/ScopedTagMigrationTests.cs)验证保留无范围旧值、大小写、联合唯一性和降级保护。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~ScopedTag`。范围操作未对外开放，详见[实施边界](../../../../../docs/file/recognition/changes/0004-scoped-tags.md)。

[归档测试](Archives/ArchiveTests.cs) 覆盖规则管理、双修订号、真实 Worker、异常、启停与维护关系。在隔离 PostgreSQL 以触发器记录事务并在移除来源后注入可重试错误。并发归档用例初始只启动归档组，确认未调度额外任务，再启动重算并验证待删除目录阻止写入。恢复时先等待批量删除完成，再由归档组重建同名目录并检查来源。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~ArchiveTests`。

[合并与批量任务](Tasks/MergeBatchTests.cs) 使用隔离 PostgreSQL、API 和 Worker 验证冲突清单、并发修订、重算、任务过滤、暂停恢复、重试及取消。用数据库行锁控制处理位置，不依赖固定延时。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~MergeBatchTests`。

## 同一组传输测试切换磁盘和隔离 S3

在 `aspnet-core/` 构建解决方案后执行。以下命令使用同一组 [ResumableTests](Uploads/ResumableTests.cs) 和 [VersionTests](Files/VersionTests.cs)。需要 Docker、Bash、Python 3、OpenSSL、支持 SigV4 的 curl 以及 PATH 中的 SeaweedFS 4.59 单文件程序 weed，或用 WEED_BIN 指定其绝对路径。为每次回归预留至少 4 GiB 本地空间。

```bash
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 \
  --filter 'FullyQualifiedName~ResumableTests|FullyQualifiedName~VersionTests' --logger trx
modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh
```

[脚本](Fixtures/run-s3.sh)仅监听本机回环，生成临时端口、目录、桶和测试凭据，退出时关闭服务并移除该次目录。传入一个 VSTest 筛选表达式可单独复跑，例如 `Fixtures/run-s3.sh 'FullyQualifiedName~Range_resume'`（从测试工程根目录执行）。脚本不下载或安装软件。

虚拟主机式测试使用同一脚本，将首个参数设为 `virtual`，可在第二个参数传入筛选表达式。`probe` 专项只跑存储位置和凭据测试，结束后列举独占桶确认无残留分片上传。要求本机能将 `localhost` 和随机桶的 `<桶名>.localhost` 解析至回环地址。脚本启动临时 SeaweedFS 并校验解析，使用 `ap-shanghai` 签名。虚拟主机式脚本和测试子进程对回环地址设置代理例外，使用不可达的本机代理，防止系统代理转发临时桶请求。回环数据传输使用 HTTP，不能证明上海内网连通性、云端证书或 COS 兼容性。不得为运行本脚本配置云地址或正式密钥。

```sh
modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh probe
modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh virtual probe
```

[S3 恢复测试](Storages/S3RecoveryTests.cs)可通过 `Fixtures/run-s3.sh virtual 'FullyQualifiedName~S3RecoveryTests'` 单独运行。省略 `virtual` 可复测路径式寻址。回环 HTTP 服务模拟拒绝、服务端超时及非对象缺失的 404。条件写入用例需启用脚本的真实回环桶，分别检查 PUT 和分片完成的 412 及原始字节。未启用 S3 时仅验证故障分类。File HTTP 的重放及独立 Worker 接管另见[恢复测试](Tasks/RecoveryTests.cs)。

已有独立的回环 S3 临时实例时，可以设置 `NEXUS_FILE_TEST_S3=1` 并向测试进程提供 `S3_URL`（无末尾斜杠）、`S3_BUCKET`、`AWS_ACCESS_KEY_ID` 和 `AWS_SECRET_ACCESS_KEY`，直接使用上面的 dotnet test 命令。该方式需自行销毁该次隔离实例。不要使用共享桶或正式密钥。[测试夹具](Fixtures/TransferStorage.cs)只更换空白测试库的默认实例，并清空磁盘配置。另有凭据测试使用同一隔离环境，默认脚本同时执行。

用例通过 File HTTP 接口操作，客户端不签名存储请求。上传路径覆盖 129 MiB 普通上传和 1 GiB 乱序分片，API 重启后补片，Worker 异步合并和冲突重试。完成登记失败时移除分片，等长篡改完整对象应拒绝发布，恢复后直接提交。[S3 请求观察](Fixtures/S3Requests.cs)核实尾部区间实际返回 206 和 3 字节，以及取消时存储端收到中止请求。

[存储管理](Storages/StorageManagementTests.cs) 覆盖登录准入、两种新上传的默认选择、旧会话和历史版本、排空、只读、紧急停用、容量、连接、删除及修改。用暂停的 HTTP 请求验证取消会话后仍在写入时不能转为只读。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~StorageManagementTests`。

[凭据测试](Storages/StorageCredentialsTests.cs) 使用临时保护密钥和失效凭据，检查数据库密文及 API 错误、列表、宿主日志。普通回归使用无法连接的回环地址。隔离 S3 脚本进一步验证真实拒绝、密钥轮换、连接探测、异步完成和下载。独立 Worker 的等待时间默认 60 秒，资源受限的测试机可通过 `NEXUS_FILE_TEST_WORKER_SECONDS` 调整至 60–900 秒，提前退出即失败。专项执行 `Fixtures/run-s3.sh 'FullyQualifiedName~StorageCredentialsTests'`。

[回收站和清理](Files/RecycleTests.cs) 通过 HTTP 与真实 Worker 验证共享引用、回收站、批量恢复、操作历史和三种保留期。操作日志覆盖未登录拒绝、跨文件分页和按文件及操作筛选。对隔离库调整时间并移除候选分片登记，测试未登记对象的清理。磁盘通过同名目录模拟删除失败。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~RecycleTests`。S3 默认脚本包含该组，专项可传 `'FullyQualifiedName~RecycleTests'`。

[清理分页回归](Storages/S3PaginationTests.cs)使用本机回环 HTTP 服务，验证同键多次上传跨页中止、截断页缺少上传标识和两类循环游标。运行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~S3PaginationTests`。

[独占桶验证](../../../../../docs/platform/cicd/changes/0044-ci-s3-fixtures.md)在本目录使用 `Fixtures/run-s3.sh 'FullyQualifiedName~S3RecoveryTests&NexusSuite=IsolatedS3'` 检查普通 PUT 与分片完成冲突。使用 `Fixtures/run-s3.sh virtual 'FullyQualifiedName~StorageRollbackTests'` 检查虚拟主机切换回退。CI 为每轮独立设置 `NEXUS_S3_RESULTS`，直接执行脚本时默认写入 `obj/s3-results`。

T06 清理专项须另用独占回环桶。在本目录执行 `Fixtures/run-s3.sh cleanup` 和 `Fixtures/run-s3.sh virtual cleanup`。专项通过 File HTTP 取消上传，在隔离库调整到期时间。独立 Cleanup Worker 清理会话分片和未登记的上传句柄，保留使用中的内容，完整对象清单跨页后报告孤立对象。仅在独占环境临时更换测试凭据来模拟删除失败，核对另一个磁盘实例的回收结果、任务重试和脱敏。实际上海验证仍受[实测前提](../../../../../docs/file/upload/cos-acceptance.md)限制。

[检索](Files/SearchTests.cs)在隔离 PostgreSQL 验证扫码排序、组合筛选、子树去重和分页。[批量任务](Tasks/MergeBatchTests.cs)验证列表与 Worker 使用相同条件，并保护回收站全选。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter 'FullyQualifiedName~SearchTests|FullyQualifiedName~MergeBatchTests'`。

## 版本预览与图片缩略图

[PreviewTests](Files/PreviewTests.cs) 默认验证禁用、超时撤票、格式错误、准入和真实 Worker 生成、失败重试及共享。隔离部署另测 kkFileView 5.0.3 和 LibreOffice，依据[部署说明](../../../../services/src/Nexus.File.HttpApi.Host/README.md#可选的-kkfileview-预览)限制可信来源与网络。测试 API 监听回环地址，端口必须空闲且与 kkFileView 出站限制一致。样本目录准备 sample、revised 两组同名不同内容的 PNG、PDF 和 DOCX（例如用两份文字不同的 RTF 分别通过 LibreOffice 导出）。文件名使用小写扩展名。请使用独立测试服务和无敏感信息的样本。

在 aspnet-core 目录执行，先在 File Admin 安装前端依赖，使用 Node 24 和本机 Chrome。未配置 NEXUS_FILE_KK 时隔离服务测试报告跳过。配置 NEXUS_FILE_BROWSER 后，测试在 API 运行期间从指定前端目录启动浏览器用例，通过回环 API 验证真实预览。身份采用测试会话，浏览器拦截 BFF 请求，不需要外部登录。

```sh
NEXUS_FILE_KK=http://127.0.0.1:8012 NEXUS_FILE_PORT=51717 \
NEXUS_FILE_SAMPLES=/path/to/fixtures NEXUS_FILE_BROWSER="$PWD/../apps/file-admin" \
dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~PreviewTests
```

## 传输、进程中断与真实站点

[24 个场景](../../../../../docs/file/upload/changes/0017-resilience.md)复用上面的用例。默认 S3 筛选还包括指定目录修正、一级标签校验、历史归档与上传交错、排空和默认切换、[进程中断](Tasks/RecoveryTests.cs)。该用例在独立子进程运行 Worker，在写入版本时用隔离数据库触发器等待咨询锁，终止子进程，等租约被接管后从两个 API 重试。只操作该测试环境创建的主机、数据库与目录。

[文件夹恢复](../../../iam/test/Nexus.Iam.IntegrationTests/Gateway/FileTransferTests.cs)复用 IAM 的登录和 WebGateway 夹具。File API 在 HTTPS 回环地址上由系统分配端口，启动后才将实际地址交给网关。先按[前端说明](../../../../../apps/README.md)在三个应用各自的根目录安装并构建 dist。需要 Chrome、Docker、本地 HTTPS 开发证书及前述 SeaweedFS 依赖。以下在 aspnet-core 运行。资源有限时顺序执行。

```bash
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
file=modules/file/test/Nexus.File.IntegrationTests
iam=modules/iam/test/Nexus.Iam.IntegrationTests
dotnet build Nexus.slnx -m:1
dotnet test "$file" --no-build -m:1 --logger trx
"$file"/Fixtures/run-s3.sh
NEXUS_BROWSER=1 dotnet test "$iam" --no-build -m:1 --filter FullyQualifiedName~FileTransferTests --logger trx
"$file"/Fixtures/run-s3.sh browser
```

浏览器通过真实登录页进入 File Admin。API 测试中间件只在第一次收到第 2 片时断开连接，不伪造响应。页面刷新后重选原件，验证请求次数、文件版本、路径、标签和下载摘要。S3 站点通过存储管理接口创建实例并显式切换默认值。File 测试工程中的外部预览另需上述 kkFileView 配置。

## 隔离容量验证

[工单 20](../../../../../docs/file/organization/changes/0011-capacity.md) 的[用例](Capacity/CapacityTests.cs)默认跳过。每次通过[脚本](Capacity/run.py)启动临时的 PostgreSQL 16 集群、回环 Kestrel、独立 Worker 子进程和本机磁盘目录。按顺序完成历史与日增造数、实传、进程中断及重算接管。三项共享本次数据库和存储，均通过才算通过。脚本需要非 root 用户、Python 3.9+、.NET 10 及本机 PostgreSQL 16 的 initdb、pg_ctl 和 psql。先验证 PGBIN 指向同一套程序。不要向常规测试进程导出脚本内部的 NEXUS_FILE_CAPACITY、连接和目录参数。

从 aspnet-core 目录执行，PGBIN 使用本机安装目录。CI 模式要求临时目录启动前至少有 4 GiB 可用空间，运行中在测试存储卷剩余空间不超过 1 GiB 时停止。手动校准和全量模式运行中保留超过 10 GiB 余量，独占全量测试启动前至少留 40 GiB。先运行校准以检查环境和预估资源。

```sh
export DOTNET_PROCESSOR_COUNT=4
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
export PGBIN="$(pg_config --bindir)"
file=modules/file/test/Nexus.File.IntegrationTests
dotnet build "$file" -m:1
python3 "$file/Capacity/run.py" ci
python3 "$file/Capacity/run.py" pilot
python3 "$file/Capacity/run.py" full
```

脚本在测试工程的 obj/capacity-run-随机标识/ 保存 metrics.log 和 TRX。临时数据库使用 UTF8、C 排序和 SCRAM 随机凭据，保留同步提交和 fsync。临时数据随脚本退出删除。强制中断时，按启动输出的精确 data 路径用 pg_ctl status 检查，只停止本次实例再清理该次目录。

| 参数 | 历史文件 | 日增 | 手动目录 | 规则匹配 |
| --- | ---: | ---: | ---: | ---: |
| ci | 10,000 | 100 | 1,000 | 5,000 |
| pilot | 100,000 | 1,000 | 10,000 | 50,000 |
| full | 10,000,000 | 100,000 | 1,000,000 | 5,000,000 |

自动 CI 使用 `ci`，手动校准和全量验收分别使用 `pilot` 与 `full`。三组均实际发起 100 个并发客户端请求、128 片共 1 GiB 的上传和完整回读。每份历史文件有一个版本，使用相同的真实 Blob。第一份有 50 个普通标签，其他匹配文件各有一个，其余文件无标签。造数保留约束、索引及操作历史触发器。每日增量是同一批次新增的文件元数据及版本，传输速度单独测量。压测与受控故障使用测试身份。归档进度、启动和最终检查以 UTC 记录。内存为每 100 毫秒采样 RSS 的最大值，传输包括同进程 Kestrel 和测试客户端。事务时间为 PostgreSQL 事务开始至延迟触发器运行，以毫秒计，不含最终 WAL 刷盘。发布逐条计时，重算每 1,000 份取一份。

## 集成评审回归

[上传](Uploads/ResumableTests.cs)模拟在写入 Merging 后中断的旧实例，与数据库故障、取消和双副本恢复一同回归。[归档](Archives/ArchiveTests.cs)覆盖失效候选页和被暂停删除的子树。[回收和清理](Files/RecycleTests.cs)检查跨实例限额、无登记对象报告、人工目录保护、恢复查询次数及进程内准入。无登记对象测试会主动移除本次测试库的登记行，只使用夹具分配的隔离数据库、测试目录或私有桶。

常规测试按上文运行。默认 S3 脚本已包含上传与回收测试。单独复验归档和清理可在 aspnet-core 下执行以下命令。

```sh
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~Direct_access|FullyQualifiedName~Cleanup_prunes|FullyQualifiedName~Inventory_reports|FullyQualifiedName~Blocked_recalculation|FullyQualifiedName~Empty_candidate_page'
```

## 本人附件与受控统计

在 aspnet-core 执行 `DOTNET_PROCESSOR_COUNT=2 dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~AssistantFileTests`。[AssistantFileTests](Assistant/AssistantFileTests.cs) 在真实宿主与隔离 PostgreSQL 迁移后，验证直调拒绝、本人防重、用途撤回、到期、清理与清单冻结。Issuer 和 IAM 使用[公开契约](../../../../../docs/iam/authorization/assistant-scopes.yaml)的 HTTP 测试响应，跨服务验收另计。

## 一级标签识别定义

[存量升级](Recognition/TagProfileMigrationTests.cs)在 PostgreSQL 16 中迁移到 AssistantFiles，写入既有分类，再迁移到 ScopedTagValues 并增加范围值。升级后检查范围值未变且无识别定义。[定义维护](Recognition/TagProfileTests.cs)使用 File 宿主和隔离许可，覆盖改名重开、非法保存输入不改变修订、停用、受限字段、撤权、超时、日志和首次保存及更新的并发冲突。[默认关闭](Recognition/ClosedTagProfileTests.cs)不替换许可提供者，检查仅有 File 会话不能读写且 MVC 未发布管理服务。没有新增 HTTP 路由或真实授权。

在 aspnet-core 执行 `DOTNET_PROCESSOR_COUNT=2 dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter 'FullyQualifiedName~Recognition.'`。

[只读归档预演](Archives/ArchiveSimulationTests.cs)在隔离 PostgreSQL 16 验证同码分层、缺值、多分类多值、来源差异、撤权和修订变化。对比数据库内容，检查任务和事件。测试读取器仅获准访问本用例的合成样本。执行 `DOTNET_PROCESSOR_COUNT=1 dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~ArchiveSimulationTests`。

## 存量标签的历史来源

[历史标签来源](Recognition/LegacyTagSourceTests.cs) 使用隔离 PostgreSQL 和 File 宿主，先迁移至 LegacyTagSources 的前一项，准备旧数据后再运行正常 File 迁移。覆盖检索、归档、修订、全量编辑、批量移除、普通标签合并、任务越界保护与本地来源权限。核对宿主未发布远程入口、缺许可时不能撤回、失败后重试仍复核及撤回记录与操作日志一致。专用许可与批量决策仅在测试宿主模拟。执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~LegacyTagSourceTests`。

[文件名方案草稿](Recognition/SchemeDraftTests.cs)在隔离 PostgreSQL 16 和 File 本地服务中验证草稿编辑与合成样本预览。运行 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~SchemeDraft`。

[识别方案版本](Recognition/SchemeVersionTests.cs)在隔离 File PostgreSQL 和测试宿主核对试运行、版本切换、权限和拒绝，使用 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~SchemeVersion`。全部材料为合成文件名，未开放真实管理员操作。
