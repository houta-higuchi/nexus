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

待回填。当前仅建立实施记录，工程、部署及验收尚未验证。后续记录实际交付、偏差与原因、版本、负载、时间窗、自动化验证结果及剩余限制。缺少必要工程或环境时记为 `BLOCKED`。
