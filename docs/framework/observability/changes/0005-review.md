# 0005 统一监测接入复核

## 变更背景

基线 d38d04f。对照[开发规格](../../../../.scratch/framework-observability/spec.md)与仓库规范核实两份独立报告，补齐[实施记录](0004-implementation.md)之后发现的缺口。

## 变更内容与变更范围

本次为功能修复，限于 .NET Framework 遥测、对应宿主装配、测试、部署侧过滤、面板和验收文档。沿用已确认的自动化入口，通过宿主与回环 OTLP 核对应用出站，通过隔离平台查询和网络探测核对最终数据和切换，构建与架构检查核对依赖。另核对独立 Worker 省略环境参数时的资源归属。

## 不涉及范围

不改变已批准设计、历史记录、业务契约、登录与授权、审计和事务、数据库架构与部署拓扑。不启用付费能力，不向真实对象发送通知。

## 影响分析

补记 0004 依赖。Nexus.AspNetCore 引用 Volo.Abp.Ddd.Application.Contracts 识别应用服务，引用 Nexus.Observability 统一装配监测，无需加载业务实现。监测库和 Nexus.Integration.TestBase 共用 OTLP 协议源，Grpc.Tools 在构建时生成协议类型，Google.Protobuf 为运行期编解码依赖。Nexus.Redis.Tests 引用 Nexus.Bff 并加载其模块以验证票据缓存，仅影响测试。此次四个测试工程显式引用监测库，ASP.NET Core 测试另直接引用 HttpClients，均为既有间接依赖的纯技术库。过滤规则调整可能丢弃未登记的自定义信号，增量查询需考虑历史序列与查询成本。切换测试仅阻断隔离栈。

## Standards

范围为 `983f51d` 的合并基点至 `d38d04f`，共 187 个变更文件，无未跟踪文件。以下为静态审查，未重跑构建或集成测试。除特别注明外，路径相对 `aspnet-core/`。

### 明文规范

1. **通用 HTTP 库决定了认证中心的协议与证书使用范围。** `framework/src/Nexus.HttpClients/Requests/IssuerTransport.cs:23–29,39–40` 读取 `configuration["Issuer"]`，按 `AbsolutePath == "/auth/session"` 选用服务证书。`Configuration/HttpClientServiceCollectionExtensions.cs:24–26` 又按 `name == "logout"` 识别业务操作。修改会话路径或客户端名时，必须同步修改通用传输库，否则可能静默失去受信追踪。`docs/framework/architecture.md:5–9` 将协议、认证方案和外部信任交给使用方。由网关、IAM API 和认证中心注册时提供目标、证书适用条件及操作名，库内保留 HTTPS 同源校验和连接池隔离。
2. **测试工程隐式依赖生产组件。** `docs/coding-conventions.md:16` 要求直接使用的层有明确依赖。`framework/test/` 下四个项目均未直接引用 `Nexus.Observability`，却在 `Nexus.AspNetCore.Tests/Hosting/{ExportLoadTests.cs:77,ObservabilityTests.cs:49}`、`Nexus.BackgroundWorkers.Tests/{NexusBackgroundWorkersTestsModule.cs:22–23,Scheduling/WorkerTelemetryTests.cs:27}`、`Nexus.HttpApi.Tests/Tracing/{ApplicationTracingTests.cs:55,106,RequestLogTests.cs:31}`、`Nexus.Redis.Tests/Connections/RedisTelemetryTests.cs:171,198` 使用其类型或扩展方法。另有 `Nexus.AspNetCore.Tests/Hosting/HttpMetricsTests.cs:168` 直接构造 `HttpTraceHandler`，未声明 `Nexus.HttpClients`。补相应 ProjectReference 即可，这些纯库无须加入 DependsOn。
3. **新增依赖缺少影响说明。** 仓库根 `AGENTS.md §5` 要求在变更记录的影响分析中说明新增依赖。根目录下 `docs/framework/observability/changes/0004-implementation.md:42–48` 说明了 OpenTelemetry 与 Worker 引用，遗漏 `framework/src/Nexus.AspNetCore/Nexus.AspNetCore.csproj:7,9` 的 ABP 应用契约和监测库、`Nexus.Observability.csproj:5–7` 和 `Nexus.Integration.TestBase.csproj:6–8` 共用的 Grpc.Tools、Google.Protobuf 与协议源文件，以及 `Nexus.Redis.Tests.csproj:10` 新增的 BFF 依赖。补充这些依赖在编译、运行和测试装配中的影响。
4. **OTLP 回放缺少明确的超时和取消边界。** `framework/test/Nexus.Integration.TestBase/Observability/OtlpReplay.cs:24–34` 与 `modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/CorrelationTests.cs:92–98` 均用默认 HttpClient 逐批 `PostAsync(..., content)`，接收端挂起会让等待时间随批数增长。按 `AGENTS.md §5、§7` 为整轮回放设置时限，向每次发送传递同一取消令牌。
5. **两处数组字段省略初始化类型。** `framework/src/Nexus.AspNetCore/Options/TrustedClientOptions.cs:8` 的 `tracePeers = []` 与 `framework/src/Nexus.HttpClients/Requests/HttpTraceHandler.cs:13–14` 的 `ContextHeaders = ["traceparent", …]` 不符合 `AGENTS.md §5` 的「字段初始化写全类型」。可用 `Array.Empty<string>()` 和 `new string[] { … }`。

