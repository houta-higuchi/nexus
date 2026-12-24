# 统一监测中心接入与运行

**技术验收通过。** 18 张工单共 69 项均通过。A08 验证了无许可证自托管社区模式与独立 PostgreSQL，生产授权仍待确认。详见[验收更正记录](changes/0006-acceptance.md)。

[需求](requirements.md) · [技术设计](design.md) · [自动化验收](acceptance.md) · [交付与复验](changes/0005-review.md)

## 先选环境

- **本地开发**　无需启动平台。默认关闭远程导出，应用保留原有控制台日志。要验证面板和查询，在可信的单用户机器按[独立部署](../../../aspnet-core/observability/README.md#首次启动)启动开发栈，注册首位管理员并初始化保留期。此配置的写入端口明文且无鉴权，禁止向其他主机开放。
- **生产模拟**　使用[独立入口](../../../aspnet-core/observability/ingestion.md)。按环境隔离工作区、数据库、卷、网络与信任链。密钥服务分别注入 PostgreSQL 管理与工作区密码、Core 令牌密钥、服务端证书和每个服务的客户端身份。私钥只读挂载到对应代理或 Collector。管理界面只通过受控入口访问。每人使用独立的管理员账号，可查看本工作区所有服务。
- **生产前置问题**　当前验证的 SigNoz v0.128.0 官方镜像未配置许可证，运行标识为 `enterprise`。该版 `cmd/community` 构建仅注册 SQLite，已测官方镜像的 PostgreSQL 实现涉及 `ee`。先核实[发行物与授权边界](../../../aspnet-core/observability/README.md#版本与授权边界)。本次验证不作生产授权结论。

## 将应用接入本机开发栈

普通 Web 宿主、专用网关、认证中心和 IAM API 通过 Nexus.AspNetCore 自动装配。给每个进程设置环境变量，保留原有启动参数、凭据与[登录配置](../../iam/login/deployment.md)，重启进程生效。以下示例适用于应用与开发栈位于同一主机的 IAM API。

```sh
export Nexus__Observability__Enabled=true
export Nexus__Observability__ServiceName=nexus-iam-api
export Nexus__Observability__Otlp__Endpoint=http://127.0.0.1:4318
export Nexus__Observability__Otlp__Protocol=HttpProtobuf
```

| 进程 | ServiceName |
|---|---|
| IAM 网关 | `nexus-iam-gateway` |
| File 网关 | `nexus-file-gateway` |
| 认证中心 | `nexus-auth-server` |
| IAM API | `nexus-iam-api` |

同一服务各副本使用相同服务名，实例 ID 自动生成。默认全量追踪，每 15 秒导出指标。按[配置示例](design.md#2-net-装配与配置)调整开关。启用远程导出时不需要新增 Nacos。外部采集地址只填 OTLP 根地址。生产模拟按[应用侧身份](../../../aspnet-core/observability/ingestion.md#应用侧身份)设置单服务代理和受保护的地址。独立 Worker 和控制台沿用[注册与原生埋点示例](../../../aspnet-core/framework/src/Nexus.Observability/README.md)，追踪信任边界见[跨服务追踪](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md#跨服务追踪)。

## 从请求到通知

1. 发起一次登录后的管理请求，记录时间、服务及响应中的 `X-Correlation-Id`。从入口摘要日志按 CorrelationId 找 TraceId，再从 Traces 逐跳查看两次会话校验、转发、应用服务及依赖。其他宿主可能使用不同的 CorrelationId。审计仍通过有权限的 IAM 接口查询。
2. 依次导入[服务、拓扑与运行时五个视图](../../../aspnet-core/observability/service-dashboards.md)、[数据库、Redis 与 AI 三个视图](../../../aspnet-core/observability/dependency-dashboards.md)及[监测设施视图与八条规则](../../../aspnet-core/observability/alerts.md)。先在隔离 Webhook 验证故障、抑制及恢复，再启用所需规则。低流量服务先调整样本下限。按服务端路由分开普通 API 与 AI 或报表请求。
3. 若看不到新请求，先核对服务名、环境、时钟、采样和窗口。按[本地诊断](../../../aspnet-core/framework/src/Nexus.Observability/README.md#导出故障和恢复)检查失败、丢弃与积压，再查 TLS 证书用途、入口、Collector、存储和磁盘。中心失联时从宿主标准错误流判断中断时间。恢复后发送新请求并用新响应 ID 回查。已丢弃的数据无法补发，重试也可能造成重复。

## 容量与回退

按信号分别观察每日新增磁盘用量，乘以保留天数（指标 90、日志 14、追踪 7），另为合并、备份、峰值和副本留出空间。核对数据库实际 TTL。压力来自采集时先[增加 Collector](../../../aspnet-core/observability/ingestion.md#扩至双实例及回退)，核对新连接分流与已知样本的总量。当前入口最多发现两个实例。存储写入或空间不足时另行演练分片，容灾和读负载按副本规划。新增分片不会自动重排旧数据。入口、Keeper、Core、元数据库与单机存储仍有单点。Core 多副本须另验会话一致性、调度唯一性及告警去重。

- 应用开销异常时，设 `Nexus__Observability__Enabled=false` 并重启。检查原有响应、登录、转发、审计和本地日志。恢复前先用[固定负载](../../../aspnet-core/framework/test/Nexus.AspNetCore.Tests/README.md#导出开销与中断恢复)复测。
- 升级前保留镜像版本、密钥、配置及匹配的数据快照。失败时按[重启与排查](../../../aspnet-core/observability/README.md#重启与排查)恢复，保留卷。入口扩容失败时恢复原有受保护配置、证书和副本数。
- 更换平台按[三轮切换](../../../aspnet-core/observability/switch.md)验证。切换或回退只改采集路由或外部连接配置，保留原发布物。仅一侧发送正式通知。旧平台历史信号按原保留期查询。数据搬迁、账号、价格、平台查询、面板、告警和通知渠道须单独规划，本次不自动迁移。
