Status: ready-for-agent
Blocked by: 18

# 19 双存储、多实例与故障恢复回归

## 交付内容

在隔离环境按场景编号记录输入、故障注入、预期和实际结果，串联 API、Worker、数据库及管理端。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 5 · F01 F02 F03 F04 F05 F06 F07 F08 · [联调场景](../../../docs/file/upload/design.md) 1～24

## 验收条件

- [x] Integration Test　逐项执行传输设计的全部 24 个场景，分别标注磁盘、S3 及涉及的客户端。场景 21 实传 1 GiB（默认 128 片），另重跑[工单 03](03-resumable.md) 的 10 GiB 无大载荷 Unit Test。不得以文档校验替代运行结果。
- [x] Integration Test　多实例下交错执行规则修订、Worker 宕机、客户端重试、任务取消和清理，核查无重复版本、丢失来源或失效引用。
- [x] Build Verification　验证 .NET 解决方案及受影响前端构建，记录宿主启动与迁移回归。
- [x] Static Analysis　重跑项目依赖、控制器与 OpenAPI 一致性检查。

## Comments

### 基线与验证入口

`file-management-19` 取自集成分支 `e844030f671d845bc7c996b807400d20090434fd`，已含 18。先登记[实施记录与 24 项明细](../../../docs/file/upload/changes/0017-resilience.md)。

在 `apps/sso`、`apps/file-admin`、`apps/iam-admin` 各自根目录执行 `corepack pnpm install --frozen-lockfile` 与 `corepack pnpm build`。两个管理端验证 `test -f vendor/vben/internal/vite-config/dist/index.mjs`。在 File Admin 另执行 `corepack pnpm typecheck`、`corepack pnpm test`。三站点构建和 File 类型检查通过，浏览器页面测试 42/42。该组页面测试含拦截响应，真实网关恢复另由下方 FileTransferTests 验证。

以下命令在 `aspnet-core/` 执行。先用 `dotnet build Nexus.slnx -m:1` 构建基线，新增测试宿主引用后通过带还原的 IAM 专项测试更新项目依赖。

```sh
export DOTNET_PROCESSOR_COUNT=2 WEED_BIN=/private/tmp/nexus-file-deps/weed
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
file=modules/file/test/Nexus.File.IntegrationTests
iam=modules/iam/test/Nexus.Iam.IntegrationTests
dotnet dev-certs https --check
NEXUS_BROWSER=1 dotnet test "$iam" -m:1 -p:NuGetAudit=false --filter FullyQualifiedName~FileTransferTests
dotnet build Nexus.slnx --no-restore -m:1
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
for i in modules/file/test/*.Tests; do dotnet test "$i" --no-build -m:1; done
dotnet test modules/file/test/Nexus.File.Domain.Tests --no-build -m:1 --filter FullyQualifiedName~UploadSessionTests
bash -n "$file/Fixtures/run-s3.sh"
```

解决方案构建 0 警告、0 错误，架构检查 158/158，File 应用、领域、EF 测试分别通过 1、14、1 项，工单 03 复跑 5/5。10 GiB 以长度和序号验证，未分配该大小的载荷。

静态检查在工单树内使用一次性 Ruby 脚本 `ruby "$file/obj/contract19.rb"`，解析 `docs/file/*/openapi.yaml` 的路径、方法、operationId 和本地引用。与 File HttpApi 控制器的 Route 及 HttpGet、HttpPost、HttpPut、HttpPatch、HttpDelete 声明双向比较，合并相对路径、保留绝对路径并去掉 guid、int 参数约束。排除 kkFileView 内部回源。60 个公开操作一一对应，operationId 无重复，297 处本地引用全部可解析。未修改公开契约。

### 双存储与故障恢复

在同一环境执行。各用例只连接当次创建的测试容器、临时存储和本机站点。

```sh
dotnet test "$file" --no-build -m:1 --logger trx --logger 'console;verbosity=normal'
"$file"/Fixtures/run-s3.sh
"$file"/Fixtures/run-s3.sh browser
DOTNET_PROCESSOR_COUNT=1 dotnet test "$file" --no-build -m:1 --filter FullyQualifiedName~ExplorerTests --results-directory "$file/obj/explorer-results" --logger trx
DOTNET_PROCESSOR_COUNT=1 dotnet test "$file" --no-build -m:1 --filter FullyQualifiedName~Completion_retry --results-directory "$file/obj/retry-results" --logger trx
```

初次单独运行 `FileTransferTests` 时登录后写标签返回 404。接上 File API、Worker 与单独的 File 库后重跑。真实 S3 排空测试先发现夹具仍使用磁盘，改用传输测试的存储配置并核对提供程序。多实例测试最初误以为接管已合并会话后应自动发布。撤回试验性改动，按设计要求客户端重新请求完成。主动终止使用旧构建的中间 S3 测试运行，未将其计入最终结果。最终隔离 S3 后端通过 43/43，真实登录与文件夹恢复 1/1。1 GiB 实传用例在 S3 用时 64.96 秒，含临时环境和校验，不据此推算吞吐。

File 常规回归未配置 kkFileView，单独启动隔离的 5.0.3 实例和 LibreOffice，采用工单 17 的测试配置与 PDF、PNG、DOCX 样本。配置本次 `NEXUS_FILE_PORT`、`NEXUS_FILE_KK` 和 `NEXUS_FILE_SAMPLES` 后执行 `dotnet test "$file" --no-build -m:1 --filter FullyQualifiedName~Isolated_renderer --results-directory "$file/obj/preview-results" --logger trx`，1/1 通过。此项验证渲染服务，未重跑工单 17 的预览页面联动。

磁盘常规集成测试首轮 93 项，90 通过、2 失败、1 跳过。ExplorerTests 的精确路径匹配与 Completion_retry 的普通上传业务提交故障两项均在测试库迁移建连时收到 `Received unknown response H for SSLRequest`，未执行到场景断言。使用新建的隔离容器分别复跑两组，3/3 和 4/4 通过。加上隔离预览补跑，按完整用例名核对 TRX，93 项均有通过记录。未更改共享框架或数据库连接策略。该环境建连问题可能复现。

File 空库执行两次迁移后历史一致，API 和 Worker 可独立启动且没有自行执行迁移。磁盘 1 GiB 用例耗时 44.97 秒。并发归档磁盘 13.01 秒、S3 27.31 秒，均通过。子进程在合并完成后、插入版本时退出，接管后由双 API 重试的用例磁盘 14.23 秒、S3 16.62 秒，均通过。

最终在 `aspnet-core/` 执行下列组合回归，8/8 通过，涵盖磁盘文件夹恢复、跨站登录、IAM 初始化及架构。仅运行受影响的 IAM 组。

```sh
NEXUS_BROWSER=1 dotnet test "$iam" --no-build -m:1 --logger trx --filter 'FullyQualifiedName~FileTransferTests|FullyQualifiedName~FileSsoTests|FullyQualifiedName~BootstrapTests|FullyQualifiedName~ArchitectureTests'
```

按实施记录中的方法前缀分别对照磁盘与 S3 的 TRX，24 项均有实际通过结果。以 Python 检查变更文档及工单的本地链接、锚点和所在目录。执行 `git diff --check`、`git diff --cached --check`、`git merge-base --is-ancestor file-management-integration HEAD`。无本单遗留阻塞。