### 可维护性建议（判断项）

- **可能的 Duplicated Code**　`framework/src/Nexus.AspNetCore/NexusAspNetCoreModule.cs:41–43` 与 `Middleware/RequestLog.cs:30–32` 重复了 `value is "GET" or "POST" …` 和 `code is >= 100 and <= 599`。让摘要与追踪共用两个值域校验函数，避免同一请求出现字段差异。
- **可能的 Duplicated Code**　`observability/alerts.py:20–37` 与 `dependency_dashboards.py:23–41` 各自实现 `lagInFrame(reading) OVER (PARTITION BY fingerprint ORDER BY unix_milli)`、回溯 300000 毫秒和计数重置。抽取共同的逐序列增量查询，保留告警与面板各自的分组，避免同一时窗的数字分歧。
- **可能的 Duplicated Code**　`observability/test_agent.py:110–114`、`test_ingestion.py:182–186`、`test_iam.py:200–204`、`switch.py:105–109` 重复构造 `"/api/v5/query_range"` 下的 `"requestType": "scalar"` 载荷并读取 `["data"]["results"][0]["data"]`。建议在 `signoz.Api` 收拢该查询和解包逻辑。
- **可能的 Primitive Obsession**　`framework/test/Nexus.Agent.TestBase/Execution/KnowledgeAgent.cs:58–64,128–129` 的 `ModelAsync(prompt, tags, false, true, scenario != "unknown", token)` 连续传三个布尔值，调用处不易看出是在模拟超时、重试还是用量缺失。优先用命名参数明确含义。

### 规范处置

1. 采纳。由网关和 IAM API 传入可信源、会话路径条件及证书配置。通用 [ClientCertificateTransport](../../../../aspnet-core/framework/src/Nexus.HttpClients/Requests/ClientCertificateTransport.cs) 负责同源 HTTPS 校验和隔离连接池。认证中心显式指定登出操作名。
2. 采纳。四个测试项目直接引用监测库，ASP.NET Core 测试直接引用 HTTP 客户端库。技术库不新增 ABP 模块入口。
3. 采纳。依赖及装配影响已在上文补记，历史记录保持原样。
4. 采纳。通用测试转发和 IAM 回放均为整轮设置 60 秒取消期限，所有批次共用一个令牌。
5. 采纳。可信指纹和追踪头字段分别用 `Array.Empty<string>()` 和显式数组类型初始化。

