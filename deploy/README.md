# 本地全仓部署计划

在受信任的干净检出根目录运行以下命令。只需要 POSIX Shell 和 Python 3.9+ 标准库。

```sh
./deploy/nexus plan
```

成功时标准输出是完整 JSON，失败时向标准错误给出原因并返回非零。`plan` 不接受额外目标、命令或配置路径。计划读取当前检出的文件，包括未提交的新工程。它不判断 Git 来源是否可信，不读取登录表、环境密钥或 SSH 配置，不安装软件或访问主机。

## 怎样读计划

- `projects` 以仓库相对路径为键。`static` 表示独立站点，`image` 表示常驻业务镜像，`job` 表示按需迁移。`services` 对应节点下同名的服务。两个网关使用同一 WebGateway 镜像，分别挂载 IAM 和 File 静态版本。
- `bundled` 随宿主或站点交付，`build` 仅用于对应站点构建。`test`、`example`、`development` 分别用于验证、示例和开发环境。`infrastructure` 归属监测组件及其维护任务，`tool` 在执行端使用。`planned` 只列待建项目。
- `nodes` 给出上海 Ubuntu 双机的资源、角色、软件和服务。节点的 `volumes` 相对于 `/opt/nexus`，含运维目录。File API 和 Worker 共用 B 的 `data/file`，包含分片。服务 `ports` 仅列宿主机端口，`internal` 不映射，`private` 限私网，`loopback` 仅回环。Nginx 的受控调试端口依次对应 SSO、IAM、File。Certbot 续签等域名阶段再启用。
- `order` 是首次部署的依赖顺序。A 的基础设施和监测先行，B 的 DbMigrator 单执行者依次处理 IAM、File，再启动业务与入口。按需任务的副本数表示执行者数量。六个业务进程各有采集代理，监测故障不作为业务运行时依赖。
- `ready` 是待验证的条件。计划不包含实际安装版本、制品摘要、主机状态或部署成功结论。地址、主机指纹和凭据只显示引用名。

## 新增工程时

1. [入口盘点](projects.py) 独立遍历工程文件。包含 .NET 工程、package.json、前端 main.ts、Node.js 目录中的 TypeScript、Python 项目及脚本、Shell 和 JavaScript 任务、无后缀可执行文件、Compose 和监测配置。部署工具及 scripts、jobs 目录中的无后缀任务也纳入检查。忽略 Git 元数据、依赖、虚拟环境、缓存和构建目录。新类型的入口要同时添加识别规则和拒绝漏登的用例。
2. 按用途更新[工程登记](inventory/projects.py)。.NET 通过仓库内 ProjectReference 反向关联所有使用宿主。支持当前工程的显式相对路径和单层通配符，未运行 MSBuild。前端内部包按各站私有工作区归属。删除或改名时先核对原部署与数据归属。
3. 需要独立运行时，在[服务登记](inventory/services.py)明确服务、角色、卷、必要依赖和就绪判据，并更新[上海样本](environments/shanghai.json)。只填引用名，不填写真实地址或凭据。

### AI 隔离开发与验证

