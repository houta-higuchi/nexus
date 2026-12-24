# 统一监测中心技术设计

**整体验收 BLOCKED。** A08 要求纯社区版与独立 PostgreSQL 同时运行。已测镜像报告 `enterprise`，现有证据只覆盖开发测试行为。详见[复核记录](changes/0005-review.md)。

[需求与边界](requirements.md) · [自动化验收](acceptance.md) · [设计变更](changes/0001-design.md)

本文描述首期架构。SigNoz 的社区构建与 PostgreSQL 支持存在版本限制，部署前先核对[环境与授权边界](deployment.md#先选环境)。实际版本和性能见[实施记录](changes/0004-implementation.md)。

## 1. 让业务服务只认识遥测契约

| 边界 | 持有的内容 | 切换后端时的处理 |
|---|---|---|
| 业务模块 | .NET 原生 `ILogger<T>`、`ActivitySource`、`Meter` 和稳定的业务语义 | 源码、包引用、操作名、单位、标签保持不变 |
| Framework | OpenTelemetry 注册、资源属性、指标视图、采样、脱敏及标准 OTLP 导出 | 复用同一发布物，无产品判断分支。必要时修改外部连接配置并重启 |
| 部署与采集 | OTLP 地址、TLS、认证、转发、字段映射、限流和存储 | 切换目标或更改 Collector 路由。厂商专属处理器只在这里启用 |
| 监测平台 | 查询、展示、告警、账号、模型价格、保留期 | 按平台重建，核对同一批已知输入的语义 |

首期直接复用 SigNoz 随附的 Collector。向应用提供稳定的 OTLP 服务地址，不在业务配置中写平台 API 路径。未来可将地址指向独立 Collector 或 [Grafana Alloy 的 OTLP 接收端](https://grafana.com/docs/alloy/latest/reference/components/otelcol/otelcol.receiver.otlp/)，由采集层分别发送到 Tempo、Loki 和 Mimir 等后端，Grafana 负责查询展示。无需将 OTLP 数据发送到 Grafana 网页端口。

迁移时先固定一份已发布服务和一组已知负载。并行验证可由采集层临时双写，按环境核对追踪父子关系、日志关联、请求计数、直方图和 AI 用量。确认后切换路由，旧平台按保留策略只读查询。回退只恢复原路由或原连接配置。双写期间仅一侧发送正式告警。**业务进程不双写，不依赖 SigNoz 查询服务、ClickHouse 表结构、Grafana SDK 或特定面板 ID。**

## 2. .NET 装配与配置

[Nexus.Observability](../../../aspnet-core/framework/src/Nexus.Observability/README.md) 遵循[现有依赖方向](../../../aspnet-core/docs/framework/architecture.md)，统一负责配置、资源、信号采集和导出前脱敏。

- `Nexus.AspNetCore` 在普通与特殊管道共同的注册阶段装配一次，覆盖 `OrdinaryApi=false`。普通宿主无需逐个重新注册。独立 Worker 和控制台可直接注册。
- 业务项目不引用 Observability 项目或 OpenTelemetry 包。框架订阅约定的 `Nexus.*` 源。各组件在现有执行边界发出诊断信号，禁止反向依赖业务模块。应用服务的 ABP 拦截覆盖直接继承 ABP 基类的实现。只为一次真实操作生成一次同类 Span。
- 使用 `IConfiguration` 与 Options。优先级依次为显式测试覆盖、命令行、环境变量、已接入宿主的 Nacos、本地配置和默认值。沿用 [Nacos 启动快照](../../../aspnet-core/framework/src/Nexus.Configuration.Nacos/README.md)，重启生效。启动早期配置失败保留脱敏本地诊断。
- 默认关闭远程导出，保留原有本地日志。以下是目标配置示例，地址由部署替换，凭据单独注入。配置非法且显式启用时启动失败，仅提示键名。合法地址暂时不可达时正常启动。

```json
{
  "Nexus": {
    "Observability": {
      "Enabled": true,
      "ServiceName": "nexus-iam-api",
      "Otlp": {
        "Endpoint": "https://otel.example.org:4317",
        "Protocol": "Grpc"
      },
      "Tracing": {
        "Enabled": true,
        "SamplingRatio": 1.0,
        "ApplicationServices": true,
        "PostgreSql": true,
        "Redis": true,
        "BackgroundWorkers": true
      },
      "Metrics": { "Enabled": true, "ExportIntervalSeconds": 15 },
      "Logging": { "Enabled": true, "MinimumLevel": "Information" }
    }
  }
}
```

## 3. 追踪、日志和依赖

所有语言采用 [W3C Trace Context](https://www.w3.org/TR/trace-context/)。资源包含 `service.namespace=nexus`、`service.name`、`service.version`、`service.instance.id` 和 `deployment.environment.name`。IAM 和 File 网关分别为 `nexus-iam-gateway` 与 `nexus-file-gateway`，认证中心为 `nexus-auth-server`，IAM API 为 `nexus-iam-api`。同一服务多副本共享服务名。未来沿用 `nexus-file-api`、`nexus-knowledge-api`、`nexus-knowledge-worker`。

- **入口与信任**　从外部进入时，在提取父上下文的边界重建追踪，忽略外部采样位、`tracestate` 和 Baggage。仅由可核验的服务身份或独立受控内网入口继承上下文。AuthServer 面向浏览器和服务的入口分别判定，不能只看路径或请求头。不向未获准的第三方传播内部上下文。TraceId 不参与授权。
- **关联**　保留[原有请求关联规则](../../../aspnet-core/framework/src/Nexus.AspNetCore/README.md)。外部响应保留单一 `X-Correlation-Id`，只有通过既有双向 TLS 及指纹校验的内部请求可复用审计关联。不同服务可以有各自的 CorrelationId，同时共用一个 TraceId。通过入口日志查到 TraceId，再按 SpanId 定位操作。
- **调用**　覆盖 ASP.NET Core、YARP、OIDC Backchannel、命名 HTTP 客户端及登出回调。自动记录应用服务，可关闭。领域及普通方法按需手动埋点。周期任务每次独立执行建立追踪，覆盖作用域、事务和释放，正常停机取消单列。
- **PostgreSQL**　覆盖 EF Core、原生 SQL 与批量命令。保留操作、耗时、结果和可确认安全的模板及指纹。不可可靠脱敏时仅保留数据库逻辑名、操作类别、结果与耗时。禁止参数值、连接串和原始异常文本。避免 EF Core 与 Npgsql 重复计数。
- **Redis**　按命令类型采集耗时、成功、失败、超时及连接异常。禁止键值和完整命令参数。命中率只由能判断业务命中的缓存组件提供。
- **日志**　沿用结构化控制台日志。业务、请求摘要、任务默认 Information，Microsoft 和 ABP 默认 Warning，异常 Error，调试按需打开。关闭普通 SQL 文本日志。记录可用的三类标识、路由模板、状态与耗时。捕获后转换成 500 或 503 的故障也记录一次，保留异常类型、稳定错误码和脱敏堆栈。保持业务响应、事务和审计语义。
- **数据保护**　应用出口使用白名单，覆盖日志正文、结构化参数、异常、Span 名称、事件、属性及指标标签。Collector 再过滤。禁止凭据、Cookie、请求或响应正文、原始 URL 参数、AI 问题与回答、提示词、文档正文、向量及工具输入输出。用户、租户和会话标识仅在获准时进入追踪或日志。

## 4. 数值口径与 AI 兼容

- 以全量请求产生独立计数和显式分桶直方图。先合并相同单位、桶边界和窗口内各副本的桶计数，再估算百分位。禁止平均各实例的 P99。记录样本数。HTTP 和依赖耗时统一使用秒，面板按需换算，按服务和操作分别配置桶边界。跟踪采样不改变指标输入。
- 网关入口和后端接口分开，网关通配路由不冒充下游接口模板。业务 API 面板排除静态文件和探针。无匹配路由用固定类别。限制标签为服务、环境、方法、路由模板、状态类别和有限的操作、Agent、模型或工具名称等。禁止请求、追踪、用户、租户、会话和执行 ID 作为指标标签。
- 服务端 5xx 与未处理异常按请求去重。认证拒绝、校验失败、404、限流、主动取消分别统计。出站依赖失败与入口结果分开，超时区别于调用方取消。登出通知失败可与入口 204 同时出现。
- 初期全量追踪。流量增大时优先在 Collector 按完成结果筛选，优先保留错误、慢请求、循环超限。前端采样已丢弃的追踪无法补回。平台从样本推导的计数不作为全量统计依据。
- 跟随 [OpenTelemetry GenAI 语义](https://github.com/open-telemetry/semantic-conventions-genai)，本次[合成场景](../../../aspnet-core/framework/test/Nexus.Agent.TestBase/README.md)按 v0.1.0 验证。按一次 Agent Run 建父 Span，每次进入决策循环计一轮，最终回答轮计入。模型重试、并行工具执行不额外增加轮数。子 Agent 单独计数，父子通过 Span 关联。每次执行结束记录一次 `nexus.ai.agent.iterations` 直方图观测值，单位为次，失败、取消和达上限也记录已进入的轮数。
- 分开记录模型实际尝试次数、重试、工具调用、输入输出及可用的缓存 Token、首 Token 耗时、模型版本、检索阶段耗时、候选数和失败类别。缺失用量标为未知。扩展指标使用 `nexus.ai.*`，演进时在采集层兼容映射。模型价格在平台维护。采样后的 AI 页面估算值与全量用量计数分开。

## 5. 运行、告警与容量

首期用[独立 Compose](../../../aspnet-core/observability/README.md)固定版本。SigNoz 使用独立 PostgreSQL 元数据库和账户，可与 IAM 共用数据库服务器。ClickHouse 保存遥测，按指标 90 天、日志 14 天、追踪 7 天配置，AI 沿用对应类型。IAM 审计独立。生产入口经 TLS 与服务认证保护，管理界面只面向内部受权账号，生产数据与非生产隔离。每人使用独立管理员账号，拥有工作区全部社区版功能。

随写入量增加先扩 Collector，再按容量增加 ClickHouse 分片和副本。共享元数据库仅是 Core 多副本的前提，实施集群前需另验会话一致性、调度与告警去重。提供单机启动及集群演进指南。

导出异步批处理。队列、发送超时、重试和关闭等待均有界。过载时可丢弃遥测并记录诊断，禁止递归追踪导出流量。监测导出失败、丢弃、队列、进程资源、磁盘和最后接收时间。中心完全失效时依靠独立探测或本地诊断。

默认视图覆盖总览、服务性能、依赖、数据库、Redis、.NET 运行时、任务、AI 和监测基础设施。复用原生视图，缺失部分提供版本化定义。SigNoz 执行规则，Webhook 首期接入，邮件预留。通知使用最小样本数、持续窗口和重复抑制。以下为可调整模板，AI、普通 API 和长耗时操作分组配置。

| 监测项 | 初始触发条件 |
|---|---|
| 服务无遥测 | 预期持续上报的服务中断 2 分钟 |
| 技术错误率、普通 API P99 | 分别超过 5%、2 秒，持续 5 分钟 |
| PostgreSQL、Redis | 单次查询超过 1 秒、命令 P99 超过 100 毫秒 |
| 进程 CPU | 高于 85% 持续 5 分钟 |
| 任务、采集 | 任务失败、持续丢弃遥测 |
| 后续 AI | 循环达上限、Token 超预算、模型错误率超过 5%、首 Token P99 超过 5 秒、工具失败率异常 |