四项建议均采纳。摘要与追踪复用方法和状态码校验，面板与告警复用 [increments](../../../../aspnet-core/observability/dashboards.py)，四处 SQL 查询共用 [Api.scalar](../../../../aspnet-core/observability/signoz.py)，模拟模型调用显式标注超时、重试和用量已知参数。

## Spec

对照 `.scratch/framework-observability/spec.md`、工单 01～18 和设计、验收文档，基线 `983f51d`，审查提交 `d38d04f`。以下源码路径相对 `aspnet-core/`。

### 缺失或部分实现

1. **[P1] A08 的社区版与 PostgreSQL 组合仍受阻。** 规格 L138 要求“用真实社区版、独立元数据库和两个管理员同时登录”，L152 要求“不依赖商业版功能”。`observability/compose.yaml:84,94-95` 选定 v0.128.0 和 PostgreSQL。按 `observability/README.md:15-17` 的实测记录，该镜像报告 enterprise，该版纯社区构建缺少 PostgreSQL 驱动。双账号测试只能证明所用镜像的行为。该限制已有披露，A08 仍应标为 BLOCKED，待验证符合两项要求的发行物或评审变更。
2. **[P1] 采集端二次过滤不完整。** 规格 L105 要求“对三个信号的名称、正文、参数、事件、属性和异常在应用导出前执行白名单过滤，采集端再过滤”。默认 `observability/collector.yaml:90-105` 的三条 OTLP 管道只做派生指标或批处理。生产 `observability/secure.yaml:43-99,165-179` 限制日志模板和属性键，但放过任意 Span 名、指标名及 `db.query.text` 的原始值。获准写入的客户端误发含原文的 SQL 时仍会落库。应补齐两种部署的过滤并在 `test_ingestion.py:193-200` 增加合法键夹带敏感值及名称的回查。
3. **[P1] R09 第二轮未实际阻断原平台。** 规格 L146 明定“第二轮阻断对原后端的访问”。`observability/test_switch.py:25-40,151-161` 保持原栈在线，更换转发地址后只查带第二轮服务后缀的落库记录。`observability/grafana.py:36-49` 只约束新转发器，无法排除宿主仍直接访问原平台。应暂停原栈对外入口或隔离重放进程，先断言不可达，再执行切换和恢复。
4. **[P2] 任务最近结果随追踪采样丢失，任务故障日志也被过滤。** 规格 L36 要求“按任务查看执行次数、最近结果和耗时”，L104 要求“业务、任务和请求摘要默认 Information”。`framework/src/Nexus.BackgroundWorkers/Scheduling/WorkerTelemetry.cs:18-39` 仅为最近执行保存时间，分结果计数无法还原顺序。`observability/service_dashboards.py:135-147` 只从保留的 Span 取最近结果。采样为 0 时结果为空，部分采样时可能显示上轮成功。`PeriodicWorker.cs:66-73` 仅写失败日志，模板也未登记到应用与 `secure.yaml:47-54` 白名单。应提供独立于追踪的最近结果，并接通脱敏任务摘要和故障日志。

### 超出范围

未发现有充分依据的额外业务改造。

### 实现行为有误

