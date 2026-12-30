# 部署架构与服务边界

[方案入口](requirements.md) · [可编辑部署图](../../excalidraw/cicd-deployment.excalidraw) · [扩展路线](scalability.md)

一次发布以确定版本的制品、配置和数据契约为单位。首期采用[上海双机](cost.md)，每台独立运行两个 Compose 项目。增加机器时改变服务位置和内网路由，保持镜像和公开契约一致。

## 一次请求如何跨机完成

1. 浏览器通过[开源 Nginx 入口](security.md)访问三个 HTTPS 站点。SSO 站点进入 AuthServer，IAM 与 File 各进入一个 WebGateway。三个 Vue 站点分别由对应宿主读取静态目录。每个站点保持同源 BFF，浏览器不持有 API 令牌。
2. Gateway 通过 Redis 读取加密票据，向同一 Issuer 核对会话。IAM 和 File 网关各自代理到唯一可信的内部 HTTPS 根地址。多副本阶段由该地址后面的内网代理分流。
3. IAM 通过 IAM API 管理身份和授权。File API 复核应用准入，File Worker 从 File 库领取任务。二者共享磁盘目录。业务模块不读写另一模块的表。
4. 六个常驻宿主按服务加载 Nacos 配置快照，通过 OTLP 导出指标、日志和追踪。监测故障不应阻断业务请求。用户访问和监测写入不共用公开入口。

## 四个项目的职责

| 节点 · Compose 项目 | 常驻单元 | 独立生命周期与持久状态 |
| --- | --- | --- |
| B · nexus-edge | 开源 Nginx | 按站点路由，挂载只读证书。Certbot 在宿主机定时续签。维护期间保留管理通道，停止业务写入 |
| B · nexus-business | AuthServer、两个 WebGateway、IAM API、File API、File Worker | 业务证书与各站点密钥环、静态版本、File 数据单独挂载。DbMigrator 仅按需运行 |
| A · nexus-infrastructure | PostgreSQL 16、Redis 7、Nacos 3.2.4 及内网 TLS 入口 | IAM 与 File 分库。Redis 仅存短期状态。Nacos 独立持久化 |
| A · nexus-observability | SigNoz Core、独立 PostgreSQL、Keeper、ClickHouse、HAProxy、Collector | 专用存储网和卷，独立迁移。按服务配置采集代理，主机采集器单独授权 |

B 机保存 File 文件与分片，A 机保存 File 库。[迁移](backup-recovery.md)时须统一停写。监测中心的 HAProxy 继续透传 OTLP，不处理业务站点流量。

同机通过预建的专用 Docker 网络连接，跨项目不依赖隐式服务名和启动顺序。入口网仅到达 Web 宿主，业务网连接内部 API，数据网按服务最小授权。监测存储网仅供监测组件，业务只连采集入口。跨机通过私网 DNS 和受信 TLS 连接。禁止将数据库和管理控制台直接映射到公网。

## 首期访问路径

| 发起方 → 目标 | 允许的访问 |
| --- | --- |
| 浏览器 → B | 按[访问阶段](security.md)开放。先用隧道保留 IP 调试，正式接入后仅 B 提供公网网站 80/443 |
| B → A 私网 | 业务 PostgreSQL 5432、Redis 6379 仅接受授权的 TLS 连接。Nacos 配置 API 经内网 HTTPS 443。采集代理通过双向 TLS 访问 OTLP 4317 或 4318，按实际协议放行 |
| 受控运维端 → A、B | SSH 按来源和身份授权。A 的 Nacos 控制台与 SigNoz 查询页面仅经隧道访问。监测元数据库、ClickHouse 和 Keeper 留在内部容器网络 |

以上为拟用端口，实施时核对实际监听地址、Docker 映射和防火墙。A 只向 B 的私网来源开放跨机依赖，切勿将同地域内网视为身份验证。

## 现有工程能复用什么

| 现有事实 | 设计增量 |
| --- | --- |
| [前端](../../../apps/README.md)有三个独立锁文件和构建根目录 | 分别归档 dist，保持版本路径并原子切换 |
| [统一登录](../../iam/login/deployment.md)规定三个 HTTPS 站点、回调及密钥隔离 | 自动分发证书、内网解析和登录验收 |
| [File 指南](../../file/upload/deployment.md)已有专用迁移、任务及磁盘契约 | 编排停写、启动和验证。真实文件操作须配置 File__Api |
| [现有 Compose](../../../aspnet-core/compose.yaml)用于本地数据库与缓存 | 云上另建受保护配置，禁止照搬本地无密码 Redis |
| [配置中心](../../framework/configuration-center/deployment.md)和[监测栈](../../framework/observability/deployment.md)已有独立接入规则 | 补齐宿主、Cloud Dev 环境标识和网络隔离，保留原有开发验证入口 |

主线基准 `54484265` 具备业务和测试工程。调查时本地 main 比本地跟踪的 origin/main 领先 250 个提交，不能据此推断实时远端状态。首次发布必须从已同步的受信提交做干净检出。统一授权和 AI 集成分支单独验证，合入后重新分析依赖、配置与迁移。

## 演进时保持哪些约束

采用版本清单和[节点清单](deployment.md)分开描述发布内容和部署位置。业务变更不重建数据库，基础设施升级另走变更记录和恢复演练。迁移只有一个执行者。前后端、数据库、共享配置的兼容性以测试证据为准。单机和双机都存在单点，增加业务副本只改善相应服务的处理能力和故障隔离。
