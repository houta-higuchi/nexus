# 0004 统一监测中心与 .NET Framework 接入实施

## 变更背景

网关与 IAM API 的本地请求日志难以直接解释跨服务耗时。依据已确认的[需求](../requirements.md)、[技术设计](../design.md)和[开发规格](../../../../.scratch/framework-observability/spec.md)，本次实施统一遥测采集、独立监测部署和后端切换验证。

## 变更内容

按[工单发布记录](0003-tickets.md)中的 18 张工单实施，覆盖 48 条用户故事和 69 项验收条件。01、02 可独立开始，其余工单在直接前置项全部完成后开始。逐单记录验证证据，由 18 汇总[验收标准](../acceptance.md) A01～A10 和 R09 的执行结果。

| 工单 | 直接前置工单 |
|---|---|
| [01 SigNoz 社区版独立部署](../../../../.scratch/framework-observability/issues/01-signoz.md) | 无 |
| [02 Nexus.Observability 首次接入](../../../../.scratch/framework-observability/issues/02-otlp.md) | 无 |
| [03 采集端安全与横向扩容](../../../../.scratch/framework-observability/issues/03-ingestion.md) | 01 |
| [04 跨服务分布式追踪](../../../../.scratch/framework-observability/issues/04-http-tracing.md) | 02 |
| [05 结构化日志与异常关联](../../../../.scratch/framework-observability/issues/05-logs.md) | 02 |
| [06 HTTP 性能指标与 P99](../../../../.scratch/framework-observability/issues/06-http-metrics.md) | 02 |
| [07 ABP 应用服务追踪](../../../../.scratch/framework-observability/issues/07-application.md) | 02 |
| [08 PostgreSQL 性能监测](../../../../.scratch/framework-observability/issues/08-postgresql.md) | 02 |
| [09 Redis 性能监测](../../../../.scratch/framework-observability/issues/09-redis.md) | 02 |
| [10 后台任务与 .NET Runtime 监测](../../../../.scratch/framework-observability/issues/10-workers-runtime.md) | 02 |
| [11 遥测故障降级与自监测](../../../../.scratch/framework-observability/issues/11-resilience.md) | 02 |
| [12 AI Agent 模拟执行与监测](../../../../.scratch/framework-observability/issues/12-agent.md) | 01、02、04 |
| [13 IAM 全链路集成验收](../../../../.scratch/framework-observability/issues/13-iam.md) | 01、04、05、07、08、09 |
| [14 服务性能与运行时仪表盘](../../../../.scratch/framework-observability/issues/14-service-dashboards.md) | 01、04、06、10 |
| [15 数据库、缓存及 AI 仪表盘](../../../../.scratch/framework-observability/issues/15-dependency-dashboards.md) | 08、09、12 |
| [16 告警与监测基础设施视图](../../../../.scratch/framework-observability/issues/16-alerts.md) | 01、06、08、09、10、11 |
| [17 Grafana 后端替换与回退验证](../../../../.scratch/framework-observability/issues/17-grafana.md) | 06、12、13 |
| [18 全量集成、性能与交付验收](../../../../.scratch/framework-observability/issues/18-acceptance.md) | 03、14、15、16、17 |

## 变更范围

- Framework 统一注册 OpenTelemetry，提供配置、脱敏和 OTLP 导出。覆盖普通 Web 宿主、IAM 与 File 网关、AuthServer、IAM API、应用服务、数据库、缓存和周期任务，支持独立 Worker 和控制台按需接入。
- 独立部署 SigNoz 社区版，验证多管理员、持久化、保留期、写入鉴权和双 Collector 扩缩容。交付九类视图、告警模板、接入示例与运维指南。
- 在隔离环境验证真实 IAM 登录链路、合成 Agent、故障恢复与性能。以同一份发布物切换至 Grafana 测试环境并回退，分别回查追踪、日志和指标。

## 不涉及范围

不改变业务 API、登录、授权、会话、审计关联与持久化、事务或业务库结构。不建设前端监测、Python 服务、真实模型调用、RabbitMQ 追踪、持续性能分析、自研界面或消息中心。不接入商业功能、统一登录或团队权限隔离。不部署 Kubernetes、生产多副本 Core 或第二套生产平台，不迁移历史数据、账号与平台资产，不向真实对象发送测试通知。

## 影响分析

Framework 引入 OpenTelemetry 依赖，业务模块仅使用原生诊断接口，禁止反向依赖。平台专属处理、查询和映射保留在部署与测试侧。运维侧增加 Collector、ClickHouse、独立 PostgreSQL 元数据库和账号，需隔离环境、外部注入凭据并管理存储容量。

远程导出默认关闭。启用时须在应用出口过滤敏感内容，限制指标维度，并限制队列、重试及关闭等待。验证采样不改变全量统计、导出故障不影响业务及审计。固定负载下正常导出相对关闭的吞吐下降目标不超过 5%，P95 增幅目标不超过 10%。

工单 10 在 Framework 内由 Nexus.BackgroundWorkers 引用 Nexus.Observability，复用宿主执行上下文和导出白名单，避免同进程多个宿主的任务串流。独立 Worker 无需注册监测即可运行，IAM 业务模块不新增依赖。后台任务测试引用 Nexus.Integration.TestBase 接收真实 OTLP 请求。

## 最终实施结果

2026-12-24，实施基线 `b2d1eb8`。接入方式、开关、部署、告警、容量和回退见[运行指南](../deployment.md)。以下为[规格](../../../../.scratch/framework-observability/spec.md)中 48 条故事的验收索引。末列工单编号对应上表链接，详见各工单的 Comments，其中记录各次测试的样本、时间窗与限制。联合执行结果见[18](../../../../.scratch/framework-observability/issues/18-acceptance.md)。