5. **[P1] 中断恢复时历史累计值会被当成当前窗口增量，可能误报任务失败。** 规格 L101 要求“按相同单位、维度、时间窗和显式桶边界合并”，L121 包含“任务失败及持续丢弃”。`observability/dependency_dashboards.py:24-41` 与 `observability/alerts.py:21-37,134` 仅回看五分钟，找不到前值时以零作基线。例如，同一实例早先任务失败计数已为 1，断报十分钟后恢复仍为 1，首点被算作新增 1 次失败。HTTP 请求量和耗时桶也会回灌历史值。需按实例区分首次启动和观测缺口，补测同一实例长中断后计数不变的场景。
6. **[P2] 真实 HttpClient 超时会被计作调用方取消。** 设计 L70 要求“超时区别于调用方取消”，规格 L103 要求“出站失败和超时独立于入口结果”。`framework/src/Nexus.HttpClients/Configuration/HttpClientServiceCollectionExtensions.cs:23-26` 在外层设置 HttpClient.Timeout，内层 `Requests/HttpTraceHandler.cs:79-87` 收到的取消异常尚未包装 TimeoutException。登出 `services/src/Nexus.AuthServer/Logout/BackchannelLogout.cs:92-97` 甚至未传调用方令牌，超时仍可能记 cancelled。测试 `framework/test/Nexus.AspNetCore.Tests/Hosting/HttpMetricsTests.cs:226-230` 直接抛 TimeoutException，绕开了真实计时路径。应在能区分两类取消的边界统计，并用异步延迟覆盖。
7. **[P2] 部分拒收仍显示导出成功。** 规格 L69 要求“看到采集积压、导出失败、数据丢弃和恢复时间”。`framework/src/Nexus.Observability/Export/OtlpHandler.cs:38-44,56-65` 仅据 HTTP 状态、gRPC status 判定，忽略 OTLP 响应体中的 partial_success。即使接收端明确拒收若干条，`SignalDiagnostics.cs:49-65` 仍刷新成功时间，可能打印 recovered，丢弃数保持不变。应验证两种协议下有拒收数量的成功响应。
8. **[P2] 响应已开始后抛错，指标报错而追踪显示正常。** 规格 L103 要求“按请求去重统计 5xx 和未处理异常”，L104 要求“异常 Error”。`framework/src/Nexus.AspNetCore/Middleware/HttpMetrics.cs:31-35` 将未完成请求计为 error，但 `HttpServerTrace.cs:49-54` 只判断状态码，`RequestExceptionMiddleware.cs:28-39` 和 `RequestLog.cs:51-54` 都跳过已发出 200 后抛出的异常。已有测试 `framework/test/Nexus.AspNetCore.Tests/Hosting/HttpMetricsTests.cs:165,182-184` 关闭采样，只验证了计数。应保留原已发送状态、标记 Span 错误并记录一次脱敏故障，排除正常取消。

以上为只读审查，未重跑项目或平台。另在 PowerShell 托管的 .NET 7 内存探针中复现了第 6 项的异常包装顺序，项目目标 .NET 10 仍需对应集成测试。

### 规格处置

