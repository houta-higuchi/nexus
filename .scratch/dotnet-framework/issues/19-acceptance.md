Status: ready-for-agent
Blocked by: 17, 18

# 19 首期全量回归与文档收口

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q73、78–81 · [前置 17](17-iam-integration.md) · [前置 18](18-sample.md)

## P0 验收记录和长期使用文档

**现有入口**　Nexus.slnx、docs/testing.md、IAM 集成测试 README、长期文档及本期变更记录。

锁定最终 SHA。执行规格中的全部验收命令，逐项对照 01 和 18 的证据，更新长期文档和依赖图，记录回退点、剩余 P1/P2 与实际差异。

**验收示例**　从干净检出按快速入门重现示例。

## 技术约束与不涉及范围

以同一个集成提交的测试和发布产物验收。

**不涉及范围**　发布包、上线服务、扩展 P1 或 P2。

## 验收条件

- [x] Build Verification 恢复、构建、宿主发布和文档链接检查通过，Static Analysis 架构规则无新增偏差。
- [x] Unit Test 和 Integration Test 全量通过，单独启用浏览器回归，迁移、双站点及示例有结果，必验项跳过时不得关闭。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0020](../../../docs/dotnet/framework/changes/0020-acceptance.md) 列出各单实现、集成和回退点。用 `git merge-base --is-ancestor` 确认结构 `b067117`、main `ac45f34`、01–18 均为集成祖先。由 18 `59ad7bf` 和 17 `f7db432` 共同组成的集成版本建立独立工作树。本单验收提交 `628b1c1`，其后仅补验收记录。
- 在 aspnet-core 执行，`DOTNET_PROCESSOR_COUNT=2`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-19.XXXXXXXX)`，括号内为目录后缀。测试统一追加 `-m:1 --logger trx --results-directory "$out"`，数字依次为通过、失败、跳过。快速入门从全新工作树执行 `dotnet test framework/test/Nexus.Sample.IntegrationTests`（2uGPY8kP），13/0/0。此时仅新建变更记录和准备忽略的 dist，源码与验收版本一致。
- 后续 .NET 测试设置 `Logging__LogLevel__Default=Warning`。验收版本执行 `git rev-parse HEAD`、`dotnet --version`、`dotnet dev-certs https --check`、`docker info`、`dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`（ndspGwGA）。SDK 10.0.107，Docker 20.10.14，44 项目，零警告、零错误。已确认开发证书和 Google Chrome，main 与本树的 apps 目录干净且 Git 树同为 `26d589d982f5bafbfd8a8e4768643014b10a0859`，只读复制 sso、iam-admin、file-admin 的 dist，并用 `diff -qr` 逐份确认一致。
- `dotnet test test/Nexus.Architecture.Tests --no-build` 127/0/0（0z0lOI2g），`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~Architecture` 5/0/0（pdmgnuDa），`dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~ArchitectureTests` 17/0/0（3bVcUpc0）。专项与全量有重叠，分别计数。用 `git diff --exit-code ac45f34 -- modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/` 确认迁移与快照无差异。
- 对 `services/src/*/*.csproj` 与 `gateways/src/*/*.csproj` 逐一执行 `name=$(basename "$csproj" .csproj)`、`dotnet publish "$csproj" -m:1 --no-restore -c Release -o "$out/$name"`（NNjBgV1d），四组同名 DLL、deps.json、runtimeconfig.json 均存在且非空。
- 临时探针（1Wmnc2v4）引用本树 Nexus.Integration.TestBase，运行 `dotnet build "$out/Verify.csproj" -m:1 -p:BuildProjectReferences=false`，设置 `APPS` 为本树 apps 绝对路径、`PUBLISH` 为上述发布根目录，在探针目录执行 `dotnet bin/Debug/net10.0/Verify.dll`。探针在各自发布目录按[部署顺序](../../../docs/iam/login/deployment.md)执行 `dotnet Nexus.DbMigrator.dll` 两次、`dotnet Nexus.AuthServer.dll --webroot=<sso/dist>`、`dotnet Nexus.Iam.HttpApi.Host.dll`、`dotnet Nexus.WebGateway.dll --webroot=<站点 dist>` 两实例。Production 环境仅监听回环随机端口，使用临时证书、密钥目录和隔离 PostgreSQL、Redis。两次迁移退出码均为 0。HTTPS 检查 9/0/0，见 smoke.log。认证发现及登录页 200，IAM 用户接口匿名 401，两个网关首页均 200，匿名用户接口均 401，交叉 Host 均 400。核对颁发者、三个首页文件内容和响应关联头，进程及临时资源已释放。
- `dotnet test Nexus.slnx --no-build`（x7j8pw6r）341/0/15，跳过项均为 BrowserFact。单独执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build -m:1 --logger trx --results-directory "$out" -- xunit.parallelizeTestCollections=false`（rcN0jCiP）356/0/0。两轮分别读取 19 份 TRX，356 个测试名称与出现次数一致，IAM 执行时间无重叠，默认跳过的 15 项全部通过，包括双网关、跨站免登、深链、门户、管理员开通撤权、恢复和第三站点。
- 两轮均使用仓库默认 Testcontainers、PostgreSQL 16 Alpine 与 Redis 7 Alpine。前期容器受阻的 [06](06-contracts.md) API 描述和管理列表响应各 1 项、[08](08-ef-persistence.md) 通用 EF 10 项和 IAM Bootstrap 目录 7 项（含 409/412、软删除及租户恢复）、[09](09-application.md) 通用应用 5 项、映射 3 项、过期更新和注册编辑各 1 项、[12](12-web-pipeline.md) 管道 6 项、关联 2 项及 GatewayTests 4 项均通过。无需本机替代运行器。示例每轮通过 13 项，含 5 项真实库及 8 项静态检查和反例。
- 浏览器全量中的 RegistrationBrowserTests 在 Chrome 退出后 Playwright 驱动滞留约三分钟。核对父进程、工作树路径、无 Chrome 子进程和停滞状态后，仅对该测试驱动发送 TERM，保留本轮测试进程和结果（rcN0jCiP/driver-stop.log）。该用例在原 TRX 中通过。以同一构建另跑 `NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~RegistrationBrowserTests -m:1 --logger trx --results-directory "$out" -- xunit.parallelizeTestCollections=false`（XVzgnpeT），独立复测 1/0/0，驱动自行退出，不并入全量计数。未修改测试、超时或断言。
- 用 `python3 check.py` 核对 aspnet-core、.scratch/dotnet-framework 和 docs/dotnet/framework 下 96 份 Markdown 的 942 处相对链接（含 38 个锚点）、依赖图与 5 段快速入门代码。用 `python3 analyze.py x7j8pw6r rcN0jCiP` 比对 TRX。脚本与输出位于 loEbnSj5。`git diff --check` 和 `git diff --cached --check` 均通过。
- 本单以 `37bf452` 快进合入 `nexus-framework-integration`，与验收提交 `628b1c1` 的差异仅为本工单和变更记录 0020 的验收结果。

