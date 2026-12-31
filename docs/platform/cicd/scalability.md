# 从已购双机扩展到多节点

[方案入口](requirements.md) · [演进图](../../excalidraw/cicd-evolution.excalidraw) · [容量和费用](cost.md)

先让每种服务能独立发布和观察，再验证同一服务有多个实例时的正确性。将应用和数据库分机只能证明跨机通信，真正的应用水平扩展还要把同一服务的流量分配到多台应用机。

## 按瓶颈扩展

| 拓扑 | 服务布置 | 通过条件 |
| --- | --- | --- |
| 2 台，首期 | A 运行中间件和监测，B 运行 Nginx、六个业务进程和本地文件。每个服务常态单副本 | 私网 TLS、延迟、连接池、追踪及重启验证通过。应用多副本先在资源充足的隔离环境验证 |
| 3 台，A 内存或 I/O 持续不足 | 评估把业务 PostgreSQL、Redis 和 Nacos 迁到 C，A 保留完整监测与专用元数据库，B 不变 | 先验证 C 的内存、磁盘与数据库负载，再停写迁移并验证回切。这条路径仍只有一台应用机 |
| 3 台，B 持续过载或需要跨机演练 | C 作为第二应用机，先扩网关及满足条件的 API，入口暂留 B。A 不变 | 请求跨节点、失去一个业务副本后其余实例接管。入口和基础设施仍有单点 |
| 专用节点 | 按任务积压拆 Worker，按监测压力迁出 SigNoz，按 AI 工程成熟度增加 Node.js 或隔离计算节点 | 对应契约、故障边界和资源预算独立验收，禁止通过共享业务表跨模块访问 |

第三台 C 的两种用法按负载择一。若使用 CVM，先确认[云联网路径与费用](cost.md)，再用同一份版本清单调整服务位置。只为验证横向扩展时，可在隔离环境短期增加应用节点，演练后撤回路由与凭据。单机拓扑继续用于本地验证。

## 哪些服务可以增加副本

| 服务 | 前置条件与现有证据 |
| --- | --- |
| WebGateway | 同站点共享 Redis、Data Protection 密钥环、客户端身份和一致静态版本。不同站点保持隔离。[双网关验证](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileSsoTests.cs)已有同环境副本测试。还需真实跨机器无粘性验证 |
| AuthServer | 统一 Issuer、签名和加密证书、本服务共享密钥环及会话库。[登录限流](../../../aspnet-core/services/src/Nexus.AuthServer/Authentication/LoginLimits.cs)目前按进程计数。先验证真实来源 IP 并建立全局限流，再扩容 |
| IAM API | [审计清理](../../../aspnet-core/services/src/Nexus.Iam.HttpApi.Host/Program.cs)在每个实例启动和定期运行。统一保留期并验证单执行者或并发幂等性 |
| File API | 所有副本使用相同 File 库、存储映射和共享数据。可选预览的票据在签发实例内存中，回源必须直达该实例 |
| File Worker | [任务测试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Tasks/WorkerTests.cs)覆盖租约，[恢复测试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Tasks/RecoveryTests.cs)覆盖进程退出与接管。限制全体实例总并发及数据库连接，不能假定任务永不重试 |
| DbMigrator | 始终一个执行者，不跟随业务副本数扩展。数据库、Redis、Nacos、监测暂为单节点，分别制定高可用评审 |

## File 跨机器前的硬条件

首期本地磁盘只允许 API 和 Worker 调度到同一台有数据的主机。不同主机上同名目录不共享文件。在三节点模式下，未完成下列切换时仍固定这两类进程在原节点。

1. 另行选购云厂商存储，按[存储适配器](../../../aspnet-core/modules/file/src/Nexus.File.Storage/README.md)核验条件写、Range、分片复制、终止和盘点。若厂商不兼容现有 S3 接口，先通过独立适配器评审。
2. 配置统一位置别名、私有桶、权限和共享 StorageKey。创建新实例、测试后切换新增写入，原磁盘进入排空。默认切换不会搬迁历史文件。旧会话仍绑定原实例。
3. 保持原节点处理旧数据，另立受控搬迁任务，逐版本校验引用、大小和摘要，排空在途上传并保留原始对象。全部活动、历史和待清理对象都可由目标节点访问后再解除调度限制。禁止原地更改已有位置别名。
4. 两节点交替接收分片，异机合并，终止 Worker 后接管，客户端重试完成。验证只发布一次版本、跨机下载一致，旧版本可读。测试环境必须隔离，不使用真实用户对象。

## 流量与编排

首期按[Compose 单机方式](https://docs.docker.com/compose/how-tos/production/)逐主机执行。部署清单生成私网 DNS、[Nginx 上游组](https://nginx.org/en/docs/http/ngx_http_upstream_module.html)及站点路由。每个站点独立分组，默认轮询。[BFF](../../../aspnet-core/framework/src/Nexus.Bff/Endpoints/BffEndpoints.cs)仍只连接一个稳定 HTTPS API 地址。跨服务客户端证书需要透传时使用内网四层代理和独立就绪探测。Nacos 仅提供配置。

开源 Nginx 依据请求失败执行[被动健康检查](https://docs.nginx.com/nginx/admin-guide/load-balancer/http-health-check/)。多副本通过 `max_fails` 与 `fail_timeout` 暂时避开异常实例。单一上游没有备用目标，不能依赖这两个参数切换。发布工具负责主动就绪探测、摘除和恢复，按[入口更新流程](deployment.md)刷新路由。所有副本不可用时返回维护响应并告警。

滚动更新只用于新旧版本可共存的组合。先增加就绪副本，再摘除待更新实例，排空连接后替换并核验，失败从流量池移除，保留健康实例。禁止自动重放可能产生副作用的写请求。File 持久化升级继续按停写规则执行。

当多机频繁增减实例、逐机维护路由或故障重调度成本明显时评审 [K3s 资源条件](https://docs.k3s.io/installation/requirements)。先将无状态服务映射到 Deployment、Service、就绪探针与受限 Secret，迁移映射为单次 Job。保留外部 Nacos 和现有制品摘要。先用隔离流量验证，再逐服务切换并保留 Compose 回退路径。有状态卷、节点仲裁、自动扩缩容指标和入口冗余分别验收。Controller 不可用时的恢复能力需要另测。

未来 AI API、Worker、数据库迁移和两个前端按独立组件接入。真实 IAM、File 授权和模型调用契约先通过集成验证。动态执行只能进入隔离 Sandbox，禁止把计算进程与普通业务容器共享执行权限。