1. **A08 和整体验收 BLOCKED**。保留[工单 01](../../../../.scratch/framework-observability/issues/01-signoz.md)与[工单 18](../../../../.scratch/framework-observability/issues/18-acceptance.md)的真实镜像测试结果，撤销涉及整体通过的勾选。当前 [v0.128.0 社区构建](https://github.com/SigNoz/signoz/blob/v0.128.0/cmd/community/metastore.go)缺少独立 PostgreSQL 实现。保持原设计，待验证符合两项要求的发行物。
2. 采纳。两条部署路径在派生指标与批处理前执行相同的 [OTLP 白名单](../../../../aspnet-core/observability/ingestion.md#两种入口的二次过滤)，生产另验环境与身份。加入未登记名称、合法属性键夹带原文、作用域及 SQL 哨兵。已登记格式的值仍需写入方遵守约定。
3. 采纳。[三轮回放](../../../../aspnet-core/observability/test_switch.py)暂停一次性项目的 Collector 和 Core，重放前后探测 HTTP、gRPC 和查询 API，退出时恢复并等待就绪。保留发布摘要和第二轮未落入原平台的核对。
4. 采纳。新增按任务覆盖的结果指标，面板读取最近观测。登记 Information 摘要和 Error 模板，保留异常类型，停机取消单独统计。
5. 采纳。仅对窗口内有样本的序列寻找保留期内最后一条历史基线，无历史按新序列处理，读数下降按重置处理。跨中断新增量归恢复时刻。历史已过期时无法区分旧序列与首次上报。
6. 采纳。IAM 会话、登出与 OIDC 后通道均为完整响应，使用原超时配置和独立取消令牌，区分调用方取消。普通流式客户端与代理保留原先按响应头返回的行为，只有外层取消信号时不能推断超时。
7. 采纳。两种协议均在原发送期限内解析至多 64 KiB 的响应。正数拒收量增加失败和相应丢弃数，直至完整成功才记录恢复。未新增重试。
8. 采纳。未处理异常在请求上下文退出前标记当前 Span 并在摘要旁写一次脱敏 Error。已发送的状态和抛错行为保持原样，调用方取消排除。

另修复独立 Worker 省略环境时错误标成 Production 的问题。优先使用显式参数，再取宿主环境实例、配置环境和默认环境。

## 最终实施结果

**整体验收 BLOCKED**。2026-12-24，实施基线 d38d04f，源码修复提交 3a21865、ee7657a、f3a6304。平台回归修正提交 7702d2b。18 张工单共 69 条验收条件，已勾选 67 条。A08 的社区构建与 PostgreSQL 组合受阻，对应 01 和 18 各保留一条未勾选。

- Unit Test、Integration Test　.NET SDK 10.0.107，在 `aspnet-core/` 使用 `DOTNET_PROCESSOR_COUNT=2` 与 `-m:1`。回环测试先复现 Staging 被写为 Production、部分拒收后仍刷新成功时间、晚异常只收到一条常规故障、真实超时与调用取消都记作 cancelled。修复后监测库 RuntimeTests、ResilienceTests 和 ExportTests 合计 15/15，含 gRPC 与 HTTP 部分拒收及恢复。晚异常专项 1/1，核对 200 状态、同一 Span 的错误标记及一次异常。
- Static Analysis、Build Verification、Unit Test　从 `aspnet-core/observability/` 执行 `python3 -m py_compile *.py` 和 `python3 -m unittest test_http_metrics test_compose test_ingestion.Ingestion.test_exposure test_ingestion.Ingestion.test_client_loopback`，7/7。新增两套配置的一致性检查首轮发现开发入口未启用过滤。
- Integration Test　独立平台复验使用 SigNoz v0.128.0 与 Collector v0.144.5。生产模拟入口 `nexus-ingress-0a9e401c9b` 和 `nexus-ingress-eb60922c8a` 经双向 TLS 验证，两实例合计 8 组、缩容后 2 组，三信号无缺失或重复，核对追踪原始属性与指标标签。测试实例 `nexus-gap-1682580e22` 中断十分钟，计数恢复时从 10 到 10 无新增，随后从 10 到 12 计 2 次，直方图一致。任务规则 RecoveredJob 为 0，cleanup 为 1。
- Integration Test　隔离 Webhook `nexus-check-8dd97dcb335a` 在上海时间 21:41:57 收到 `/bad` 的 firing，21:51:57 收到 resolved。低样本、单分钟尖峰和阈值相等的路径未触发，期间未重复通知。
- Static Analysis、Build Verification　还原和构建 `Nexus.slnx`，最终 Debug 构建 49 个项目，零警告、零错误。运行 `dotnet test test/Nexus.Architecture.Tests --no-build -m:1` 通过 149/149。检查 19 份变更文档的 240 个相对链接（含锚点）、功能目录及差异空白。工单验收条件总数保持 69 项，01 和 18 分别保留一项受阻。
- Unit Test、Integration Test　最终 Debug 应用构建上以 `dotnet test framework/test/Nexus.<工程>.Tests --no-build -m:1` 按测试全名筛选。HttpClients 14/14、BackgroundWorkers 8/8、AspNetCore 的 HttpMetricsTests 3/3、HttpApi 的 Tracing 4/4、Agent 9/9。任务测试包括关闭任务追踪仍收到最近成功结果、成功后失败再停机取消得到最近取消结果，以及三条摘要和一条不含消息原文的异常。
- Build Verification　2026-12-24 上海时间 21:50:45～21:54:28，从 f3a6304 独立还原并构建 Release，49 个项目零警告零错误。分别以 `dotnet publish <项目> -c Release --no-build -m:1` 发布 Nexus.WebGateway、Nexus.AuthServer、Nexus.Iam.HttpApi.Host、Nexus.DbMigrator、Nexus.Agent.TestBase。入口 DLL 均存在，三个 Web 宿主和 Agent 的 Nexus.Observability.dll 摘要一致。

### 平台复验中的回归修正

R09 第一轮 `-0f039e8006` 在 IAM 503 路径缺少 SafeStack，未计为通过。同一发布物的出站数据含 System.Net.Http 的异步本地函数名。用同版 Collector 在隔离网络复现，普通帧和普通异步帧保留，含 `<<SendAsync>g__Core|83_0>d.MoveNext` 的栈被整体删除。开发与生产配置仅补充编译器生成的竖线加数字序号格式。保持 IAM 的异常堆栈断言，双 Collector 测试增加完整多行栈正例并保留消息原文负例。未改 .NET 代码和发布物。

隔离 Collector 复测保留三组合法栈，带 `Exception: sentinel-message` 的非法值被剔除。Python 编译和 Compose、入口检查 4/4 通过。真实平台 21:58～21:59 复验 3/3。生产模拟入口 `nexus-ingress-92c57418e5` 和 `nexus-ingress-32c5e0682a` 各 8、2 组信号全部回查通过，多行栈完整保留且无原文标记。

R09 重放 `-b837669a19` 已通过原 SafeStack 断言。随后汇总 HTTP 耗时时读到 AuditCleanupJob 的 Information 摘要，缺少 StatusCode，整轮失败。将统计范围限定为有 CorrelationId 的请求摘要，仍严格核对响应码、样本数、耗时总和和全部桶。

新窗口 `-aef3e1478c` 使用原发布物回查 SigNoz，恢复通过全部异常和指标断言，三类 HTTP 结果为 3/1/1，AI 为 3/4/1/2，用量为 360/90/60。跨后端阻断与回退另记。

### R09 同一发布物阻断与回退

2026-12-24 21:59～22:03（上海时间）在已启动的隔离项目运行 `BackendSwitch.test_switch`，三轮跨端行为断言通过 1/1。针对 f3a6304 的 IAM 集成宿主和模拟 Agent 各发布一次，三轮前后源码及文件摘要相同。清单 SHA-256 为 `82f1493c2cc8615282cee80b9b2a73e677b3b3e74675facd28bbbb3648f4cf5f`。沿用已测镜像，社区版限制同 A08。

| 目标 | 服务后缀 | 开始毫秒 | 结束毫秒 |
| --- | --- | ---: | ---: |
| SigNoz | `-aef3e1478c` | 1798120749488 | 1798120803586 |
| Tempo、Loki、Prometheus | `-deff8e2d8e` | 1798120857700 | 1798120904712 |
| 回退 SigNoz | `-c4af7e10f4` | 1798120934597 | 1798121000248 |

Docker 事件显示原 Collector 与 Core 于 Unix 秒 1798120849 暂停，1798120913 恢复，覆盖整个第二轮。暂停前确认三个入口可用，暂停后在备用目标重放前后均确认 HTTP、gRPC 和查询 API 不能应答，恢复后全部可用。原平台查无第二轮目标数据。三轮成功、拒绝、依赖故障、登出和 Agent 的 Span 数依次为 55、50、26、19、16，关联日志数为 4、4、4、1、1。各轮均核对实例、父子关系、异常堆栈、脱敏、计数和直方图，HTTP 与 AI 计数同上。

### 平台最终复验

2026-12-24 上海时间。隔离工作区使用 SigNoz v0.128.0、独立 PostgreSQL 16 Alpine 元数据库和 ClickHouse/Keeper 25.5.6。Docker 虚拟盘初始仅余 840.8 MiB，校验归档后挂载 Collector v0.144.5 官方二进制。各项共用一次性项目和独立样本窗口，未逐项从空栈部署，未验证默认 Collector 镜像。

- **A08 仍为 BLOCKED**。21:40:03～21:41:02，匿名查询受拒，两个管理员同时登录，各自创建面板与规则，回查两个合成服务的三信号。保留卷重建后，账号、工作区、面板和规则仍可用，指标、日志、追踪保留期分别为 90、14、7 天。实测镜像未配置许可证，报告 `variant=enterprise`，上述行为无法证明纯社区构建可用独立 PostgreSQL。
- **A06 和 A08 入口过滤**。扩展探针曾发现作用域的 `schemaUrl` 落入指标标签。两套配置增加清理后，21:57:53 在默认入口回查 `nexus-ingress-535f6f4055`，三类信号各保留一个合法样本。合法属性键内的 SQL 原文、未登记路由、名称、事件、错误消息、正文、作用域和 schema URL 哨兵均未出现。最终生产模拟的 8+2 组复验见上文。平台侧三信号实际写入使用 HTTP，gRPC 验证双向 TLS、h2 协商和切换可达性。
- **A09 告警**。21:41:07～21:43:18 实际导入并查询八条默认规则及调整后的规则，核对缺失信号窗口。SigNoz 曾在 21:41:46 记录一次通知失败，随后隔离 Webhook 实收故障与恢复各一次。22:04:53 重新查询 `nexus-alert-d0a4a94ce868`，间断 600 秒的同一实例失败累计值 1→1 得 0、1→2 得 1，新任务首点 1 得 1。22:02:31 的 HTTP 实例 `nexus-gap-a0ef223441` 在相同中断后恢复首点无新增，随后请求量与耗时桶均新增 2。
- **A04、A05 和 A09 面板**。22:02:57，`nexus-unsampled-e5e64fb89781` 只上报日志与指标，平台无追踪。任务面板依次显示 success、failure、cancelled，三条摘要和一条 InvalidOperationException 错误均无哨兵。22:03:28～22:04:49，复用 Release IAM 集成宿主与 Debug 的任务、HTTP 测试，在 `426289e79c9b4cc19c9c739a312e8809` 窗口导入并查询总览、服务性能、依赖拓扑、运行时和任务五类视图。全采与零采各 1,000 个请求，500 ms 内均为 980 个，P99 均为 750 ms，最近任务结果为 cancelled。22:04:49～22:04:57 监测设施视图回查三信号接收时间、队列、丢弃、故障样本、Collector 自监测和磁盘通过。此轮未重跑 PostgreSQL、Redis 和 AI 三类依赖面板，原验收证据见[工单 15](../../../../.scratch/framework-observability/issues/15-dependency-dashboards.md)。
- **R09 的验证边界**。专项发布设置 `DOTNET_PROCESSOR_COUNT=1` 和 `NuGetAudit=false`，未执行外部包审计。清单覆盖 278 个源码与配置文件、807 个 IAM 文件和 17 个 Agent 文件。备用平台为 Tempo 2.8.1、Loki 3.5.1、Prometheus 3.4.1，使用临时存储和查询 API，未部署 Grafana UI。22:05:26 已清理本次项目的容器、卷、网络和临时凭据。

### A07 独立压测

22:05:40～22:07:01，平台清理后、全量测试前，启动时一分钟负载 7.79。基于 f3a6304 的 Release 构建，设置 `DOTNET_PROCESSOR_COUNT=2`、`NEXUS_EXPORT_LOAD_SECONDS=15`，执行 `dotnet test framework/test/Nexus.AspNetCore.Tests -c Release --no-build -m:1 --filter FullyQualifiedName~ExportLoadTests`。采用[固定负载](../../../../aspnet-core/framework/test/Nexus.AspNetCore.Tests/README.md#导出开销与中断恢复)，含预热共 7,600 个请求全部成功。表内为每秒请求数与 P95 毫秒。

| 阶段 | 第一轮 | 第二轮 | 第三轮 |
|---|---|---|---|
| 关闭 | 169.839 / 26.311 | 176.160 / 24.740 | 177.836 / 24.218 |
| 开启 | 185.008 / 23.262 | 183.886 / 23.571 | 183.946 / 23.982 |
| 持续 503 | 179.043 / 23.827 | 183.732 / 23.616 | 173.123 / 24.154 |
| 恢复 | 184.430 / 23.477 | 185.440 / 23.378 | 184.077 / 23.581 |

三轮中位吞吐从 176.160 到 183.946 请求/秒（+4.42%），P95 从 24.740 到 23.571 ms（−4.73%），均在门槛内。该组数据只描述本次合成负载。中断期托管堆快照为 37,126,744、37,096,248、36,110,816 字节，极差 1,015,928 字节。追踪、日志和指标分别丢弃 1,748 条、1,756 条和 1 批，待发量为 52、44、0。三信号恢复，正常与恢复后的累计请求数分别核对为 2,000 和 5,600。

### Release 全量回归

22:07:04～22:33:17，从 `aspnet-core/` 执行以下命令，单次退出码 0。采用 .NET SDK 10.0.107、运行时 10.0.7、Chrome 159.0.8154.112，复用同源码版本的 SSO、IAM Admin 和 File Admin 三份前端构建产物。f3a6304 之后仅改动采集部署、平台测试脚本和文档，未更改 .NET 或前端应用源码。

```sh
NEXUS_BROWSER=1 NEXUS_NACOS_WAIT_MINUTES=30 DOTNET_PROCESSOR_COUNT=2 dotnet test Nexus.slnx -c Release --no-build -m:1 --logger trx
```

21 个测试工程共 502/502 通过，0 失败、0 跳过。IAM 集成 118/118，逐名核对 15 个浏览器用例全部通过。架构检查 149/149，监测库 39/39，HTTP 客户端 14/14，ASP.NET Core 18/18，Agent 9/9，Redis 14/14。

最终 Static Analysis 核对 21 份 TRX、18 张工单的勾选数、变更文档的 252 个相对链接与锚点、功能目录和 `git diff --check`。本轮补记只涉及文档。

### Agent 与依赖面板补充验收

2026-12-24 上海时间，在集成提交 `2d3756e` 上补跑 Integration Test，覆盖前文平台复验尚未重跑的 PostgreSQL、Redis 和 AI 三类依赖面板。

- 22:38:39～22:39:02，`test_agent.AgentPlatform.verify` 通过。服务 `nexus-agent-455dad19b7`，查询窗口 1798123029594～1798123142983 毫秒。全采样回查到 16 个 Span，零采样无追踪。两组输入、输出、缓存读取分别为 360、90、60 个 Token，用量未知的尝试各 1 次。全采样中已知用量的估算成本为 0.00135 USD。
- 22:39:02～22:40:09，`test_dependency_dashboards.DependencyDashboards.verify` 通过。运行标识 `7e9b8fd63aac49c8842083642a6bbbdc`，查询窗口 1798123113048～1798123205653 毫秒。PostgreSQL 测试 1/1，Redis 测试 2/2，三类面板共 13 张表回查通过。慢 SQL `SELECT PG_SLEEP ( ? )` 耗时 1.062 秒，失败的 `SELECT` 无模板和指纹。Redis 票据命令共 9 条，缓存命中、未命中各 1 次，故障样本分别为 `GET` 超时和 `SMEMBERS` 失败。
- 22:40:15，额外核对父子 Agent 场景的 20 个 Span。`reviewer` 直接隶属 `knowledge`。父 Agent 执行 3 轮，尝试调用模型 4 次，其中重试 1 次，调用工具 2 次。子 Agent 执行 1 轮，尝试调用模型 1 次。请求模型为 `nexus-chat`，响应模型为 `nexus-chat-v1`。在用量全部未知的场景中，4 次尝试均未填造 Token 数，成本显示为 `unknown`。

合并前述平台复验与本次补跑，修复版的九类视图已分段通过回查。A08 的纯社区构建与独立 PostgreSQL 组合仍未验证，整体验收保持 **BLOCKED**。18 张工单已勾选 67/69 项。
