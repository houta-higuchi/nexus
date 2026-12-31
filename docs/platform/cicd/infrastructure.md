# 管理数据库、缓存和 Nacos

[方案入口](requirements.md) · [启动顺序](deployment.md) · [迁移与回退](backup-recovery.md)

## 服务与数据归属

| 基础服务 | 首期选择 | 验证方式 |
| --- | --- | --- |
| PostgreSQL 16 | 一个业务实例，nexus_iam、nexus_file 两库，分别分配迁移和运行身份。监测另用独立实例 | 各身份只访问授权库，测试事务、索引和迁移历史 |
| Redis 7 | 仅内网，专用身份与持久配置。缓存 BFF 上下文、票据和刷新租约 | 受限读写探测、续期和退出。缓存丢失允许重新登录，不能恢复已撤销会话 |
| Nacos 3.2.4 | [单机模式](https://www.nacos.io/en/docs/v3.2/manual/admin/deployment/deployment-standalone/)，内置 Derby，持久卷，鉴权、内网 HTTPS 和隧道管理 | 用各服务身份读回自己的 JSON，验证不能越权写或跨环境读取 |
| File 磁盘 | File API 和 Worker 挂载同一持久目录，`File__DiskRoot` 一致，临时盘独立计量 | 进程重建后续传、下载历史版本及清理任务通过 |

File 写入依赖 PostgreSQL 会话锁，使用直连或会话级连接池，按副本总并发预留管理连接。Worker 按任务组、租约和数据库时钟协调，首期无需 RabbitMQ。设置 `File__Worker__Groups` 时列全在用组，未列组会被禁用。上传保留参数需在 API 与 Worker 一致。见[Worker 说明](../../../aspnet-core/services/src/Nexus.File.Worker/README.md)。

## 一次性迁移

复用[DbMigrator](../../../aspnet-core/services/src/Nexus.DbMigrator/README.md)。迁移容器不依赖 Nacos，按命令单独注入连接与凭据。一个环境只允许一个执行者，同时持有发布锁并核对服务器地址、数据库名称和迁移历史。

| 目标 | 入口 | 注意事项 |
| --- | --- | --- |
| IAM | `dotnet Nexus.DbMigrator.dll`，无参数 | 注入 ConnectionStrings__Default。首次另需 AdminPassword、IAM__Home、File__Home 和两个独立 Secret。EF 迁移和种子分别提交 |
| IAM 存量库 | `dotnet Nexus.DbMigrator.dll iam-schema` | 只注入 ConnectionStrings__Default，不执行种子写入 |
| File | `dotnet Nexus.DbMigrator.dll file` | 注入 ConnectionStrings__File。首次创建默认磁盘实例。升级前停止 API 和 Worker 写入 |
| 离线管理员恢复 | 独立受限流程 | recover-admin 只用于管理员身份恢复，禁止由日常部署调用 |

首发先 IAM 后 File。升级仅执行有待迁移的目标。迁移成功后逐库核对历史、必要种子和业务探测。失败需读回实际状态，IAM 初始化失败也可能已更新表结构。现有程序不会判断兼容性或自动降级，按[迁移保护策略](backup-recovery.md)决定放行。

## 六份服务配置

[现有提供程序](../../../aspnet-core/framework/src/Nexus.Configuration.Nacos/README.md)在启动时读取快照。Cloud Dev 使用独立 Namespace ID 和 NEXUS Group，同服务副本共享 Data ID。各文档使用嵌套 UTF-8 JSON，拒绝重名、展开后冲突和 Nacos 引导节。

| 服务 | 建议 Data ID | 当前接入 |
| --- | --- | --- |
| IAM API | iam-api.json | 已有启动读取，云端启用 |
| File API | file-api.json | 已有启动读取，云端启用 |
| File Worker | file-worker.json | 已有启动读取，云端启用 |
| AuthServer | auth-server.json | 已在 ABP 装配前读取启动快照 |
| IAM Gateway | iam-gateway.json | 共用网关工程，已在读取 Site、Home 和 API 前接入 |
| File Gateway | file-gateway.json | 同一工程，Site 与 Data ID 由本地引导区分 |

部署层持有 Site、环境、webroot、Nacos 地址、Namespace、Data ID、鉴权、超时、站点身份、证书、数据库及缓存凭据。容器间必须使用受信任 HTTPS，普通 Docker 服务名不属于回环测试例外。运行身份只读，发布身份按环境隔离。浏览器不得取得 Nacos 文档或凭据。

## 让 Git 基线和临时配置共存

1. 分别保存上次已发布的基线摘要、当前 Nacos 实际快照和本次 Git 候选。敏感键在提交和发布两端拦截，禁止短键和带前缀的别名绕过检查。相同键按命令行、环境变量、Nacos、本地文件、默认值依次取值。
2. 没有线上漂移时校验候选并发布。仅控制台变更时保留临时值和到期说明，记录生效版本。两侧同时变化时生成脱敏差异，冲突暂停，由维护者合并回基线或明确撤销临时值。写前复核版本，写后读回摘要，发生竞态即停止。
3. 启动快照默认总超时 10 秒。鉴权、读取或格式失败阻止新实例启动，不自动切换到未审批配置。已有实例继续使用旧快照。发布后有序重启受影响服务，逐副本核对生效版本。控制台临时修改也要经过受控重启。
4. 回退需还原匹配的配置内容和密钥引用，再重启核验。缩短审计或文件保留期可能导致不可逆删除，纳入高风险变更。首期不实现热更新或动态服务发现。