### 审查修复后的复验

- [变更记录 0021](../../../docs/dotnet/framework/changes/0021-review.md#集成后全量验收) 对应集成提交 `0e9b69b`。独立工作树干净后执行 `git merge --ff-only nexus-framework-integration`。重新核对主工作树与本树的 apps，Git 树仍同为 `26d589d982f5bafbfd8a8e4768643014b10a0859`，均无受版本控制的改动，三份 dist 用 `diff -qr` 核对一致。`dotnet dev-certs https --check` 通过。沿用前述 `/private/tmp/nexus-fw-19.<后缀>` 目录约定和环境变量，使用标准 PostgreSQL、Redis 容器。
- 在 aspnet-core 执行 `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`（e9JpLf3T）。44 项目，零警告、零错误。按上轮命令逐一 `dotnet publish`（mNpig1VZ），四组 DLL、deps.json、runtimeconfig.json 均存在且非空。复制上轮探针源码到新目录（EvMrouNV）重新构建，指定新的发布根目录后执行 `dotnet bin/Debug/net10.0/Verify.dll`。两次迁移均成功，四个宿主入口及两个站点 9 项 HTTPS 检查全部通过，见 smoke.log。`git diff --exit-code ac45f34 -- modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/` 通过。
- 本轮测试执行 `dotnet test <项目> --no-build -m:1 --logger trx --logger 'console;verbosity=normal' --results-directory "$out"`，按需追加筛选。独立架构、IAM 架构和解决方案架构的项目与筛选沿用上轮，分别为 129/0/0（VeoDJuUJ）、5/0/0（2VraJIPa）、17/0/0（ezuOTrFU）。`framework/test/Nexus.Sample.IntegrationTests` 单独运行 13/0/0（VVy4PlBH）。
- 不加筛选运行 `Nexus.slnx`，358/0/15（sJPrU1V1）。同一构建再设置 `NEXUS_BROWSER=1` 并追加 `-- xunit.parallelizeTestCollections=false`，373/0/0（gx4MfPhH）。IAM 的 76 项全部通过，包含默认跳过的全部 15 项浏览器场景。上轮曾滞留驱动的 RegistrationBrowserTests 本轮正常通过，全程未干预测试进程。
- 在仓库根目录执行 `python3 /private/tmp/nexus-fw-19.loEbnSj5/analyze.py sJPrU1V1 gx4MfPhH` 对照两轮各 19 份 TRX，按完整测试名称（含新增的 Async 后缀）及出现次数核对。执行 `python3 /private/tmp/nexus-fw-19.loEbnSj5/check.py` 检查 97 份文档、956 处相对链接（含 40 个锚点）、5 段快速入门代码及依赖图。`git diff --check` 与 `git diff --cached --check` 均通过。