| 验收 | 用户故事 | 实际覆盖 | 工单 |
|---|---|---|---|
| A01 | 17～20、29、46 | 49 项目解决方案、Release 发布、Compose、项目依赖与平台边界 | 01、02、03、17、18 |
| A02 | 17～22 | 普通与特殊 Web、原生诊断源、独立 Worker、配置优先级和默认关闭 | 02、04、10 |
| A03 | 2、5～9、18、27、45 | 登录、双向 TLS、YARP、两次会话校验、应用服务、SQL、伪造头与拒绝审计 | 04、05、07、13 |
| A04 | 9～12、14～16 | PostgreSQL、Redis、超时和失败分类、任务事务与取消、登出 204 和通知 503 | 04～10、13 |
| A05 | 1、3～4、13～14、23～26 | 两副本全采样与零采样各 1000 个请求，500 ms 内 980 个，合并 P99 估计 750 ms。分站点、路由、结果与运行时查询 | 06、10、14 |
| A06 | 8、10～11、16、26～28 | 应用出口原始报文与平台样本均检查敏感标记。异常保留安全堆栈，按关联 ID 查询审计 | 02～05、08～09、12～13、15、17 |
| A07 | 22、35～37 | 不可达、悬停、拒绝、容量与退出时限，固定 HTTP 负载四阶段对照，失败后业务与审计可用 | 11、18 |
| A08 | 29～31、33～34 | 两账号同工作区、保留卷重建、拒绝匿名、入口证书与环境隔离。双 Collector 各接收 4 组，缩容后再收 2 组 | 01、03、18 |
| A09 | 1～5、12～13、30、32、36、38 | 九类视图、八项规则、隔离通知触发与恢复、样本与重复抑制。指标、日志、追踪保留期回读 90、14、7 天 | 01、11、14～16、18 |
| A10 | 39～45 | GenAI v0.1.0 合成负载，3 轮、4 次模型尝试含 1 次重试、2 个并行工具，输入 360 含缓存读 60、输出 90、未知 1 次，另验子执行、超限、取消与用量估算 | 12、15、17 |
| R09 | 20、39～40、45～48 | 同一发布物的 SigNoz、Tempo/Loki/Prometheus 与 SigNoz 回退，按相同负载分窗查询、核对源码及文件摘要 | 17、18 |

### 实施差异和限制

- [SigNoz v0.128.0 官方镜像](../../../../aspnet-core/observability/README.md#版本与授权边界)在无许可证配置下实际报告 `enterprise`。纯社区构建不提供该版 PostgreSQL 元数据驱动。已验证独立 PostgreSQL 的开发测试行为，**纯社区构建与独立 PostgreSQL 同时使用仍受阻**。生产授权需另行核实。
- Docker 虚拟磁盘约 8 GiB。分段复用隔离平台、临时凭据与独立查询窗口。只读挂载校验后的 Collector v0.144.5 官方二进制，未验证默认 Collector 镜像。ClickHouse 与 Keeper 25.5.6，元数据库 PostgreSQL 16 Alpine。Grafana 技术栈验证 Tempo 2.8.1、Loki 3.5.1、Prometheus 3.4.1 查询接口，未部署 Grafana UI。
- 初次合成 Agent 验证时 Collector 写入超时重试，平台出现 48 行对应 16 个 SpanId。重放后 16 行均唯一。保留重试风险，查询按定义去重。双实例负载逐条核对原始结果，未推断任意故障下都能恰好一次投递。
- 生产模拟写入使用 HTTP 实测三信号，gRPC 验证双向 TLS 与 h2 协商，应用出口另有 gRPC 测试。未实施生产部署、存储集群、Core 高可用或历史资产迁移。

### 联合验证

- Build Verification、Static Analysis　macOS x64、.NET SDK 10.0.107、OpenTelemetry 1.22.0。49 个项目还原和 Release 构建通过。发布网关、认证中心、IAM API、迁移控制台和合成 Agent，核对独立 Compose 和部署配置。架构测试 149/149。部署与指标静态及单元检查 6/6。逐项核对故事映射、示例配置、相对链接与差异空白。
- Unit Test、Integration Test　开启浏览器运行 21 个测试工程。全量首跑 498 通过、1 失败、0 跳过。A07 的进程堆快照受到并行宿主释放影响，改为独占集合，重建该测试工程并复验 18/18。按各工程最后一次结果合计 499/499，IAM 集成 118/118 含 15 项浏览器测试。各次执行范围与时间见[联合验收记录](../../../../.scratch/framework-observability/issues/18-acceptance.md)。
- Integration Test　复查两组 Collector 样本、九类视图共 28 张表、告警规则与保留期，重跑集成版三轮切换。第二轮首次转发收到 HTTP 422，原因未确定。同一发布物在新窗口复测通过。回退阶段隔离查询超时后同窗重试通过。三个目标窗口均核对追踪、日志、指标、实例与用量。两账号保留卷重建、真实扩缩容与 Webhook 通知沿用 01、03、16 的独立自动化验证。
- Integration Test　A07 用 Kestrel 普通宿主、20 ms 合成等待、四个并发请求序列和回环 OTLP 接收端，分别对照关闭、开启、持续 503 和恢复。1 秒初测与高负载 15 秒复测均曾超标。结束并发构建、平台与其他测试后，两个周期各重跑 7,600 次请求，三轮中位数均达标。1 秒吞吐变化 +0.02%、P95 变化 +5.29%，默认 15 秒吞吐变化 +4.16%、P95 变化 −3.69%。中断时响应正常，队列受限，堆快照极差均在 16 MiB 内，恢复后回查新追踪、日志与 5,600 次累计请求。结果仅适用于本次合成负载。
