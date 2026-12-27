# 0037 正式域名隔离文件传输

## 变更背景

[域名切换规格](../domain-spec.md)用户故事 15 至 18 和 [#304](https://github.com/houta-higuchi/nexus/issues/304) 要求切换前后保留文件版本，并核对正式入口上的上传、续传和下载。[三站隔离登录](0036-domain-sso.md)已验证 File 准入。

## 变更内容

复用一次性三站夹具，在切换前上传两个版本并记录摘要。切换后从受信 Firefox 和 HTTPS 验证下载、Range 与 If-Range、普通上传、分片中断及恢复、重复完成、Worker 缩略图、请求体限制和拒绝写入。

## 变更范围

按[确认规格](0030-domain-spec.md)和[隔离范围](0033-domain-integration.md)执行。仅涉及正式入口的上传例外、部署专项、工程登记和当前文档。Integration Test 观察浏览器、响应、摘要、文件与版本列表，Static Analysis 核对实际路由和授权，Build Verification 核对制品与脚本。

## 不涉及范围

不访问云端、真实凭据或既有业务数据。不更改线上 DNS、证书、服务器、部署、身份、存储、授权清单或应用代码。不执行公网验收。只回收本次隔离资源。

## 影响分析

沿用三站已有登记、同源防伪、网关及 File 服务会话复核，保持匿名上传关闭。仅为独立合成用户预置准入，验证撤权后的拒绝。使用已有磁盘存储与 Worker，无新增业务操作、角色扩权或服务依赖。

## 最终实施结果

2026-12-27（上海时间）在集成基线 `819939f1` 加本次改动上通过隔离文件验收。未执行公网切换或外网业务验收。

### 范围细化

对照[上传契约](../../../file/upload/openapi.yaml)和 #304「仅用于普通上传和分片写入」要求，补测分片路径的错误上传 ID、零分片号。原 #302 入口对错误 ID 的 1,050,000 字节请求返回 200。调整后标准 UUID 和正分片号可用，错误 ID、零分片号与错误方法均收到 413。保留 File 服务的会话、所有者与实际分片范围检查，不改私有配置。

### Static Analysis

核对[统一授权接入指南](../../../iam/authorization/integration.md#新增或修改功能的接入示例)。本次只变更正式域名入口的请求体例外和隔离验证。没有新增清单、服务发布、角色或数据授权。沿用[三站登记与登录](0036-domain-sso.md)的信任链。首次建立隔离基线时通过 IAM.User.Create、IAM.Role.Create 和 IAM.User.AssignRoles 预置专用合成用户，授予 IAM.Access、File.Access 和 File.Workbench 以便通过实际页面进入文件站点。正式域名阶段由原管理员撤销该用户的角色。

| 实际方法与入口 | 用途和校验 |
| --- | --- |
| GET /api/file/files、GET /api/file/files/{fileId}/versions | [文件列表和版本列表](../../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Controllers/Files/FileController.cs)核对实际文件、版本 ID 与总数 |
| POST /api/file/files、POST /api/file/uploads、PUT /api/file/uploads/{uploadId}/parts/{partNumber}、GET /api/file/uploads/{uploadId}、POST /api/file/uploads/{uploadId}/complete | [上传与分片](../../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Controllers/Uploads/UploadController.cs)写入、查询本人会话和完成，追加版本需提供当前基础版本 |
| GET /api/file/files/{fileId}/download、GET /api/file/files/{fileId}/versions/{versionId}/download | [下载](../../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Controllers/Files/VersionController.cs)校验版本归属，当前或固定版本的 ETag 判断是否继续部分下载 |
| GET /api/file/files/{fileId}/versions/{versionId}/thumbnail?size=small | [缩略图](../../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Controllers/Files/PreviewController.cs)按指定版本读取。[Worker](../../../../aspnet-core/modules/file/src/Nexus.File.Application/Files/ThumbnailHandler.cs)沿用既有任务身份、存储和缩略图任务，不开放内部预览源 |

所有 File 流程沿用 File 准入。[网关](../../../../aspnet-core/framework/src/Nexus.Bff/Middleware/SessionMiddleware.cs)校验当前会话，写入保留 Origin 和防伪头。[目标服务](../../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Filters/FileSessionFilter.cs)通过受信 Issuer 独立复核 /auth/session?application=File。未启用 File.Cutover 或匿名上传，未声称按用户隔离所有文件。网关或入口拒绝时核对响应和可观察的持久化结果，不推断目标服务产生审计。

### 请求体上限纠正

在本轮真实三站中，匿名普通上传声明 32 MiB + 1 字节，仅发送首个 KiB 即收到 401，预期 413。入口选择命名位置后未在转发前拒绝声明长度。目标 Nginx 镜像使用样本上游复现了同一问题，收到 200。已按 #304 的验收范围补充超限回归，改为选用内部位置，转发时去掉内部前缀，保留请求方法、原 API、固定回源和网关鉴权。内部前缀直访返回 404。

### Integration Test

22:35 至 22:53，按[文件专项](../../../../deploy/README.md#正式域名隔离文件传输)分阶段调用同一轮夹具。macOS Intel、Docker 20.10.14、PostgreSQL 16、Redis 7、Nginx 1.30.9、ASP.NET Core 10.0.16、Node.js 24.19.0、Playwright Core 1.56.1 和 Firefox 142.0.1。双库各在空库初始化一次，File API 与 Worker 共享本轮磁盘路径。两阶段分别使用新建 Firefox 信任库，保留同一数据库、Redis、文件目录、签名、加密与数据保护材料。回环代理只允许三站名称及当期端口。

私有阶段先通过受信浏览器上传两个内容不同的版本，经 IAM 管理接口更新已有登记并核对审计。正式域名首次登录时只读 IAM 就绪查询一次 503 后恢复。首轮请求体检查发现上述超限问题，已在原隔离环境以目标 Nginx 校验候选并重载，之后访问正式 File。未重跑初始化、业务写入或修改网关时限。

| 场景及预期 | 实际结果 |
| --- | --- |
| 切换前后当前和指定历史版本一致 | 版本列表均为 v2、v1。私有站点和 file.nekopang.site 的完整下载均为 200、10 字节，ETag 与各自版本 ID 一致，两次摘要对应下表 |
| Range 及匹配的 If-Range 只读指定字节，过期时完整重读 | 两阶段请求 bytes=4- 均得 206 和 bytes 4-9/10。当前 v2 对应 567890，指定 v1 对应 efghij。旧 ETag 请求当前版本得到 200、无 Content-Range 和完整 v2 摘要 |
| 大请求仅限两条上传路径，提前转发 | 声明 32 MiB 仅发送首 KiB，普通 POST 和分片 PUT 都提前得到 401。声明超出上限一字节，两条上传返回 413。交换方法、创建会话与完成路径分别声明 1 MiB + 1，四次均 413。正式 File 业务前后各通过一次 |
| 未授权不能新建或追加 | 匿名新建和追加均为 401。专用用户免登入站、工作台和列表读取成功，经管理员撤权后首次新建及随后追加均为 403。管理员每组回查仍为一个文件和两个原版本，IAM 审计含 UserRolesChanged |
| 普通上传及后台缩略图 | Firefox 上传 1024×512 合成 PNG，2,101,439 字节，下载摘要一致。Worker 运行中，浏览器解码 small 缩略图得到 48×24，版本列表仅一项 |
| 分片恢复、重复完成及总数 | 16,777,239 字节，服务返回分片大小 8 MiB。写第 1、3 片后刷新，查询 Uploading 及区间 [1,1]、[3,3]，仅补第 2 片。浏览器记录 PUT 顺序 1、3、2，均为 204。查询 Uploaded 及 [1,3]，两次完成均 200 且响应一致，下载摘要一致。版本列表仅一项。最终列表三个预期文件，分别 2、1、1 个版本 |

| 本轮样本 | SHA-256 |
| --- | --- |
| 历史 v1 | `72399361da6a7754fec986dca5b7cbaf1c810a28ded4abaf56b2106d06cb78b0` |
| 当前 v2 | `c775e7b757ede630cd0aa1113bd102661ab38829ca52a6422ab782862f268646` |
| 普通上传 PNG，每轮随机生成 | `76f440c9f21785e09691642d61dcd769787af5ac7d9477d1e513294d5709ba8d` |
| 分片上传 | `6c16de9aefc9fe912f0b72b20afd350fcedbdea2550a32f618a7e16ba364ac23` |

22:53 仅释放本次 ExitStack 创建的容器、网络和临时目录，确认本轮目录和网络不再存在。未对文件服务执行批量清理。

### Build Verification

通过源码和锁文件比对后，按[三站制品记录](0036-domain-sso.md#build-verification)只读复用静态站点、Debug 输出与 Playwright。未重新构建应用或 Release 解决方案。入口检查使用本地锁定的 Nginx 镜像，候选配置 `nginx -t` 通过。隔离演练中，首次调整 UUID 规则后一次目标镜像测试在 TLS 握手阶段连接重置，等待容器就绪后重新执行通过。

部署回归 107 项、目标镜像入口 9 项（含 Firefox、候选替换、上传限制和转发）、Python 编译、Node 语法及 mypy 51 个文件均通过。私有 SSH 检查固定端口 18443 当时由 #307 占用，未在此专项重复执行。部署计划 554 项，两项新增入口均为 test 且无服务关联。本文及两份更新的部署说明共检查 80 处相对链接，其中 18 处含锚点。
