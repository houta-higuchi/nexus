# 独立运行 SigNoz 开发测试栈

**技术验收通过。** 18 张工单共 69 项均通过。A08 验证了无许可证自托管社区模式与独立 PostgreSQL，生产授权仍待确认。详见[验收更正记录](../../docs/framework/observability/changes/0006-acceptance.md)。

[应用接入与排障](../../docs/framework/observability/deployment.md) · [验收与限制](../../docs/framework/observability/changes/0005-review.md)

适用于单机开发和隔离验收。只向宿主的 `127.0.0.1` 发布 UI、OTLP gRPC 和 HTTP。**本配置的 OTLP 使用明文，未做写入身份验证。** 请在可信单用户主机运行，禁止对生产或共享网络转发端口。每套环境使用独立项目名、凭据目录和卷。平台不依赖 IAM、业务宿主、外部账号或云端服务。

[原始部署定义](https://github.com/SigNoz/signoz/tree/v0.128.0/deploy/docker)对应 SigNoz v0.128.0、Collector v0.144.5 和 ClickHouse 25.5.6。该目录使用 [ClickHouse Keeper](https://clickhouse.com/docs/guides/sre/keeper/clickhouse-keeper) 协调单副本 ClickHouse，复用同一镜像。PostgreSQL 16 Alpine 固定到镜像摘要，仅保存工作区元数据，初始化独立数据库和非超级用户 `signoz`。

## 受保护的写入入口

生产模拟请使用[独立部署、服务证书、双 Collector 扩缩容及回退指南](ingestion.md)。该组合不启动本页的开发用明文 Collector。

## 版本与授权边界

[官方社区自托管说明](https://signoz.io/docs/install/docker/)以未配置许可证区分社区运行模式，[自托管关系数据库说明](https://signoz.io/docs/manage/administrator-guide/configuration/relational-database/)列出了 PostgreSQL 的配置方法。本次开发验证使用官方 Compose 所指的 `signoz/signoz:v0.128.0`，未配置商业许可证、试用密钥或云端账号，启动日志实际标识 `variant=enterprise`。

这个版本的[社区构建](https://github.com/SigNoz/signoz/blob/v0.128.0/cmd/community/metastore.go)只注册了 [SQLite](https://github.com/SigNoz/signoz/blob/v0.128.0/pkg/signoz/provider.go#L104-L114)。[企业构建](https://github.com/SigNoz/signoz/blob/v0.128.0/cmd/enterprise/metastore.go)才注册 PostgreSQL。[仓库许可声明](https://github.com/SigNoz/signoz/blob/v0.128.0/LICENSE)将这部分实现列入[企业许可条款](https://github.com/SigNoz/signoz/blob/v0.128.0/ee/LICENSE)，其中区分了开发测试和生产用途。**当前只验证无许可证运行的开发测试场景。** 若要求纯社区构建，v0.128.0 无法同时满足 PostgreSQL 约束。生产上线前需向 SigNoz 核实对应发行物及 PostgreSQL 的授权，不能根据测试通过认定可免费生产使用。

## 首次启动

在此目录执行。需要 Docker Compose v2、OpenSSL、curl、tar 和 Python 3.9+，Docker 主机架构为 amd64 或 arm64。先检查 Docker 虚拟磁盘可用量，并为镜像解压、遥测及日志增长留出空间。

```sh
sh prepare.sh
docker compose -p nexus-monitor --env-file .local/env up -d
docker compose -p nexus-monitor --env-file .local/env ps -a
```

准备脚本创建权限受限的 `.local/`，随机生成数据库密码和令牌密钥，并校验官方 histogram-quantile v0.0.1 下载包。请保管整个目录，切勿提交、分享 `env` 或打印带密钥的 Compose 展开结果。已有目录不会覆盖。迁移容器完成后应正常退出，其余服务继续运行。若端口冲突，启动前通过环境变量 `SIGNOZ_PORT`、`GRPC_PORT`、`HTTP_PORT` 改写宿主端口。

1. 在本机访问 <http://127.0.0.1:8080>，立即注册首位管理员。通过工作区用户管理邀请其他成员，逐人授予内置 Admin 角色，在独立浏览器会话中使用邀请链接设置各自的密码。无需共享凭据。
2. 在新工作区执行 `python3 retention.py 8080`，输入管理员邮箱和密码。脚本将指标、日志、追踪设为 90、14、7 天，等待设置生效并通过平台 API 回读。缩短保留期会清除超过期限的数据，在已有工作区执行前应先确认数据保留要求。
3. 应用端只配置标准 OTLP 根地址。gRPC 使用 `http://127.0.0.1:4317`，HTTP 使用 `http://127.0.0.1:4318`。UI 的 8080 端口仅用于管理和回查。

离线环境应先预载 `docker compose --env-file .local/env config --images` 所列镜像。也可以直接从 [Compose 定义](compose.yaml) 获取镜像清单。将 [histogram-quantile_linux_<架构>.tar.gz](https://github.com/SigNoz/signoz/releases/tag/histogram-quantile%2Fv0.0.1) 预置在单独目录，设置 `SIGNOZ_ARCHIVES` 为该目录绝对路径后执行准备脚本。容器运行期间无需下载组件。

## 重启与排查

```sh
docker compose -p nexus-monitor --env-file .local/env down
docker compose -p nexus-monitor --env-file .local/env up -d
docker compose -p nexus-monitor --env-file .local/env logs --tail 30 migrate collector
```

使用相同项目名与密钥，保留 PostgreSQL、ClickHouse 和 Keeper 命名卷。不要加 `-v`。升级前连同密钥备份三组数据，回退时恢复匹配的镜像和数据快照。首次启动较慢时先查 Keeper 和 ClickHouse 健康状态，再看迁移是否成功及虚拟盘剩余空间。写入成功却查不到时核对时钟、查询窗口、服务名和 Collector 的导出错误。日志可能包含运行信息，分享前请脱敏。

## 自动验证与复用

[R09 后端切换和回退](switch.md)介绍如何固定发布清单、将 OTLP 路由切到隔离的 Tempo、Loki、Prometheus 并恢复原平台。

```sh
python3 -m unittest test_compose
python3 -m unittest test_platform
```

第一条为 Build Verification。第二条为 Integration Test，创建随机 Compose 项目、临时密钥、独立端口和卷，验证匿名查询被拒、两个管理员同时登录、分别创建面板与禁用通知的测试规则、按服务回查三类信号。移除并重建容器后，重新登录、交叉读取面板与规则并核对实际保留期。结束时只清理本次测试项目和临时凭据。

若虚拟盘受限，执行 `SIGNOZ_MOUNT_COLLECTOR=1 python3 -m unittest test_platform`。此模式使用 [同版本官方 Collector 二进制包](https://github.com/SigNoz/signoz-otel-collector/releases/tag/v0.144.5)，校验摘要后从宿主只读挂载到现有 ClickHouse 镜像的 Linux 环境。离线时将 `signoz-otel-collector_linux_<架构>.tar.gz` 同样放入 `SIGNOZ_ARCHIVES`。这种运行方式无法验证 Collector 镜像本身。

本次实测使用 4 vCPU、9.7 GiB Docker Desktop 虚拟机。已有镜像和宿主挂载下，首次 ClickHouse 迁移约 6 分钟，初次 PostgreSQL 建表约 90 秒。虚拟盘总量只有约 8 GiB，已有其他服务和镜像，宿主也有明显内存压力。时间仅作本机参考。重型工单宜串行运行，每个隔离项目都要重新迁移、初始化账号和设置保留期。可在一次测试中共享同一项目并用新服务名、追踪 ID 和不重叠时间窗隔离各轮流量。准备脚本只复用归档，不共享凭据或存储。若强制中断，先按测试输出的随机项目名确认容器及卷归属，再仅清理该项目。

其他平台验收可在此目录导入 [signoz.py](signoz.py)。`with isolated_stack() as stack` 启动空工作区，`stack.grpc` 和 `stack.http` 返回 OTLP 地址，`stack.send("logs", payload)` 接受 OTLP JSON。`stack.api.register(email, password)` 注册首位管理员，`stack.api.login(email, password)` 返回当前账号的查询客户端。用 `wait_for(description, check, timeout)` 限时轮询 `client.query(start_ms, spec, end_ms)`，查询参数使用 SigNoz v5 builder 语义。默认每 2 秒轮询一次，等待上限 120 秒，单次 HTTP 超时 10 秒。重建后端口可能改变，需重新取得客户端和地址。见[两类服务的可执行示例](test_platform.py)和[验收标准](../../docs/framework/observability/acceptance.md)。

在独立的合成负载工作区，Agent、IAM 和后端切换用 `client.service_rows` 回查首次写入。每次先在同一时间窗内查询最多一条对应信号，空结果交给原有轮询。已有数据才按 `service.name` 过滤，避免在空工作区使用尚未建立的字段。切换后的隔离反向检查仍直接使用原条件。

## 服务性能和运行时面板

执行 `python3 service_dashboards.py 8080` 导入总览、服务性能、依赖拓扑、运行时和后台任务视图。详见[慢请求定位、指标口径与集成验证](service-dashboards.md)。

## 数据库、缓存与 AI 面板

执行 `python3 dependency_dashboards.py 8080` 导入或复用三个仪表盘。详见[指标来源、模型计价与集成验证](dependency-dashboards.md)。

## 告警与监测基础设施

在隔离测试渠道导入八条告警和基础设施面板，详见[阈值调整、启用、排障与自动验证](alerts.md)。
