# 受保护的 OTLP 写入、扩缩容与回退

适用于独占 Docker 主机上的生产模拟与上线前验证。请先核实[发行物与授权](README.md#版本与授权边界)，当前测试不构成生产授权或高可用证明。按环境分别部署整套平台。生产与测试不共用网络、入口 DNS、CA、服务证书、数据库、卷、账号或密钥。仅受控运维人员拥有 Docker 和主机权限，业务容器不得加入存储网络。

## 从单机开始

1. 由密钥服务提供仅 Collector 可读的目录 `INGEST_TLS`，含 `server.pem`（证书链，serverAuth，SAN 包含入口 DNS）、`server.key`（受限私钥）及 `clients.pem`（仅信任生产写入专用 CA）。CA 私钥保持离线。为每个获准写入的服务签发单独的短期 clientAuth 证书，禁止使用通用根或测试根。服务证书持有者拥有该环境的写权限，`service.name` 是应用自报字段，不提供服务之间的授权隔离。
2. 在本目录启动全新项目。用实际的私网 IP 替换示例回环地址后，仅向获准的应用网络放行 TCP 4317 和 4318。管理页面只在本机 8080 发布，远程管理使用受控隧道。禁止直接启动开发用 `compose.yaml` 或将其叠加到本组合。它会发布匿名写入端口。

```sh
sh prepare.sh .local-prod
export INGEST_TLS=/run/nexus/otlp/server
export INGEST_BIND=127.0.0.1
monitor() {
  docker compose -p nexus-monitor-prod --env-file .local-prod/env \
    -f platform.yaml -f ingestion.yaml "$@"
}
monitor config --quiet
monitor up -d
monitor ps -a
```

[平台定义](platform.yaml)复用单机版的 PostgreSQL、Keeper、ClickHouse、迁移及 Core。内部存储依赖专属 Docker 网络隔离，ClickHouse 内网接口没有额外认证。不要允许其他工作负载访问该网络或映射存储端口，多主机部署前需另配节点间认证与加密。按照[首次启动](README.md#首次启动)立即注册首位管理员、初始化保留期。保管 `.local-prod` 和卷快照，不要打印含密钥的完整配置。

[入口](ingestion.yaml)通过 [HAProxy](edge.cfg) 在 TCP 层按新连接轮询，Docker DNS 自动发现最多两个采集实例。TLS 直达每个 [Collector](secure.yaml)，HTTP 和 gRPC 都强制双向 TLS 1.2 及以上。写入有效证书仍须匹配 `deployment.environment.name=Production` 和 Nexus 服务名规则，缺失和不符的资源会被丢弃。HTTP 成功响应不保证数据可见。客户端由 [Framework](../framework/src/Nexus.Observability/README.md) 先校验模板、名称和值域，采集端在批处理、生成派生指标及写入元数据前，再筛选三类资源、Span、日志与指标点允许的属性，移除 Span 事件和状态消息，仅保留已登记日志模板。新增遥测须同步两端规则。日志资源中的 `nexus.collector.id` 由接收端写入，可按实例核对分流，不加到业务指标标签中。

## 应用侧身份

能直接提供客户端证书的 OTLP 客户端使用统一 DNS 地址，HTTP 根地址为 `https://otlp.prod.internal:4318`，gRPC 使用 4317。校验服务端 CA 和 DNS 名。当前 .NET 宿主可运行[本地代理](client.cfg)，每个服务单独使用一个隔离网络命名空间。由密钥服务提供 `servers.pem`（服务端 CA）和 `client.pem`（该服务的证书链及私钥），只允许代理运行用户读取。示例中的应用容器名、DNS 和挂载路径应替换为环境实际值。

```sh
docker run -d --name nexus-api-otlp --restart unless-stopped \
  --network container:nexus-api \
  -e OTLP_HOST=otlp.prod.internal \
  -v "$PWD/client.cfg:/usr/local/etc/haproxy/haproxy.cfg:ro" \
  -v /run/nexus/otlp/api:/etc/tls:ro \
  haproxy:3.2-alpine@sha256:b0277d2d1dd31051fc74fe5f81b3ed1c9df10046b43a5ec3cf7eb3ce1e7a7d62
```

宿主环境设为 `Production`，配置 `Nexus__Observability__Otlp__Protocol=HttpProtobuf` 和 `Nexus__Observability__Otlp__Endpoint=http://127.0.0.1:14318`。gRPC 对应 `Grpc` 和 `http://127.0.0.1:14317`。回环段仅限该应用与代理，禁止 host 网络、端口转发或共享命名空间给其他服务。容器重建时同步重建代理，避免绑定旧命名空间。轮换 CA 时先部署新旧信任链，再替换服务证书并重建对应代理与 Collector，确认写入后撤销旧信任。私钥泄露时立即隔离来源，停止旧连接并更换受影响的信任材料。

## 扩至双实例及回退

先核对 ClickHouse 写入延迟、CPU、磁盘、Collector 队列和导出失败。若瓶颈在采集端，执行以下命令。命令复用上文定义的 `monitor`。

```sh
monitor up -d --no-recreate --scale secure-collector=2
monitor exec -T edge wget -qO- 'http://127.0.0.1:8404/status;csv'
monitor logs --tail 30 secure-collector
```

确认 `grpc` 和 `http` 各有两个 UP 节点。单条长连接不会拆分，需新连接或分批重连后按日志中的采集实例核对。用同一时间窗内的已知负载逐笔核对日志、追踪和指标增量。三条采集写入路径的导出超时为 60 秒。存储压力仍可能造成超时，写入确认丢失后重试可能产生物理重行。按 TraceId、SpanId、时间和完整指标序列排查，不能将 OTLP 当作恰好一次投递。

缩容前在维护窗口暂停发送，等待在途批次写完，确认队列清空。执行 `monitor up -d --no-recreate --scale secure-collector=1`，核对单个健康实例，用原 DNS、协议和凭据发送新样本并回查。失败时恢复双实例，检查证书、时钟、DNS 和存储。变更配置时去掉 `--no-recreate` 并明确目标副本数。回退配置使用上一版已验证的受保护配置和匹配证书，保留原卷和原项目，不切回明文入口。

## 存储与 Core 的独立演进

- 单机磁盘或写吞吐不足时先备份并试恢复。在隔离演练中按容量扩 ClickHouse **分片**，使用一致的集群定义、分片键和分布式表，把写入分给不同数据子集。新增分片不会自动重排历史数据。保持应用 OTLP 地址，另行制定迁移与校验计划。
- **副本**复制同一分片，用于故障切换和分担读取。跨故障域部署，配套 Keeper 仲裁。核对复制积压和故障恢复，再做切换。先冻结写入边界，校验各分片总量、保留期和重复率。异常时停止切换，保留新增数据，核对增量并恢复旧路由和匹配快照。未对账前禁止删除新卷。
- 当前入口、Core、Keeper、PostgreSQL 和存储仍有单点。共享元数据库不能证明 Core 多副本可用。上线前另验会话一致性、任务调度唯一性与告警去重。此处不交付存储集群或 Core 多副本。

## 验证

在本目录使用与[单机验收](README.md#自动验证与复用)相同的依赖，另需 OpenSSL 3 和固定摘要的 HAProxy 镜像。

```sh
python3 -m unittest test_ingestion.Ingestion.test_exposure test_ingestion.Ingestion.test_client_loopback
python3 -m unittest test_ingestion.Ingestion.test_secure_ingestion
```

静态检查核对组合端口、外部凭据及代理回环绑定。集成测试先启动一次性开发平台，另建独立入口项目，仅在测试时复用该平台的内部网络。测试覆盖文件让代理和采集器使用临时证书创建者的 UID 和 GID，分别只读挂载客户端和服务端目录，保留私钥的 0600 权限。

使用临时 CA 和随机证书校验两种协议的握手，使用 OTLP/HTTP 写入三类真实样本，通过 SigNoz v5 回查。双实例发送 8 组，缩容后发送 2 组，每组混入同量非生产数据及未登记的日志正文。首条日志从应用侧代理发送。日志和追踪先按本轮首个 TraceId 等待写入，再按服务核对全部记录，避免在空工作区中过早使用尚未建立的字段。逐条核对原始 TraceId 和 Delta 点，检查标记属性未入库。测试退出时清理自身项目。磁盘受限模式同样支持 `SIGNOZ_MOUNT_COLLECTOR=1`。

## 两种入口的二次过滤

开发和生产的 OTLP 管道都先按模板过滤日志正文、操作名和指标名，再处理资源、作用域、标签值和故障信息。只接受登记的路由模板和 SQL 词法子集，去除事件、状态消息和作用域扩展。新增埋点、路由或任务时同时更新应用策略、[开发配置](collector.yaml)和[生产配置](secure.yaml)，再运行 `python3 -m unittest test_compose test_ingestion`。服务名和异常类型等仅校验格式的字段仍需调用方遵守命名约定，不能用于传递业务数据。
