# 企业 AI 助手隔离部署与恢复

本版用于单租户合成样本。两套 AI 前端、Node.js 与 Python 只登记为开发或验证入口，没有绑定常驻部署服务。[部署计划](../../../deploy/README.md)不会为它们发布制品或启动进程。涉及 IAM、File 和 WebGateway 的改动随原宿主构建。不要向共享环境发布测试宿主、凭据、清单或样本。

## 选择入口

| 用途 | 运行方式 | 可验证范围 |
| --- | --- | --- |
| 回环探针 | 在 nodejs 运行 `pnpm start` | 仅合成设备查询 |
| 个人会话或管理演示 | 在 nodejs 分别运行 `node services/ai-api/test/demo.mjs` 或 `node services/ai-api/test/admin-demo.mjs`，另在对应前端根目录执行 `pnpm dev` | [助手](../../../apps/ai-assistant/README.md)和[管理站](../../../apps/ai-admin/README.md)的演示 BFF 默认监听回环 3001、3002。重启清空，管理站可用 AI_TOOL_DEMO_DB 指向专用 SQLite 文件 |
| 真实登录与文件联调 | 按下文运行 IAM 集成测试，由夹具启动、装配并释放独立服务 | 真实 SSO、网关、IAM、File 和浏览器，模型与重排为受控接收端。只开放所测用途 |

## PC 与 H5 共用的助手站点

[H5 变更](changes/0117-h5-merge.md)只更新 `apps/ai-assistant/dist/`。普通助手按浏览器可用宽度切换，760 CSS 像素及以下使用移动布局。桌面和手机使用同一根地址、同一 IAM 应用和同一版本的静态资源。主题和按用户区分的助手标识保存在浏览器，授权仍取自服务端。没有新增前端环境变量、密钥、独立端口、数据库迁移、初始化任务或清单发布。

- 首次搭建隔离环境时先按下方步骤准备依赖、服务与授权。需要登录验证时由 WebGateway 托管完整的助手 `dist/`。站点使用浏览器信任的 HTTPS 证书，按[同源登录说明](sso.md)配置回调和服务器端凭据，禁止将机密写入前端。保留查询参数，静态资源回退不得覆盖 `/bff/` 与 `/api/`。检查 SSE 响应能逐段到达浏览器。
- 从相同主线服务版本升级前，记录当前制品版本并备份整个静态目录。在 `apps/ai-assistant/` 执行下列命令。将构建产物放入独立版本目录，核对入口引用的资源都存在，再整体切换站点静态根目录。保留旧版资源供未刷新的会话加载。仅此增量无需重启 Worker 或迁移数据。
- 本地演示使用 `pnpm dev`，只监听 `127.0.0.1:5669`，同源 API 和 BFF 代理到回环 3001。端口占用会启动失败。真实移动宿主不能用手机的回环地址访问电脑。使用可达且获准的隔离 HTTPS 站点，禁止对外暴露演示进程。

```bash
set -eu
corepack pnpm install --frozen-lockfile
corepack pnpm typecheck
corepack pnpm build
test -s dist/index.html
test -d dist/assets
```