三站 CI 报告的 separateSuites 标明独立联调范围。仅带 AiBrowserFact 或 NodeFileAccessFact 的测试按 `NexusSuite=IsolatedAI` 归入[独立联调](../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#选择测试范围)，不按类名排除同类中的 IAM 常规测试。三站范围内的缺失、跳过和失败仍阻止交付。

`apps/ai-assistant`、`apps/ai-admin`、Node.js 工作区和 Python 实验仅在隔离环境使用。新增入口时，在[工程登记](inventory/projects.py)中逐条填写仓库相对路径。工程清单、Node.js 的 `src/*.ts`、开发宿主和实验镜像定义放在 `DEVELOPMENT`，测试、夹具脚本和检查工具放在 `VALIDATION`。例如新增 Node.js 的 `test/*.mjs` 时，每个文件都要单独登记。运行 `./deploy/nexus plan` 核对用途和空的 `services` 列表，未登记或已缺失的入口会阻断计划。

基线和依赖图可用时，仅修改这些隔离工程的代码、测试或项目内配置，增量分析只要求 `deploy` 检查，不生成上海双机制品或重启项。变更部署登记表本身仍按基础配置规则分析。部署检查仅核对归属和计划，AI 构建与业务验证另按[助手验收步骤](../docs/ai/assistant/tasks.md)执行。

## 本地功能验收

开发笔记本按改动范围验证功能，无需复现云端部署链路。安装、服务自启和整体业务验收随已购 A、B 的首次部署进行，详见[验收调整](../docs/platform/cicd/changes/0016-acceptance.md)。

在仓库根目录执行。单元测试使用 Git 和 OpenSSL 3，无需 Docker、.NET SDK、前端依赖或云端凭据。

```sh
sh -n deploy/nexus
python3 -m compileall -q deploy
python3 -m unittest discover -s deploy/tests -v
```

可选用 `mypy deploy` 检查标注。参见[变更记录](../docs/platform/cicd/changes/0007-inventory.md)。

## 增量分析

在候选提交的干净检出中运行。基线用完整 SHA。PR 传入目标分支提交，push 传入事件的 before。生产者须先核验成功清单签名与制品可用性，再把当前有效的逐组件状态从标准输入传入。失败、过期和跳过的发布不得改写这个状态，部分发布只更新实际切换的组件，回退恢复目标组件的来源。

```sh
./deploy/nexus impact pr "$(git rev-parse origin/staging)"
./deploy/nexus impact push "$(git rev-parse HEAD^)"
./deploy/nexus impact deploy < active-components.json
./deploy/nexus impact deploy iam-admin < active-components.json
```

状态 JSON 按站点目录名和 .NET 工程名索引，值包含 source（40 位 SHA）、digest（sha256 摘要）、available（已核验为 true）。首次部署传入空对象。输出 verify、build、restart 和 reasons。静态切换无需重启。缺少历史、制品或已知工程依赖图时全量处理。删除已登记入口需先确认部署和持久数据归属。对于两站各自的独立页面变更可只交付指定站点，涉及登录、共享输入或其他实例重启时会提示共同更新范围。配置单独交付后，在状态顶层 configSources 按服务名记录已生效的源 SHA，省略时沿用其宿主制品来源。

## 域名只读预检

在仓库根目录运行[隔离样例](tests/domain-precheck.sample.json)。预期退出 1，根域保留，三个子域各建议补一条 A，六项开放条件未知。命令只读取标准输入和仓库的上海拓扑，不联网、不读接入表、不改变 SSH 隧道或网站。

```sh
./deploy/nexus domain-precheck < deploy/tests/domain-precheck.sample.json
```

在获准的环境中，按[域名规格](../docs/platform/cicd/domain-spec.md)重新采集同轮证据。参照样例在仓库外生成权限为 0600 的 JSON，通过标准输入重定向给同一命令。不要提交快照、接入表或查询原文。

1. 将 `source` 设为 `snapshot`，从受控节点清单仅摘取 `nodes.B.address`（B 公网 IPv4）。`sample` 仅接受文档示例网段。预检核对 Nginx 在 B 上，`targetKnown` 表示有可比对的目标。
2. 对根域和 sso、iam、file 各自查询 A、AAAA 和 CNAME。用完整主机名作为 `dns` 的键，记录该组查询的 UTC 时间 `checkedAt`（如 `2026-12-26T00:00:01Z`）。每类按同名记录填完整结果数组，NOERROR 且无该类记录填 `[]`，不存在填字符串 `NXDOMAIN`，失败填 `SERVFAIL`、`TIMEOUT` 等。保留别名，不能只取跟随别名后的地址。查对管理侧同名用途，有冲突时填 `otherUse: true`，确认无其他用途填 `false`，未确认填 `null`。每个主机的记录仅按样例填写这五个字段，额外字段会使该项判为未知。
3. 按本轮证明逐项填写 `conditions` 中的容量验收 `#278`、DNS 管理权 `dnsControl`、备案 `icp`、腾讯云接入 `tencentAccess`、独立恢复通道 `recoveryChannel`、本轮授权 `authorization`。已满足填 `true`，未满足填 `false`，未知填 `null`。不传凭据或证明原文。

`records` 列出用途、目标类型、实测类型与时间。`pointsToB` 核对 A 记录是否仅指向 B，未知为 `null`。无冲突且匹配时保留，只有子域明确缺失才建议按默认线路和默认 TTL 补 A。根域缺失、多个目标、别名、IPv6 或其他用途须复核。查询失败或结果不一致须重查。禁止据此自动覆盖记录。

仅四项均匹配且六项条件均为 `true` 时返回 `ok: true` 并退出 0，缺项、冲突及未知状态返回 1。命令只核对输入，无法独立验证证据来源与时效。即使预检通过，`accessMode` 仍为 `private`，`publicAcceptance` 仍为 `BLOCKED`。实际放行由 [#279](https://github.com/houta-higuchi/nexus/issues/279) 单独把关。

## 只读预检和验证

`./deploy/nexus check-access` 离线检查本机私有表 docs/platform/cicd/ssh-access.local.md 的地址、端口、用户名、主机指纹格式、密钥路径与文件权限。接受控制台的完整 ED25519 指纹行。不会联网，无法确认远端身份或私钥能否登录。此表和密钥不得提交。仅在目标已获授权且满足工单前置后才运行会建立 SSH 连接的 `./deploy/nexus preflight --access-table`。

首次预检按节点输出冲突端口和软件比对。missing 表示缺包，reuse 表示已装且符合现有版本约束，conflict 阻止继续。只约束 Compose v2 的主版本，其他包只核对存在性与来源组合。采集程序、服务自启、防火墙规则和授权撤回仍须单独验收。当前 1 GiB 可用内存和 10 GiB 可用磁盘只用于初筛，无法证明全栈容量。

`./deploy/nexus preflight` 从标准输入读取私有 JSON。根对象按 A 和 B 分组。各组包含 address（IPv4）、private（私网 IPv4）、port（整数）、user、key（本机密钥绝对路径）、fingerprint（经控制台确认的 ED25519 主机 SHA256 指纹）。私有输入置于仓库外，权限 0600。CLI 只允许固定探测，按节点返回资源和阻塞项。支持 Ubuntu 22.04、24.04 和 26.04。当前核对 Ubuntu 官方源或腾讯云 Ubuntu 源的发行签名。缺少 curl、gpgv 或不能核实来源时保留阻塞项。registryPath 标明 Docker Hub 直连或腾讯云备选路径。只在配置腾讯云 Ubuntu 源的主机校验腾讯云镜像源的固定 HAProxy 清单摘要。直连结果仍单独返回，不改 Docker 配置。GHCR 的 401 仅证明认证入口可达。MCR 清单结果独立列出，离线包存在性不等于已验签。初装前发现非空 /opt/nexus 时保留现场。存在阻塞时退出 1。

## GitHub 合并与交付

将代码通过 PR 合并到 `staging` 后，在 [GitHub Actions 的 staging 运行列表](https://github.com/houta-higuchi/nexus/actions?query=branch%3Astaging+event%3Apush) 打开对应提交，查看「staging 部署结果」。运行摘要与注解显示结论、提交和详情链接。验证或打包失败时查看 verify，交付或确认失败时查看 deploy。仅当部署作业成功且服务器回读的运行版本与本次提交相同，才显示「部署成功」。部署作业内分别比对激活回执和独立状态查询中的完整提交号，跨作业只传递确认标志，避免提交号在部署环境被屏蔽后误报。失败或取消后需先查实际运行版本。无需配置额外通知密钥。开发分支可取消过期验证。staging 按提交分组，避免紧随其后的文档合并取消代码发布。部署[串行排队](https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/control-workflow-concurrency)，轮到本次提交时再次检查 staging。已有更新代码时跳过，后续仅改文档时继续发布。

[工作流](../.github/workflows/ci.yml)保留开发分支和 PR 的只读检查。PR 合并到 `staging` 后，由该分支的 push 事件按实际更新前后的 SHA 重新验证。运行器只读查询 GitHub，核对关联 PR 的目标仓库、分支、已合并时间和合并 SHA。检查报告的 stagingMerge 记录判定。部署环境仍只接受 staging 分支。直接推送到 staging、仅关闭 PR、合并到 main、定时和手动验证都不交付。纯说明文档变更仅检查文档。其他合并验证三站、.NET、浏览器、部署工具与受影响专项。未通过时保留失败报告，不上传候选包。查看 verification 制品的 report.json，trx.failures 列出失败方法、异常类别与源码行号。失败时 trx.browserErrors 汇总浏览器网络码，包含测试中的预期拒绝场景。公开报告不保留原始 TRX、参数值或异常正文。

在 GitHub Actions 对应运行的 Artifacts 中下载 `staging-<合并 SHA>-<运行 ID>-<尝试次数>`。保留七天，解压后使用 `sha256sum --check SHA256SUMS` 核对压缩包。commit 记录源码提交，built.json 记录九项制品摘要，delivery.tar.gz 包含三站静态包和六种 Linux 镜像。公开制品不得包含私有接入表和部署密钥。校验和用于传输核对，激活仍需独立验签。发布作业通过 staging 环境取得专用密钥。只接受合并后的实际提交，使用独立运行器下载同一次运行的制品、核对分支头后签名，向 B 的固定 SSH 入口提交。执行端无服务器管理权限。开发分支、未合并 PR 和手动验证都不能调用发布作业。

### staging 部署与排障

- 仓库环境 staging 仅允许同名分支。环境密钥包括 NEXUS_HOST、NEXUS_PORT、NEXUS_HOST_KEY、NEXUS_DEPLOY_KEY、NEXUS_SIGNING_KEY。保留主机指纹校验，不使用安装或日常运维身份。不要在日志中输出密钥或接入信息。
- B 使用[固定命令](staging_gate.py)限制已登记的本地出口和 GitHub Actions 地址段。仅允许 status 和 publish，不允许转发或执行任意命令。初次安装在受信工作站设置 NEXUS_ACCESS_ROOT 后运行 `python3 -B deploy/staging_setup.py`。入口代码和来源按安装时版本固定，后续变更需单独复核。云主机不直接执行仓库中提交的宿主机脚本。
- 发布作业使用 SSH 发送签名、提交与只读制品短期地址。B 通过 [分段下载器](staging_pull.py)直接从 GitHub 制品存储读取 ZIP，最多 48 个并发分段。临时地址随签名校验，仅接受 HTTPS 的 Azure Blob 地址，拒绝重定向。校验 ZIP 摘要、提交、归档大小与签名。GitHub 令牌只在托管作业使用。短期地址过期后使用原运行的 deploy 重试取得新地址。
- [接收服务](staging.py)持有发布锁，校验签名、分支、制品和双库历史。存在已评审的单向或兼容迁移时按[升级条件](../docs/platform/cicd/backup-recovery.md)完成停写，按 IAM、File 顺序迁移并核对种子。切换后检查七个容器镜像、三个首页、授权边界和 File 健康接口。迁移开始后失败时保持维护状态。常规应用切换失败时恢复旧配置并复查。
- 排查时核对 GitHub Actions 的 verify 和 deploy 步骤及环境记录。使用安装权限可在 B 查看 nexus-staging.socket 和 nexus-staging@ 实例状态。先核对当前分支、迁移记录和活动版本再决定重试。已导入的同一提交不允许替换归档。网络故障或切换失败后只重试原运行的 deploy 作业以复用原制品，重新构建可能产生不同的压缩包摘要。仅当后续提交全为文档变更且比较结果完整时，允许前一个已经验证的代码版本继续交付。服务返回与本次提交一致的 active 回执并二次查询通过，才算完成服务器发布。

文档校验读取当前提交和比较基线。历史变更记录保留迁移时的链接，已登记的旧规格和工单按[正式文档和任务表](../docs/platform/cicd/changes/0043-ci-doc-links.md)核验。新增记录应直接引用现行路径。缺失的目标会在日志中同时显示引用文件和目标路径。

[S3 专项](../docs/platform/cicd/changes/0044-ci-s3-fixtures.md)按普通存储、冲突恢复、虚拟主机回退和独占清理分四次执行。带 `NexusSuite=IsolatedS3` 的测试只在隔离桶中执行。每组使用独立的结果目录，核对指定用例、数量和完成状态。缺少任何一组结果都阻断交付。报告的 `skippedTests` 仅列出被跳过的测试名。

[容量检查](../docs/platform/cicd/changes/0045-ci-capacity.md)在自动 CI 中运行 `Capacity/run.py ci`，生成 1 万份历史文件和 100 份日增样本。[CI 磁盘门槛](../docs/platform/cicd/changes/0046-ci-disk.md)为启动前至少 4 GiB，运行中剩余空间须超过 1 GiB。托管运行器使用 PostgreSQL 16 的本机二进制目录，测试独立创建和清理临时集群。千万级验收使用[手动全量命令](../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#隔离容量验证)。

CI 使用只读工作流和隔离运行器。公开仓库在标准 ubuntu-24.04 运行器上可省略 NEXUS_CI_MINUTES，参见 [GitHub Actions 计费范围](https://docs.github.com/en/billing/concepts/product-billing/github-actions)。设置变量时必须为正整数，零或无效值暂停运行。其他环境缺少额度时失败。它不自动查询或调整账单。检查结果按运行和重试编号留存，未经验证不可发布。上传响应契约与对应单元测试改动验证三站、.NET、浏览器、磁盘及 S3 重放。上传实现、数据库与存储实现的改动继续要求容量专项。真实 kkFileView 渲染测试按[独立预览说明](../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#版本预览与图片缩略图)执行，自动 CI 不调用外部渲染服务。托管验证机执行检查时临时将新接口的 IPv6 addr_gen_mode 设为 1，减少容器启动时 Chrome 遇到的链路本地地址变化。退出后恢复原设置。托管 Linux 存储检查在临时目录下载 SeaweedFS 4.59，核对固定摘要后启动回环实例。本地仍可通过 WEED_BIN 指定。专项依赖为隔离的 PostgreSQL 16、SeaweedFS、Docker 及 Chrome，缺失时不会放行。使用 `python3 -m unittest discover -s deploy/tests` 运行本地门禁和计划测试。

## 可选的 SSH 预检排障

以下命令仅用于排查 SSH 探测代码。默认本地测试和 CI 均不调用该脚本，云端安装也不以运行此脚本为前提。

```sh
docker build -t nexus-preflight:offline -f deploy/tests/Dockerfile.preflight deploy/tests
python3 deploy/tests/ssh_pair.py
```

使用两个临时 Ubuntu 容器及其专属网络。SSH 只绑定本机回环，凭据临时生成，主机指纹从容器控制面取得。测试前后比对软件清单、密钥和网络状态，另行在临时节点制造主机身份及已有数据冲突。容器无法代替整机启动、磁盘和防火墙验收。

## 制品构建

完成三个站点构建与 .NET Release 构建后，在相同干净提交运行 `./deploy/nexus package /path/to/new-directory`。使用新的输出目录，三个静态 tar 只收录各站 dist，六个 .NET 工程按 Release 发布到临时目录，生成 Linux amd64 镜像并校验单平台 OCI 布局。使用 curl 从 MCR 获取按摘要固定的 ASP.NET 10 运行层，NEXUS_BASE_CACHE 可指定复用目录。校验下载及解压摘要后用硬链接复用基础层，以非 root 身份启动。输出目录需支持硬链接。三个静态包按文件摘要命名，六个 OCI 目录按镜像清单摘要命名。downloads 与 base 是本地缓存，不随包交付。打包失败需要另选新目录，禁止将部分输出标为成功。

本地签名与暂存验证依赖 OpenSSL 3。测试使用临时 Ed25519 密钥，检查内容摘要、签名、平台、保留规则与静态归档路径。CLI 打包不会签发正式版本或写入 GHCR。签名清单中静态包 size 是归档字节数，OCI 的 size 是镜像清单字节数。暂存验证逐层检查目录、摘要、大小和平台，不切换生效版本。

签名清单的 config 按六个 Data ID 记录 SHA-256，inventory 为拓扑摘要。migrations 分别保存 iam、file 的 from 和 to 版本。compatibility 保存兼容证据摘要 evidence 和共同更新组件列表 together。历史签名清单兼容旧标识，新清单不再包含该字段。生成、签名前和验签后均检查结构。真实凭据、证据来源和发布身份仍需由受信执行端校验。

在完成 Release 构建后，从仓库根目录运行 `python3 deploy/tests/worker_linux.py`。使用 Docker 和相同摘要的 Linux amd64 运行镜像，在禁用网络的容器中以 1654 身份加载 Worker 发布目录。通过实际依赖注入取得缩略图编码器，检查两个输出尺寸。该项只验证已发布编码器，不连接业务数据库。

## 配置核对

[配置计算](configuration.py) 比较基线、控制台和候选文档。保留控制台临时变更时必须逐路径附带工单号 ticket 和 UTC 到期时间 expiresAt。冲突、敏感键和缩短保留期都会中止。条件更新与重启接口暂用隔离测试实现，真实控制台及副本尚未接入。详见[工单进度](../docs/platform/cicd/progress.md)。

## 上海双机基础软件

工单 07 只允许在受信检出中、获得本轮临时安装授权后运行。使用本机私有接入表和固定 SSH 指纹。两个命令均会在主机上使用非交互 sudo。仅适用于本次 Ubuntu 26.04 amd64、腾讯云 Ubuntu 源、未启用 UFW、无 Nexus 目录的初装环境。不会关闭已启用的防火墙。其他环境先核对来源、包锁和访问策略。

```sh
./deploy/nexus base-packages --prepare
./deploy/nexus base-packages --apply
```

两次均先检查双机。prepare 核对安装计划并在目标机缓存依赖。apply 复核后按 A、B 顺序安装，每台检查服务并重新读回版本后才继续下一台。snapshot 的 before 表示安装前检测，after 表示安装后读回。任一步失败即停，报告节点和阶段。先排查该阶段，再运行同一命令复核，已满足的软件不重装。仅新增软件，不批准升级、降级或删除。安装 Docker 会创建默认网桥与相应的容器网络规则。此命令不启动业务容器，不映射端口。新装 Certbot 暂停续签定时器，不申请证书。安装器仅在新装前创建 /var/lib/nexus-certbot-timer.pending，停用成功后移除。中断重试时只处理由 root 保管的待办目录，已有证书时停止。已安装且兼容的 Docker CE 和 Compose 插件可成对复用，缺一时停止，避免混装发行渠道。

版本见[安装器](bootstrap.py)。Cloud Dev 不安装备份工具，也不要求电脑接收数据。应用版本回退无法找回已丢失的数据。见[范围调整](../docs/platform/cicd/changes/0022-remove-backup.md)。依赖包仍需可用的 Ubuntu 索引和缓存。本命令尚不支持全离线安装、采集代理和监测附加文件。

## 在独立工作树进行私有首发

受信执行端使用主仓库中原有的接入表和密钥。NEXUS_ACCESS_ROOT 指向持有 docs/platform/cicd/ssh-access.local.md 与 pems 的原检出根目录，不能指向外部提交提供的目录。执行前确认有本轮安装和私有发布授权。不要把安装账号交给 CI。下例适用于主仓库或其关联工作树，使用 Git 公共目录的父目录定位受信主仓库。

```sh
export NEXUS_ACCESS_ROOT="$(dirname "$(git rev-parse --path-format=absolute --git-common-dir)")"
./deploy/nexus cloud access
./deploy/nexus cloud images
./deploy/nexus cloud database
./deploy/nexus cloud configuration
./deploy/nexus cloud monitor
./deploy/nexus cloud site
```

access 只登记当前受信 SSH 来源。后续出口地址变化会停止，不自动放宽限制。部署账号只可查询状态，运维账号还可查基础版本。站点密钥只允许接到 B 的 127.0.0.1:18443。未向这些账号授予 sudo、Docker 控制权或通用端口转发。

database 使用 A 上独立的 IAM 与 File 数据库和 Redis TLS。B 在内部 Docker 网桥 nexus-clients 上按连接启动固定的 SSH 通道，A 的每把服务密钥只可连接一个回环端口。configuration 在 A 上准备 Cloud Dev 独立命名空间及六个只读身份。monitor 使用独立项目、数据库和存储卷。NEXUS_HISTOGRAM 可指向与仓库锁定摘要一致的 histogram-quantile_linux_amd64.tar.gz。镜像来源见[镜像锁](inventory/cloud-images.json)。首次执行需要两机按节点准备相应镜像，不修改宿主机 Docker 全局配置。

下列命令只用于空环境首发。构建读当前 HEAD 的 Git 归档，不打包未提交改动。为每轮构建使用全新目录，父目录仅执行端用户可读写。构建失败查对应站点、dotnet.log 与 package.log。构建不会写入云主机。确认来源、验证结果和空库状态后才能运行后续两步。

```sh
out="$HOME/nexus-private-$(git rev-parse HEAD)"
./deploy/nexus build-private "$out"
./deploy/nexus send-private "$out"
NEXUS_SOURCE="$(cat "$out/commit")" ./deploy/nexus cloud launch
```

send-private 通过受信执行端签发私有候选包，B 校验签名、归档摘要和镜像 ID。launch 串行执行首次 IAM、File 迁移并启动两个 API、认证中心、两个网关、Worker 和 Nginx。首次安装后用 [staging 工作流](../.github/workflows/ci.yml)发布应用。不要用这个命令覆盖已有版本。

上传、验签导入和启动复核共用接收锁。新接收的归档在版本目录中保留硬链接。首发重试会对照 Git 中的迁移清单，仅空库可启动迁移，记录不完整、版本不同或必要种子表为空时停止。已有成功标记时只复核，不重复启动。执行端有本轮安装权限时，可单独复核签名包、静态目录、运行镜像、迁移及站点健康。使用实际发布的提交。

```sh
NEXUS_SOURCE='<实际发布的完整提交号>' ./deploy/nexus cloud verify
```

## Mac 访问已发布的私有站点

在本机原受信网络双击 [open-private.command](open-private.command)，也可以在工作树根目录运行 `./deploy/open-private.command`。脚本默认从主仓库定位接入表和密钥。只使用站点专用密钥连接，登录不需要 sudo。若 SSH 出口已变化、18443 端口被占用或主机指纹无法核对，先确认接入条件。

脚本核验三个站点独立的公钥、主机名、有效期和证书链，在临时 Firefox 配置中导入主仓库 pems/cloud-dev/private-ca.crt，不修改系统钥匙串。在打开的独立窗口使用 [IAM](https://iam.localhost:18443/)、[File](https://file.localhost:18443/) 和 [SSO](https://sso.localhost:18443/)。只用于受控测试数据。使用完毕按 ⌘Q 退出该浏览器，隧道随之关闭。单独运行 `./deploy/nexus private-site` 只提供回环通道，需预设 NEXUS_ACCESS_ROOT，按 Ctrl+C 关闭。

本机已准备 playwright-core 1.56.1 配套的 Firefox 1495。若浏览器缓存丢失，在 apps/iam-admin 下按锁文件恢复依赖后执行下列命令。保留其他项目已安装的浏览器版本。

```sh
PLAYWRIGHT_SKIP_BROWSER_GC=1 node node_modules/playwright-core/cli.js install firefox
```

## 四域名隔离入口

[入口模块](domain_entry.py)供 B 上的隔离演练复用，未接入现行发布命令。计划仍保留原调试端口，私有入口继续通过受限 SSH 访问。仅在临时独立目录中使用以下接口。

- `challenge()` 返回 HTTP-01 阶段的 Nginx 配置。将验证文件放在 `root/entry/webroot/.well-known/acme-challenge/`。登记的四个域名仅可用 GET 读取验证文件。
- `render(version)` 返回 HTTPS 阶段配置。将结果写为 `root/entry/<version>/nginx.conf`，同级准备测试站点链 `fullchain.pem`、私钥 `privkey.pem`（0600）和内部 CA `upstream-ca.pem`。版本仅用英数字、下划线和连字符，保留 current、webroot。目录限维护者写入，每版独立，发布后保持只读。
- `root/entry/current` 为指向已验证版本名的相对符号链接。B 将整个 entry 目录只读挂载到 `/entry`，使用 [锁定镜像](inventory/cloud-images.json)同摘要的 `domain_entry.IMAGE`，以 `nginx -c /entry/current/nginx.conf -g 'daemon off;'` 运行。仅映射回环。隔离网络内三站域名指向入口，固定上游为 `auth-server`、`iam-gateway`、`file-gateway` 的 HTTPS 8443，证书名称与别名相同。入口只记录回访的站点、方法、固定路径和状态。
- `Gate(root, network, edge, trust, indexes, port=443)` 接受临时根目录、隔离网络、入口容器标识、独立测试 CA 文件、三站首页摘要和 HTTPS 回环端口。`indexes` 以三个完整主机名为键，值取自受信制品中对应 index.html 的 SHA-256 小写十六进制摘要。禁止从候选站点或在用挂载目录计算期望值。候选、重载和恢复均逐站核对完整响应。先准备 state 目录。`check(version)` 对照固定站点、镜像和 Nginx 配置，启动临时回环入口验证证书与三站响应，返回叶证书 DER。`activate(version)` 与部署共用 `state/deployment.lock`，独占期间校验、原子切换链接、平滑重载并复核。候选失败复核原版，切换后复核失败恢复旧链接并尝试重载。无法验证旧版时停止隔离入口，调用方须处理异常并核实恢复结果。

[专项验证](tests/domain_entry_integration.py)需要本机 Docker、OpenSSL 3、SSH、Node.js 24、按应用锁文件安装的 IAM Admin 依赖及 macOS Firefox 1495。确保本机回环 443、18443 空闲。首次准备 Ubuntu 测试镜像时在既有[SSH 夹具](tests/Dockerfile.preflight)中补装 OpenBSD netcat。仓库根目录执行下列命令。测试只在新建浏览器配置中导入临时 CA，不改系统解析和信任。

```sh
export PATH="$HOME/.nvm/versions/node/v24.19.0/bin:$PATH"
docker pull "$(PYTHONPATH=deploy python3 -B -c 'from domain_entry import IMAGE; print(IMAGE)')"
sed 's/openssh-server iproute2/openssh-server netcat-openbsd iproute2/' deploy/tests/Dockerfile.preflight | docker build -t nexus-entry-ssh:offline -
python3 -B deploy/tests/domain_entry_integration.py -v
```

样本站点用于识别三条回源路径。真实服务的登录和文件操作分别见下文两个隔离专项。[验证结果与边界](../docs/platform/cicd/changes/0035-domain-entry.md)仅适用于隔离环境。

### 双模式发布检查

受信工作站使用 `python3 -B deploy/staging_setup.py --upgrade` 更新 B 上的接收程序。先确认安装权限、维护窗口和可信版本。工具持有部署与接收锁，仅更新已知摘要的两个模块，复核其他模块和套接字状态。升级在隔离目录验证过，实际 B 机仍需执行。域名切换另按[部署指南](../docs/platform/cicd/deployment.md)评审。

[发布检查](staging.py)在激活、独立状态查询和失败恢复时按当前 Compose 的 Issuer 与两个 Home 选择三站。六项服务和两项 Home 必须一致。私有模式使用 `*.localhost:18443` 与原 `ca.crt`，域名模式使用三站的 `*.nekopang.site` 与受控的 `certificates/domain-ca.crt`。只连接 B 的回环地址，保留外部 Host、SNI 和证书校验，不经环境代理或重定向。发现文档必须指向当前 SSO 的精确 `/.well-known/jwks`，实际读取并检查 RSA 签名公钥集的响应状态和字段，令牌验证仍由业务服务执行。发布命令不能指定目标站点或信任源。独立演练可调用 [check_site_content](cloud_apps.py) 并提供静态包目录、`private` 或 `domain`、测试 CA 文件和可选回环映射端口。

在已具备[入口镜像](#四域名隔离入口)、Docker Compose v2、OpenSSL 3、Python 3 和 curl 的本机，从仓库根目录运行以下命令。

```sh
python3 -B deploy/tests/domain_release_integration.py -v
python3 -B -m unittest discover -s deploy/tests
```

[专项](tests/domain_release_integration.py)只在临时目录、随机回环端口和独立 Compose 网络运行。七个样本容器复用已锁定镜像，使用一次性提交标识、标签、签名和测试 CA。HTTPS 样本提供发现文档、静态首页和内部 API 响应。在 Docker Desktop 上仅将传输地址映射至测试监听器。输出中的 ISOLATED ONLY 表示未触发托管发布。验收范围见[检查记录](../docs/platform/cicd/changes/0039-domain-release.md)。

## 四域名隔离续签

[续签演练](tests/domain_renew_integration.py)复用[四域名隔离入口](#四域名隔离入口)的目标镜像、三站 HTTPS 上游样本、OpenSSL 和 Firefox 环境。无需 SSH 测试镜像，另需下列两个固定摘要的测试镜像。Pebble 和 Certbot 只接入临时 Docker 内部网络，四个名称均为该网络内的入口别名，HTTP-01 访问容器内端口 80。宿主 HTTPS 随机绑定回环端口。测试不会查询公网 DNS、修改系统信任或启用线上续签。

```sh
docker pull ghcr.io/letsencrypt/pebble@sha256:0c81f05db371f436c97fb894bd6d2ab8fc9c8e2ce40f8bef8a8e15941bcd75ef
docker pull certbot/certbot@sha256:9626d72120577cf72da4fc7948806e9993598981720a4cbe04340a502468d67b
python3 -B deploy/tests/domain_renew_integration.py -v
```

[续签任务](domain_renew.py)在隔离入口已就绪后运行。维护者在入口以外保管 Certbot 的账户、续签配置、站点证书和日志。隔离客户端把专属目录 `home` 映射到 `/etc/letsencrypt`，仅与入口共享 `entry/webroot`。入口不能挂载 `home`、客户端日志或 Docker 控制套接字。

- 受信任务以 `renew(gate, lambda: certbot(home, command, gate))` 执行，`command` 是维护者固定的 Certbot renew 参数列表，仅指向隔离签发端和 `nekopang.site` 这一证书。不可接收浏览器、发布制品或远程命令提供的参数。演练在隔离环境强制续签，未安装线上定时器。
- 签发前独占 `state/deployment.lock`，与入口和 staging 发布共用。抢锁失败不启动签发，等待下一次执行。首次 certonly 的证书需先显式部署。未到期的 renew 不触发钩子，只有 live 的证书链和密钥与当前部署逐字节一致时才直接复核入口。内容变化后须由部署钩子把新链和密钥交给 `home/deployed`，任务复核与 `live` 一致，再装入独立的 0700 版本目录。私钥权限为 0600，入口只读。交付与现行链和密钥完全相同时只复核现行入口。切换校验以独立 CA 为准，四个名称必须与登记清单完全一致。复检使用新的 TLS 连接，逐站比对完整叶证书 DER、根域跳转和三站响应。
- 维护者在任务标准错误或 Python 的 `domain-renew` 错误日志查看站点、失败阶段及恢复状态。按 `baseline`、`issue`、`candidate`、`reload`、`probe` 分别核对原版、签发交付、候选、重载或实际 HTTPS。错误不会附带 Certbot 输出。仅复检旧版成功才报告保留或恢复。无法确认有效版本时停止该隔离入口，`closed` 表示已确认停止，`close-unconfirmed` 需立即检查容器和监听端口。修复后再用已验证版本恢复，不用无效版本强行开放。

## 正式域名隔离登录

[三站专项](tests/domain_sso.py)在本地新建 PostgreSQL 的 IAM 和 File 两库、Redis、密钥环、存储目录和短期 CA。只在首次准备空库时运行 DbMigrator。首次改密和 IAM 受限用户均属于合成基线。测试使用 CloudDev 宿主、临时服务身份和 #302 的 Nginx 入口，不接入 Nacos 或线上节点。需要 Docker、curl、OpenSSL 3、.NET 10、Node.js 24、macOS Playwright Firefox 1495 以及本地已有的 postgres:16-alpine、redis:7-alpine、mcr.microsoft.com/dotnet/aspnet:10.0 和[同摘要的 Nginx 镜像](#四域名隔离入口)。

在仓库根目录执行下列命令准备制品。正式发布仍走现行构建流程。

```sh
set -e
for site in sso iam-admin file-admin
do
  (cd "apps/$site" && corepack pnpm install --frozen-lockfile && corepack pnpm build)
done
(
  cd aspnet-core
  for project in services/src/Nexus.AuthServer services/src/Nexus.DbMigrator \
                 services/src/Nexus.Iam.HttpApi.Host services/src/Nexus.File.HttpApi.Host \
                 services/src/Nexus.File.Worker gateways/src/Nexus.WebGateway
  do
    dotnet build "$project" -c Debug
  done
)
node --test deploy/tests/domain_audit.test.cjs
python3 -B deploy/tests/domain_sso.py
```

若已对比上述工程源码及锁文件一致，可将 `NEXUS_SITE_BUILD_ROOT` 指向准备好这批制品和 IAM Admin 依赖的受信本地工作树，直接运行最后一条命令。仅复用只读构建结果，不复用环境、账号和会话。

[浏览器场景](tests/domain_sso.cjs)先在私有三站建立基线，再经 IAM 网关回读并更新两套登记。服务重启后，正式域名只在隔离网络内解析。Firefox 使用临时信任库，通过仅接受当前三个名称和精确端口的回环 CONNECT 代理保留 TLS 主机名和外部端口。浏览器和旧会话复检均要求证书有效。首次管理员登录后用只读用户查询确认 IAM 管理代理就绪，仅该探测遇到 503 时最多再试四次。业务断言、登记写入、撤权及退出不重试。每次更新登记（含回切）、撤权和拒绝准入都对比审计 ID，校验新增事件的动作、应用、操作者、目标和结果。管理事件的公开目标为操作人用户名，另按登记或账号回读实际变更。查看[验证记录](../docs/platform/cicd/changes/0036-domain-sso.md)了解具体覆盖范围和实际结果。

后续文件与恢复专项可在同一个 `ExitStack` 中复用 `Sites.prepare()` 的空库基线，按阶段调用 `switch(True)` 和 `switch(False)` 切换宿主与入口并保留持久目录。调用 `browser(stage, script)` 在独立 Firefox 配置中运行同目录脚本，从标准输入接收仅限本轮的登录参数。脚本可调用导出的 `browser`、`login`、`switchApp`、`registrations`、`change` 和 `logout`。变更登记前保留恢复所需的受控管理会话。不得把敏感值写到日志、命令行或仓库。

## 正式域名隔离文件传输

按[三站准备步骤](#正式域名隔离登录)构建制品，或使用相同源码和锁文件的本地制品，执行下列命令。该专项自行初始化空库，不需要预先运行登录专项。

```sh
python3 -B deploy/tests/domain_file.py
```

[文件专项](tests/domain_file.py)为一次性测试独占两库、缓存和共享磁盘目录。只运行本地已有的镜像。私有三站与正式三站共用这轮数据，切换时保留已有应用、客户端身份、密钥和存储。结束时释放本轮资源。不要传入真实账号或线上配置。

- [Firefox 场景](tests/domain_file.cjs)在切换前通过现有 File 入口上传 v1、v2，记录版本和 SHA-256，切换后按文件及指定历史版本重新下载。校验 Range、当前和过期 If-Range、匿名与撤权后拒绝、PNG 普通上传与 Worker 缩略图。分片上传先写第 1 和第 3 片，刷新页面后按会话进度补第 2 片，重复完成后检查版本列表和下载摘要。
- 正式入口默认限制请求体为 1 MiB。仅普通上传 POST /api/file/files 与 PUT /api/file/uploads/{uploadId}/parts/{partNumber} 使用 32 MiB 并关闭请求缓冲。分片例外要求标准 UUID 和从 1 起的十进制分片号。File 服务继续复核身份、会话、归属和分片范围。专项只发送声明长度的一小部分，检查匿名写入能提前收到 401，超过相应上限得到 413。
- 仅用只读查询等待服务就绪。缩略图生成期间允许短暂 404。失败时按[隔离验证记录](../docs/platform/cicd/changes/0037-domain-file.md)核对阶段，切勿对真实环境重放样本写入。此结果不代表公网可用。

## 隔离切换与私有回切

[恢复专项](tests/domain_recovery_integration.py)复用[正式域名隔离登录](#正式域名隔离登录)的只读构建输出和[四域名隔离入口](#四域名隔离入口)的本地 SSH 测试镜像。保持本机回环 18443 空闲。在受信工作树根目录运行下列命令，勿与其他重型三站套件同时冷启动。

```sh
python3 -B -u deploy/tests/domain_recovery_integration.py -v
```

[演练程序](tests/domain_recovery.py)仅使用本轮生成的站点身份、主机指纹和内部网络。普通私有访问和维护者恢复分别经两个受限 SSH 入口，均只可执行站点强制命令。演练开始前从受信构建目录保存三站独立首页副本，固定首页与各宿主 Nexus 程序集 SHA-256 及运行镜像 ID。实际挂载单独复制的站点目录。每次复核时检查六个运行容器的进程、程序集、只读挂载、Issuer 与两站 Home，再经原 SSH 通道核对三张私有证书和首页。替换隔离 Worker 的程序集或把实际 File 首页换成旧版均须拒绝放行。正式主机名只在本轮内部网络中解析，Firefox 通过临时回环代理保留 SNI 和实际 Host。

[浏览器](tests/domain_recovery.cjs)用合成管理员和两版短文本检查身份、权限、版本列表、ETag 和下载摘要。空库初始化只运行一次，切换只重启应用和入口。演练不连接真实节点，不读取云接入表，不产生 staging 发布回执。详见[隔离记录](../docs/platform/cicd/changes/0040-domain-recovery.md)。
