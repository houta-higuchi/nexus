# Cloud Dev 部署与回退

## 日常发布

把应用变更通过 PR 合并到小写的 `staging` 分支。[GitHub Actions](../../../.github/workflows/ci.yml) 读取合并记录，核对仓库、目标分支和合并 SHA。直接推送、强推、创建分支、合并到 main、手动运行和定时检查均不交付。纯文档变更只验证文档。**本地合入 main 不更新服务器。**

1. 在干净的 Ubuntu 24.04 运行器中按锁文件构建 SSO、IAM Admin 和 File Admin，使用 Node.js 24、pnpm 10.33.4、[.NET 10 SDK](../../../aspnet-core/global.json) 和 Python 3。运行部署工具、应用、真实浏览器及受影响的专项验证。失败时不得跳过必测项。
2. 打包三个静态站点和六个 Linux amd64 镜像，包含认证中心、WebGateway、IAM API、File API、File Worker 和按需运行的 DbMigrator。两个网关共用 WebGateway 镜像。候选制品保存在同轮 GitHub Actions 运行中七天。
3. 部署串行排队。轮到当前提交时，如已有更新代码则跳过。后续仅文档差异可继续。部署作业核对制品、签名并经 B 的受限 SSH 入口提交。B 下载、验签、检查迁移与当前分支，再切换服务、复核站点与接口。A 上的数据库、Redis、Nacos 和监测服务沿用现状。
4. 在 [staging 运行列表](https://github.com/houta-higuchi/nexus/actions?query=branch%3Astaging+event%3Apush) 选择合并提交。查看「staging 部署结果」的注解和摘要。激活回执、独立状态查询均须匹配完整 SHA，结果作业只接收确认标志。未设置外部消息服务。

AI 助手、AI 管理后台及 Node.js 服务沿用[主线的隔离验证范围](../../../deploy/README.md#ai-隔离开发与验证)，没有加入上述三站发布包。

## 身份与网络

GitHub 环境 `staging` 仅允许同名分支。环境密钥 `NEXUS_HOST`、`NEXUS_PORT`、`NEXUS_HOST_KEY`、`NEXUS_DEPLOY_KEY` 和 `NEXUS_SIGNING_KEY` 仅供激活步骤使用，必须由环境注入。固定 SSH 主机密钥，将部署身份与签名身份分开保管。B 需能从 GitHub 读取分支状态并通过 HTTPS 下载临时制品。不得将安装账号、短期下载链接或个人密钥写进仓库。公开仓库标准运行器默认可省略 `NEXUS_CI_MINUTES`，显式设置时必须为正整数。

当前采用私有入口，站点证书与回环域名匹配。三站只通过专用 SSH 通道访问 B 的 127.0.0.1:18443。没有开放公网、启用 UFW 或申请正式域名证书。File API 与 Worker 共用 B 的持久目录，发布时不能删除数据目录、密钥环和证书。

开放前按[域名只读预检](../../../deploy/README.md#域名只读预检)核对四个主机名及六项前置。缺项继续使用 SSH 隧道与私有三站。当前仅有[隔离验证记录](changes/0034-domain-precheck.md)，公网切换与业务验收仍须另行执行。

[四域名隔离入口](../../../deploy/README.md#四域名隔离入口)可在临时网络演练 HTTP-01、四站 HTTPS、固定回源、候选校验和受限 SSH 访问。它使用本机回环与测试 CA，没有开启现行发布流程中的公网入口。[演练记录](changes/0035-domain-entry.md)单独列出验证范围。

[双模式发布检查](../../../deploy/README.md#双模式发布检查)按生效的服务地址核对发现文档与三站首页，失败恢复时重新读取恢复后的配置。每次确认须核对目标提交对应的签名清单、运行镜像及站点制品。状态查询有冲突、回执缺失或版本检查未执行时不登记成功。现行服务器接收程序按安装版本固定，[本地验证](changes/0039-domain-release.md)不代表已更新该程序或已切换域名。

[四域名隔离续签](../../../deploy/README.md#四域名隔离续签)使用独立的 Pebble 测试签发端、Certbot 和临时入口验证换证及失败保护。演练与现行 staging、私有三站和公网 DNS 隔离。见[续签记录](changes/0038-domain-renew.md)。正式签发、定时器及实际换证仍由 #279 另行实施。

[三站隔离登录专项](../../../deploy/README.md#正式域名隔离登录)使用正式主机名和真实 WebGateway、AuthServer、IAM 与 File 宿主。[验证记录](changes/0036-domain-sso.md)列出回访、会话与拒绝检查。当前源码中的 IAM 管理代理还要求独立的 `IAM__GatewayCredential` 及目标侧 `Authorization__Gateway__Sha256`。现有私有装配未提供这对配置，隔离环境临时生成，线上状态待单独核对。不得以关闭来源检查处理缺项。

[隔离文件专项](../../../deploy/README.md#正式域名隔离文件传输)在同一轮临时存储中比较切换前后的文件和历史版本，并检查断点续传、缩略图、请求体限制与拒绝写入。查看[文件验证记录](changes/0037-domain-file.md)了解范围和证据。

## 首次安装与初始化

以下操作仅适用于获准的空环境。已运行的两机无需重复初始化。命令均从受信检出根目录执行，安装使用本机私有接入表和短期 sudo。实际首发采用上海 Ubuntu 26.04 amd64、Docker 29 和 Compose v2。见[镜像摘要锁](../../../deploy/inventory/cloud-images.json)和[基础软件说明](../../../deploy/README.md#上海双机基础软件)。

1. 执行 `./deploy/nexus plan`、`./deploy/nexus check-access` 和 `./deploy/nexus preflight --access-table`，核对主机指纹、私网链路、容量、软件源、现有数据及端口。未知数据或版本冲突时停止。
2. 依次执行 `./deploy/nexus base-packages --prepare`、`./deploy/nexus base-packages --apply`。按[私有首发步骤](../../../deploy/README.md#在独立工作树进行私有首发)准备身份、镜像、双库与 Redis、Nacos、监测和站点入口。A 先于 B 就绪。
3. 按相同说明从已验证的提交执行 `build-private`、`send-private` 和 `cloud launch`。仅空库初始化时依次执行 IAM 和 File 迁移。复核种子、签名包、站点、两个网关、两个 API、认证中心与 Worker。按[发布入口说明](../../../deploy/README.md#staging-部署与排障)配置受限发布通道。
4. 已初始化的双库按[迁移保护](backup-recovery.md)执行升级。现有接收程序先按[升级说明](../../../deploy/README.md#双模式发布检查)更新。发布时 B 在 IAM 网关凭据和 API 校验摘要同时缺失时生成一对并写入受保护的配置。已有配对复用，单项缺失或不匹配时停止。

## 已有私有三站升级到正式域名前

[域名切换准备](changes/0033-domain-integration.md)已在隔离环境通过。现有环境继续使用私有入口。合入代码不会自动更新 B 的接收程序，也不会启用正式域名。以下步骤供 [#279](https://github.com/houta-higuchi/nexus/issues/279) 核对，执行切换仍需独立授权。

1. 在仓库根目录运行 `./deploy/nexus plan`，按[只读预检步骤](../../../deploy/README.md#域名只读预检)输入受控快照。确认容量、DNS 管理权、备案、接入、恢复通道与本轮授权。样例返回 1 和 `publicAcceptance: BLOCKED` 符合预期。即使真实快照返回 0，也须另验公网连通性。
2. 按[双模式发布检查](../../../deploy/README.md#双模式发布检查)核对已安装接收程序、可信旧摘要及可恢复版本。现有安装器不能直接升级本轮基线，缺少获批升级路径时停止。由受控配置分别注入 IAM 网关凭据和服务端校验摘要，核对[身份与网络](#身份与网络)中的配对配置。不要把隔离测试值带入已有环境。
3. 在独立管理通道可用时，成组保存当前证书、入口配置、内部别名、六个服务的 Issuer、两站 Home、客户端登记和发布检查配置。记录当前制品、账号权限与已有文件版本摘要。确认有可用的数据备份。此次升级无需迁移或重新播种数据库，也不改变 File 存储。
4. 获准切换时，让发布、入口更新和换证互斥。暂停新登录及文件写入，等待在途上传结束。按[精确登记表](domain-spec.md#统一登录与访问边界)经 IAM 管理入口更新已有登记，保留身份、密钥和授权范围。同步更新服务地址、内部解析和信任链，重启受影响的服务。验明四站证书、三站内容、发现文档和运行版本，再核对原账号登录、文件摘要及双站退出回访，全部通过才恢复写入。
5. 任一步失败按[私有回切顺序](#域名切换前的隔离恢复演练)成组恢复。不要用重建数据库或覆盖文件的方式回切。只有首次外网验收 [#280](https://github.com/houta-higuchi/nexus/issues/280) 通过，且后续 staging 合并发布另获批准，才执行 [#308](https://github.com/houta-higuchi/nexus/issues/308) 的发布后公网复验。

## 验证与故障处理

本地仅验证改动涉及的功能。在仓库根目录执行下列命令，无需服务器凭据。

```sh
./deploy/nexus plan
python3 -B -m unittest discover -s deploy/tests
```

安装维护者在有权限的受信检出中可另行执行下列命令，替换成实际已发布且本地 Git 可读取的完整提交号。预期返回 `ok: true` 和一致的 source。Mac 访问命令仅使用站点身份，关闭专用浏览器即可结束通道。

```sh
NEXUS_SOURCE='<实际发布的完整提交号>' ./deploy/nexus cloud verify
./deploy/open-private.command
```

| 现象 | 处理 |
| --- | --- |
| 验证或打包失败 | 查看 verify 与 verification 制品的 report.json，按失败阶段处理。此时未切换线上版本。 |
| 下载、签名或 SSH 失败 | 核对分支头、主机指纹、来源限制与网络。先查运行版本，确认仍需交付后在制品有效期内重试原运行的 deploy。 |
| 切换时健康检查失败 | B 尝试恢复上一份 Compose 配置、重新加载 Nginx 并复查旧版。恢复失败时停止发布，保留现场与旧制品。 |
| 提示版本未确认 | 先核对服务器状态和结果作业注解，避免重复部署已经生效的版本。 |
| 已成功发布后需撤销代码 | 确认旧代码兼容现有数据与配置后，通过回退 PR 合入 staging，再走同一交付流程。不能用应用回退撤销数据库或文件写入。 |

本功能不提供数据备份与还原。涉及不可逆操作时先确认可用的外部恢复方案。首次受控安装、三站业务、失败拦截和成功提示的实测范围见[部署进度](progress.md)与[版本回执记录](changes/0029-deployment-receipt.md)。后续本地合并结果没有自动获得这些线上验收结论。

## 域名切换前的隔离恢复演练

依照[复测说明](../../../deploy/README.md#隔离切换与私有回切)在本地新建一次性环境。登记或入口故障时，先关闭候选入口，再经保留的独立管理通道恢复原私有配置和登记。原账号重新登录、角色与权限、历史文件版本、统一退出回访和私有发布检查均通过后才可恢复写入。复检异常继续维护并告警。数据库和文件目录跨阶段保留。

[演练结果](changes/0040-domain-recovery.md)仅覆盖隔离样本。未启用线上切换、回退或数据恢复，现行 staging 仍使用原有发布流程。