按[助手运行说明](../../../apps/ai-assistant/README.md)准备同版本 API、Chrome、专用可丢弃的 PostgreSQL 测试库和页区解析器。设置 `ASSISTANT_TEST_DB`、`NEXUS_PAGE_READER`、`TESSDATA_PREFIX` 后在助手应用根目录执行 `node --test --test-concurrency=1 test/*.test.mjs`。预期桌面和手机视口均可提问，重连不重复提交，文件问答按当前许可读取同版引用。普通 H5 对话只接收文本，独立附件站点保留原有 TXT 专项权限。模拟数据、隔离授权与四类真实移动宿主的结果[分别记录](tasks.md#h5-验收环境)。

若登录循环，核对站点根地址、回调、Cookie 与证书信任。若只在结束时收到整段回答，检查事件流代理缓冲与超时。刷新后资源缺失时核对入口缓存和制品版本。仅前端升级异常时切回已备份的完整静态目录，刷新入口后复验登录、原会话与订阅。服务已接收的问题和任务不会随页面回退而撤销，先按会话核对执行结果。无需恢复数据库。涉及服务与数据的回退见文末。

## 制品与运行条件

从仓库根目录执行。按 [IAM 制品步骤](../../iam/authorization/deployment.md#同版本制品)构建 SSO、IAM Admin、File Admin 和同版本 .NET 10 的 DbMigrator、AuthServer、IAM API、File API、File Worker 与 WebGateway，保留上版制品和配置。Node.js 24.19.0、pnpm 10.33.4 分别安装各工作区，保留 Node 包的 dist、清单和锁定依赖，两个 AI 站点各自使用自己的 dist。页区解析使用 Python 3.13、uv、Tesseract 的 eng 与 chi_sim 语言包。

```bash
set -eu
(cd nodejs && pnpm install --frozen-lockfile && pnpm build && pnpm typecheck && pnpm check:deps)
for app in ai-assistant ai-admin; do
  (cd "apps/$app" && pnpm install --frozen-lockfile && pnpm typecheck && pnpm build && test -s dist/index.html)
done
(cd fast-api/page-reader && uv sync --frozen && uv run --frozen python -m unittest -v)
export NEXUS_PAGE_READER="$PWD/fast-api/page-reader"
```

按[页区进程说明](../../../fast-api/page-reader/README.md)设置 TESSDATA_PREFIX。准备 Docker、Chrome、受信开发 HTTPS 证书、PostgreSQL 16、Redis 7。来源事件验证还需要 RabbitMQ。按[测试环境](tasks.md#环境与数据)准备 pgvector 及隔离 Runner 镜像 ANALYSIS_TEST_IMAGE。专用测试库由受保护的进程环境传入，使用 ASSISTANT_TEST_DB、FILE_JOBS_TEST_URL、FILE_WAIT_VECTOR_TEST_URL、NEXUS_R2_TEST_URL，后两库启用 vector。PRIVATE_ATTACHMENT_DB 与 FILE_JOBS_TEST_URL 指向同一临时库。不得连接已有业务库。

## 初始化和升级

自动化夹具创建自己的测试环境。以下顺序供维护独立的隔离副本时使用，不要把手工迁移命令指向夹具或共享实例。

1. 首次安装按[统一登录](../../iam/login/deployment.md)与[File 存储](../../file/upload/deployment.md)准备分离的 IAM、File、Assistant 数据库、存储根和密钥环。已有环境先关闭入口，暂停投递，排空写入并停止旧 Worker 及 API。记录未完成任务、清单修订、授权和撤权状态。按 [IAM 停写备份](../../iam/authorization/deployment.md)逐库执行 pg_dump 并核对备份，保存同一时点的 File 存储、切换标志、证书和配置版本，在独立目标演练恢复。
2. 从 .NET 制品根目录以单执行者依次运行以下命令。分别向进程注入 ConnectionStrings__Default 及 IAM 初始化参数、ConnectionStrings__File。每步检查退出码与目标库的 EF 迁移历史，失败即停。密钥通过受限配置或密钥挂载提供，禁止写入前端包、命令行和日志。

   ```sh
   set -e
   dotnet Nexus.DbMigrator/Nexus.DbMigrator.dll
   dotnet Nexus.DbMigrator/Nexus.DbMigrator.dll file
   ```

   相对主线 614142da，[IAM](../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/) 新增 20261226143637_FileQaCalls。[File](../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations/) 依次新增 VersionGrants、WholeFileGrants、SourceNotifications、RetiredVersions 和 20261227060000_AssistantFiles。已迁至上述版本的库无需重建。两套 Vue 站点和页区解析进程无需独立数据库迁移。
3. 按[指定版本任务](file-jobs.md)和[附件存储](private-attachments.md)使用受限迁移身份分别调用所需 store 的 migrate，运行身份只授予相应列权限。不要导入无法核验发起关系的旧任务。部署后撤下迁移凭据。
4. 先启动认证中心、IAM 和 File 所需服务，核对 HTTPS Issuer、受众和证书信任链。按[应用接入](sso.md)准备独立站点和同源 BFF。仅网关承接浏览器请求，机器委派、任务回查、数据库和消息队列仅在受信内网可达。按[版本许可](../../file/authorization/version-grants.md)完成 FileCutover 2.0.0，按[在线问答](../../file/authorization/file-qa-online.md)核对用户及服务的同版许可。
5. 独立发布所需模块，按最终应用修订同步站点、网关和服务。操作模板默认关闭，发布不授予权限。按 [IAM 逐跳授权](../../iam/authorization/assistant-scopes.md) 和 [File 受信配置](../../file/authorization/assistant-scopes.md) 分组注入 File:Authorization:Authority 以及 Attachment 或 Statistics 下的 TenantId、Revision、Grants、执行器和独立客户端凭据。清理任务须单独配置 ExpireEnabled 和专用凭据。核对授权后启用回查、Worker 和站点，最后验证网关。未装配的用途保持关闭。

[本人附件](private-attachments.md)只接收本人一份不超过 1 MiB 的 UTF-8 TXT，提交后 24 小时失效。[统计](statistics.md)只处理两个受控目录的合成 CSV，版本清单有效 15 分钟。两站点必须显式注入独立的 audit 接收端。不得把普通日志当作审计持久化。上述期限只适用于获批的隔离样本。

## 复验与排障

按[分组复验](changes/0114-integration.md#复验入口)准备依赖。先从仓库根目录执行计划检查，再逐组执行 [IAM 浏览器联调](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。以下两组分别核对到期与跨页换版。

```bash
set -eu
./deploy/nexus plan
python3 -m unittest discover -s deploy/tests
cd aspnet-core
export DOTNET_PROCESSOR_COUNT=2 NEXUS_NODE_FILE_ACCESS=1 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1
project=modules/iam/test/Nexus.Iam.IntegrationTests
dotnet build "$project" -m:1
for group in AttachmentBrowserTests StatisticsBrowserTests; do
  dotnet test "$project" -m:1 --no-build --filter "FullyQualifiedName~Gateway.$group."
done
```

每组应实际执行并通过一项，跳过不能计入。检查计划中 AI 独立工程的 services 为空。[本版记录](changes/0114-integration.md)分组回归 629 项，另有部署测试 62 项。附件首次未完成唤醒，同一构建复跑通过，原因未确认。批处理末尾异常后按各组日志与构建指纹复核。未实测生产发布或灾备恢复。

- 遇到拒绝先核对当前主体、目录修订、逐跳许可、版本和期限。无法确认授权时停止读取及交付。Worker 未完成时按任务号核对租约、回查、模型调用次数和终态，先补查，避免重复提交。
- 审计写入失败后站点后续请求返回 503。修复接收端，按 IAM 和 File 的决策与调用号核对缺口再重启。已交付响应无法撤回，写入失败不能计作已留证。

## 回退

先关闭入口及操作，暂停新任务，排空在途调用，停站点、Worker 和相关服务。保留审计及到期清理责任。配置或静态资源错误且兼容当前数据时恢复配套制品与配置，重新核对修订和撤权。库结构不兼容时按[文件恢复步骤](../../file/upload/deployment.md)在新目标恢复同一停写点的各库和存储，核对切换标志、补录后续撤权、清理已过期附件并使旧清单失效，再按启动顺序复验。禁止直接降库、重放结果未知的模型请求或恢复已撤权访问。备份之后的写入需独立对账，已清理且没有合法备份的附件无法恢复。
