# Nexus.Iam.IntegrationTests

ABP 模块入口为 [NexusIamIntegrationTestsModule](NexusIamIntegrationTestsModule.cs)。

本项目用 xUnit 验证 IAM 的公开行为，覆盖数据库初始化、认证中心、IAM 管理 API、网关和浏览器跨站登录。测试通过项目引用启动宿主，使用 [TestEnvironment](../../../../framework/test/Nexus.Integration.TestBase/README.md) 管理每个用例的 PostgreSQL、Redis 和 Web 宿主。测试模块引用 [Nexus.TestBase](../../../../framework/test/Nexus.TestBase/README.md) 复用配置、作用域与测试时钟。登录、迁移命令、种子和权限由本项目准备。无需启动日常开发数据库或预览服务。

[临时角色测试](Roles/TemporaryRoleApiTests.cs) 使用两个 IAM API 宿主、同一可控时钟与独立 Redis。在缓存命中时观察开始点和结束点的首次决策，并验证提前撤销、重叠分配、来源和操作者。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~TemporaryRoleApiTests`。

[请求快照测试](Gateway/RequestSnapshotTests.cs) 在隔离 PostgreSQL、Redis、认证中心、IAM API 和真实网关上执行。测试在业务转发与服务鉴权后的公开边界插入撤权，通过实际用户查询验证提交结果。使用 `--filter 'FullyQualifiedName~RequestSnapshotTests|FullyQualifiedName~GatewayAuthorizationTests'` 验证热目录、决策次数与异常退出隔离。

## 选择测试范围

三站 CI 按 xUnit 分类 `NexusSuite!=IsolatedAI` 分离显式依赖 AI 站点或 Node 适配器的用例。同一类的普通测试照常执行。专项可用 `--filter NexusSuite=IsolatedAI` 选择，运行前按下文构建依赖并设置 `NEXUS_BROWSER=1`、`NEXUS_AI_BROWSER=1` 和 `NEXUS_NODE_FILE_ACCESS=1`。

[私有附件联调](Gateway/AttachmentBrowserTests.cs)只使用[隔离合成 TXT](../../../../../docs/ai/assistant/private-attachments.md)。准备与指定文本版本问答相同的 Node、SSO、IAM Admin、File Admin 和助手构建产物、Docker、Chrome 及本机 HTTPS 开发证书。依次在 aspnet-core 运行以下命令。

```sh
export NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 DOTNET_PROCESSOR_COUNT=2
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~Gateway.AttachmentBrowserTests.'
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~Gateway.FileAnswerBrowserTests.'
```

首项独立发布 Attachment 和 FileAttachment，验证同版交付、撤权和 24 小时边界。普通 File 列表的 Testing 许可同时包含对照和私有 ID。搜索、来源订阅、索引机器读取和 Knowledge 成员判定使用真实接口。第二项在未装配附件的指定文件站点验证关闭状态及纯文本问答。

[私有附件与受控目录统计](../../../../../docs/iam/authorization/assistant-scopes.md)的发布与两跳 IAM 决策使用 `--filter FullyQualifiedName~AssistantScopeTests`。在本目录执行 `python3 Manifests/check_assistant_scopes.py` 核对操作、默认状态、字段用途、执行器与路由。

[整件授权与余权](Gateway/WholeGrantTests.cs)沿用下方命令。Transfer 批次保持禁止追加版本的入口限制。先通过真实上传准备不同内容的隔离样本，再由 [File 测试夹具](../../../file/test/Nexus.File.IntegrationTests/Fixtures/VersionPublication.cs)按业务版本号发布后续版本。通过公开 HTTP 和浏览器复核相同及不同文件、撤销一处和最后一处、当前剩余用途、站点重启与授权失败，核对实际撤销审计。


[指定版本许可测试](Gateway/VersionGrantTests.cs)启动真实 IAM、File、用户和机器网关，按当前基线独立发布，使用隔离数据库、Redis 和磁盘。仅对拒绝路径注入受损决策。依照 [File Admin](../../../../../apps/file-admin/README.MD) 安装依赖和浏览器后在 `aspnet-core/` 运行以下命令。设置 `NEXUS_BROWSER=1` 才会在浏览器完成授予、刷新和撤销。省略它时只通过 HTTP 验证同一授权链。

```sh
NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter "FullyQualifiedName~VersionGrantTests|FullyQualifiedName~WholeGrantTests"
```

在 `aspnet-core/` 下使用 .NET 10 SDK。运行集成测试前启动 Docker，确保可获取容器镜像。

```sh
dotnet build modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~BootstrapTests
dotnet test Nexus.slnx
```

浏览器夹具为 localhost、file.test、desk.test、assistant.test、aiadmin.test 指定 IPv4 回环解析，与端口分配使用的地址一致。发生网络失败时仅记录测试站点代号、资源类别和错误码。

默认运行会跳过使用 [BrowserFactAttribute](Fixtures/BrowserFactAttribute.cs) 标记的浏览器用例。要验证完整登录流程，先按[部署指南](../../../../../docs/iam/login/deployment.md)构建 SSO、IAM Admin、File Admin 的 `dist`，安装 Google Chrome 并确认本机有开发 HTTPS 证书。回到 `aspnet-core/` 执行以下命令。

```sh
dotnet dev-certs https --check
NEXUS_BROWSER=1 dotnet test Nexus.slnx --filter FullyQualifiedName~DeliveryTests
NEXUS_BROWSER=1 dotnet test Nexus.slnx -m:1 --logger trx
```

[xUnit 配置](xunit.runner.json) 关闭本工程测试集合并发。最后一条还限制 MSBuild 并发并输出 TRX 明细，可按开始和结束时间核对串行执行情况。检查失败数和跳过数均为零。使用 `--no-build` 前必须确认当前配置的项目已重新构建。

[Inspection](Fixtures/Inspection.cs) 在测试工作单元内创建带构造函数依赖的夹具。业务测试按场景选用身份、审计、种子或管理夹具。[架构测试](Architecture/ArchitectureTests.cs) 核对 IAM 的必要依赖、权限和服务边界。解决方案与源码检查由[独立架构工程](../../../../test/Nexus.Architecture.Tests/README.md)执行。检查范围和例外见[测试说明](../../../../docs/testing.md)。

[Desk 示例页](TestData/Desk/index.html) 随项目复制到输出目录下的 `TestData/Desk/`。[BrowserFixture](Fixtures/BrowserFixture.cs) 在第三个站点启动时将该目录作为 Web 根目录。

[个人会话浏览器测试](../../../../../docs/ai/assistant/sso.md)与 [AI Admin 目录浏览器测试](../../../../../apps/ai-admin/README.md#隔离-iam-登录)另需 Node AI API 和对应 Vue 的构建产物，设置 `NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1` 启用。两站点都已构建时，在 `aspnet-core/` 运行下列专项，覆盖个人会话双标签重试、未登记用途拒绝和管理目录撤权。

```sh
NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~AssistantSsoTests|FullyQualifiedName~AiAdminSsoTests'
```

## 不启用浏览器的联合验收

从 [IAM 兼容基线](../../../../docs/framework/baseline.md#框架接入后的差异) 核对框架迁移范围。下列命令只检查双站点登录和请求追踪。运行全部 IAM 用例时去掉筛选条件。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~SiteSessionTests|FullyQualifiedName~CorrelationTests'
```

[GatewayLogin](Fixtures/GatewayLogin.cs) 通过 HTTP 跟随网关登录挑战，用已有统一会话向认证中心获取授权码，携带本站登录上下文 Cookie 调用回调。测试使用真实 PostgreSQL、Redis 和宿主。认证中心通过 TestServer 提供 OIDC 端点，双向 TLS 关联场景使用 Kestrel 和临时证书，用户列表场景通过 TestServer 连接 IAM 并统计业务请求数。验证浏览器自身的 Cookie 策略及页面交互仍需启用浏览器。

## Node 文件访问客户端互操作

在同一工作树的 [nodejs](../../../../../nodejs/README.md) 安装冻结依赖，使用 Node 24.19.0 执行 `pnpm --filter @nexus/file-access build`。启动本机 Docker，在 `aspnet-core/` 设置相同的 Node 路径后运行以下专项。默认跳过该组。

```sh
NEXUS_NODE_FILE_ACCESS=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~.Node_'
```

[测试进程](Fixtures/NodeFileAccess.cs)每次通过管道向 [Node 适配器](../../../../../nodejs/packages/file-access/test/iam-host.mjs)传入隔离凭据，将客户端生成的请求送到真实 AuthServer 或 IAM 的 TestServer。仅支持令牌与决策两个 POST 路径。不要将管道内容写入日志。测试不验证网络 TLS、生产密钥、企业数据或 AI 逐版本许可。参见[联调范围](../../../../../docs/ai/assistant/changes/0056-17-iam.md)。

## Nacos 配置与审计清理

[真实服务测试](Configuration/NacosIntegrationTests.cs)通过 [NacosFixture](Fixtures/NacosFixture.cs) 启动 `nacos/nacos-server:v3.2.4` 和 `postgres:16-alpine`。使用本机 Docker，Nacos 只向回环地址映射随机端口。夹具启用鉴权，用临时管理员发布配置，IAM API 只持有目标文档的只读账号。运行前清除终端中的 `Audit__RetentionDays` 覆盖。首次运行需拉取镜像。Nacos 只启用配置服务。两个测试容器各自使用临时内存盘存放 Derby 和 PostgreSQL 数据，退出时删除。

在资源受限的 Docker 环境中，Nacos 首次初始化可能较慢。夹具默认等待 5 分钟就绪，测试进程可设置 `NEXUS_NACOS_WAIT_MINUTES`（正整数）。单次就绪探测最多 15 秒，容器中途退出会报告退出码。仅本组真实服务测试将 Derby 连接和夹具管理操作时限各设为 5 分钟，并通过 `Nacos:TimeoutSeconds` 为 IAM API 登录与读取配置预留总计 180 秒。宿主默认值仍为 10 秒，超时行为由 [NacosStartupTests](Configuration/NacosStartupTests.cs) 验证。

在 `aspnet-core/` 下运行以下命令，可同时核对原有审计行为。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter 'FullyQualifiedName~NacosIntegrationTests|FullyQualifiedName~AuditTests'
# Docker 环境启动较慢时单跑真实配置中心用例
NEXUS_NACOS_WAIT_MINUTES=45 DOTNET_PROCESSOR_COUNT=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~NacosIntegrationTests'
```

[审计断言](Fixtures/AuditFixture.cs)从同一个 IAM API 宿主作用域调用安全历史服务。以未来的固定清理时点构造两条记录，避免宿主启动时的清理任务抢先删除测试记录。管理员在清理前后按请求 ID 查询，验证 7 天策略只保留 6 天前的记录。

夹具通过 Nacos 客户端 API 确认发布和删除可见，随后再启动 IAM API。用例检查匿名读取与只读身份删除均被拒绝，在其他命名空间、分组和 Data ID 放入不同保留期，验证删除目标后宿主启动失败。断网用例在发布新版本后暂停容器，检查现有宿主仍读到旧值，再恢复容器并重启宿主，检查新值生效。

## 定位失败

| 场景 | 建议先看 |
| --- | --- |
| 文件、目录、模块与 HTTP 签名的正反例 | [StructureRuleTests](../../../../test/Nexus.Architecture.Tests/Rules/StructureRuleTests.cs) |
| 分层依赖、接口解析、API 描述与真实端点逐动作唯一性 | [ArchitectureTests](Architecture/ArchitectureTests.cs) |
| IAM 模块映射解析与两种应用输出 | [ApplicationMappingTests](Applications/ApplicationMappingTests.cs) |
| 空库迁移、种子失败回滚、重复初始化 | [BootstrapTests](Bootstrap/BootstrapTests.cs) |
| 管理 API 409 与个人资料 412 | [ConcurrencyProtocolTests](Bootstrap/ConcurrencyProtocolTests.cs) |
| IAM 和 Identity 约束、软删除及租户过滤、会话批量更新与回滚、业务应用并发冲突 | [DatabaseConstraintTests](Bootstrap/DatabaseConstraintTests.cs) |
| 授权码、PKCE、回调和登录保护 | [AuthorizationTests](Authentication/AuthorizationTests.cs)、[ProtectionTests](Authentication/ProtectionTests.cs) |
| 管理列表返回形状、分页错误与直接调用 | [PaginationTests](Pagination/PaginationTests.cs) |
| 用户与角色管理 | [UserManagementTests](Users/UserManagementTests.cs)、[RoleTests](Roles/RoleTests.cs)、[RoleBrowserTests](Roles/RoleBrowserTests.cs) |
| 注册应用和客户端 | [RegistrationTests](Registration/RegistrationTests.cs)、[RegistrationBrowserTests](Registration/RegistrationBrowserTests.cs) |
| 管理端授权、个人登录记录归属、审计清理提交与回滚 | [AdminFixture](Fixtures/AdminFixture.cs)、[AuditTests](Auditing/AuditTests.cs) |
| 清理宿主在第 7 天保留截止记录、提交失败回滚及次日独立事务，核对三轮 OTLP 任务追踪 | [AuditCleanupTests](Auditing/AuditCleanupTests.cs) |
| 登录设备和安全历史的回退文案、会话标识与替换后的 UTC 时钟 | [SessionCreationTests](Sessions/SessionCreationTests.cs) |
| 会话查询、强制下线的授权、审计次数和响应关联 ID | [AdminDevicesTests](Sessions/AdminDevicesTests.cs) |
| 联合权限、撤权与直接调用 | [RoleTests](Roles/RoleTests.cs) |
| 个人设备归属、直接强制下线拒绝与事务回滚 | [DevicesTests](Sessions/DevicesTests.cs)、[DirectLogoutTests](Sessions/DirectLogoutTests.cs) |
| Redis 故障、并发续期和站点隔离 | [GatewayTests](Gateway/GatewayTests.cs)、[TicketRenewalTests](Gateway/TicketRenewalTests.cs) |
| 旧登录 Cookie、跨实例票据和站点密钥隔离 | [DataProtectionTests](Gateway/DataProtectionTests.cs)，无需 Docker |
| IAM 管理入口预判、业务请求数、协议故障、直连及应用契约校验 | [GatewayAuthorizationTests](Gateway/GatewayAuthorizationTests.cs) |
| 网关到 IAM 的双向 TLS、TraceId 与 SpanId、按响应关联值精确查询拒绝审计 | [CorrelationTests](Gateway/CorrelationTests.cs) |
| 同一登录分别经过 IAM 和 File 的 OIDC 回调、票据互换与代理隔离 | [SiteSessionTests](Gateway/SiteSessionTests.cs) |
| 深链、跨站免登与退出 | [BrowserFixture](Fixtures/BrowserFixture.cs)、[DeepLinkTests](Gateway/DeepLinkTests.cs)、[FileSsoTests](Gateway/FileSsoTests.cs) |
| 管理员首次改密、创建用户、分配角色与撤权 | [DeliveryTests](Administration/DeliveryTests.cs) |
| 动态接入第三个应用 | [ThirdClientTests](Gateway/ThirdClientTests.cs) |

若只运行了常规测试，先检查 `NEXUS_BROWSER`。若浏览器页面缺失或仍展示旧内容，检查三个前端的构建产物。排查容器启动问题时先用 `docker info` 确认当前用户可以连接 Docker 引擎。

## HTTP 追踪

在 `aspnet-core/` 中运行以下测试。使用真实 PostgreSQL、Redis、隔离 OTLP 接收端和临时证书，不连接外部监测平台。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~CorrelationTests|FullyQualifiedName~SiteSessionTests|FullyQualifiedName~Only_registered_callbacks'
```

[关联测试](Gateway/CorrelationTests.cs)在网关到 IAM API 间使用 Kestrel 双向 TLS。认证中心由 TestServer 承载，在内部会话请求上通过测试连接提供已验证的客户端证书，浏览器请求没有证书。成功与 403 路径均检查网关、目录、决策及相应的认证中心操作。拒绝时仅网关和决策端校验会话，成功时管理入口还需独立复核。检查响应关联值、审计、父子标识、服务归属及 OTLP 原始字节。

[双站点测试](Gateway/SiteSessionTests.cs)核对独立的网关资源名。[授权测试](Authentication/AuthorizationTests.cs)验证登出入口返回 204、通知目标返回 503、回调不传播追踪头且令牌不进入遥测。生产证书配置见[跨服务追踪](../../../../gateways/src/Nexus.WebGateway/README.md#跨服务追踪)。

## IAM 平台回查

[网关关联测试](Gateway/CorrelationTests.cs)在获授审计权限的 reader 登录后请求会话列表，收到 403。用响应关联 ID 查审计，核对拒绝动作，再查最近记录并排除伪造 ID。随后让 IAM 会话客户端在发送前抛出受控异常，验证 503。使用原访问令牌直接向认证中心登出，接收端模拟通知失败 503，入口仍返回 204。测试沿用临时证书、真实 PostgreSQL 和 Redis。认证中心的 TestServer 在会话路径模拟对端证书，网关到 IAM API 使用 Kestrel 双向 TLS。

在 `aspnet-core/` 下运行 `DOTNET_PROCESSOR_COUNT=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~Gateway_replaces_external_id`。默认只检查本地响应、审计、日志与三个信号的原始 OTLP 出口。真实环境回查见[平台集成测试](../../../../observability/test_iam.py)，在 `aspnet-core/observability/` 执行 `python3 -m unittest test_iam`。启动条件与镜像见[隔离部署](../../../../observability/README.md#自动验证与复用)。

隔离运行器可调用一次 `test_iam.publish(directory)` 取得包含三宿主的测试程序集路径。每轮用 `test_iam.replay(dll, endpoint, suffix)` 在相同发布物上重放。endpoint 是本机回环 OTLP/HTTP 根地址，suffix 是连字符开头的随机小写十六进制后缀，追加到三个服务名。测试宿主关闭后检查全部原始报文，经检查的 HTTP/Protobuf 报文按原路径转发给 Collector。所有转发批次共享 60 秒取消期限。每轮返回 `allowed`、`denied`、`outage`、`logout` 四个响应 ID，不输出任何凭据。审计列表共三次成功、一次依赖失败，另有一次会话列表拒绝。登录和登出按实际路径单独统计。

SigNoz 运行器在重放前记下 Unix 毫秒时间 `start`，调用 `test_iam.IamPlatform().verify_results(api, start, suffix, responses)`。从当前服务和时间窗的日志精确匹配响应 ID，再按日志 TraceId 读取瀑布图，核对各服务的实例、入口和下游日志、两次会话校验、应用服务、SQL、Redis 及异常，扫描平台指标标签。采样比例为 1。各类数据最多轮询 120 秒，缺失、重复或拓扑不符均失败。

## File Admin 文件夹传输

[存储和传输授权](Gateway/FileStorageAuthorizationTests.cs)按 [COS 接入规格](../../../../../docs/file/upload/cos-spec.md#操作与权限)用隔离磁盘、PostgreSQL、Redis、认证中心、WebGateway 和 File API 检查 23 个操作。未接管环境沿用 File 应用准入。测试模拟会话接口故障，通过 IAM 管理接口撤权，检查目标请求计数、业务数据、物理对象、操作记录和脱敏。预览未启用且 PDF 不支持缩略图，获准的这两种请求分别验证对应业务错误。另由 [FileMigrationTests](Gateway/FileMigrationTests.cs) 验证隔离 Transfer 的明确文件 ID 范围和版本归属，[批量任务](Tasks/FileBatchAuthorizationTests.cs) 验证 Worker 拒绝后的执行边界。无需云账号或真实桶。

在 aspnet-core 目录构建后执行。

```sh
unset Audit__RetentionDays
DOTNET_PROCESSOR_COUNT=2 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 \
  --filter 'FullyQualifiedName~FileStorageAuthorizationTests|FullyQualifiedName~FileMigrationTests|FullyQualifiedName~FileBatchAuthorizationTests'
```

[FileTransferTests](Gateway/FileTransferTests.cs) 复用登录夹具并在测试内装配 File API、Worker 及单独迁移的 File PostgreSQL。浏览器通过 HTTPS 同源网关向 File API 传输文件。测试环境本地证书处理仅适用于回环地址。按 [File 回归说明](../../../file/test/Nexus.File.IntegrationTests/README.md#传输进程中断与真实站点)分别运行磁盘和隔离 S3。

## 首发权限清单

在 `aspnet-core/` 运行。静态检查使用隔离 Python 环境，核对 [OpenAPI](../../../../../docs/iam/authorization/openapi.yaml)、[注册说明](../../../../../docs/iam/authorization/registration.md)与[商品清单](TestData/product-manifest.json)。[协议测试](Manifests/ManifestTests.cs)通过临时凭据与隔离 IAM 宿主发布，不依赖生产业务部署。

```sh
uv run --with openapi-spec-validator --with openapi-schema-validator --with pyyaml modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~ManifestTests|FullyQualifiedName~Architecture'
```

## 跨语言策略一致性

上面的静态检查也核对[固定向量](../../../../../docs/iam/authorization/policy-vectors.json)与协议文档，验证清单、请求和响应的正反例。以下命令从 `aspnet-core/` 执行。首项为离线单元测试，第二项使用隔离 PostgreSQL、Redis、认证中心、IAM 和 WebGateway。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~PolicyVectorTests
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~PolicyConformanceTests
```

[样例读取器](Authorization/PolicyReader.cs)仅实现测试所需的单分支 Read 子集。[商品测试](Products/PolicyConformanceTests.cs)把同一份发布清单和初始化记录交给公开服务计划及本地商品执行，按可见标识和响应字段比较。不能将样例或任一测试凭据用于生产。

## 跨实例授权失效

[授权集成测试](Authorization/) 使用额外的独立 Redis 以及 `rabbitmq:4.2.9-management`，容器通过随机映射端口与临时凭据隔离，测试不使用外部代理。验证缓存命中、共享角色和成员撤权、应用停用、授权缓存故障、权威版本不可用、事务回滚及消息载荷。在 `aspnet-core/` 下执行以下专项。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~IntegrationTests.Authorization|FullyQualifiedName~SiteSessionTests|FullyQualifiedName~GatewayAuthorizationTests'
```

## 隔离商品服务

在 aspnet-core 下执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~IntegrationTests.Products`。测试先通过 IAM 管理接口设置任职和范围，再从真实 WebGateway 发起用户请求。[ProductFixture](Fixtures/ProductFixture.cs) 只在测试中装配商品控制器、应用服务和仓储。商品记录与 IAM 数据位于独立的 PostgreSQL 容器，使用同一站点的 IAM 认证和授权。清单从实际路由和商品数据库映射发现。原 Framework 示例无需启动 IAM。

[查询能力测试](Products/ProductQueryPermissionTests.cs) 通过隔离商品列表验证筛选、排序和分组统计独立授权，跨组织时按全范围校验。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~ProductQueryPermissionTests`。

[缓存和特殊查询测试](Products/ProtectedQueryTests.cs) 通过同一网关上的两名用户验证缓存预热、预加载对象、字段与行许可撤销。用相同参数对比普通查询和受控搜索，并验证拒绝未知命令。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~ProtectedQueryTests`。

[检索权限测试](Products/RetrievalScopeTests.cs) 通过 AuthServer 和 IAM 决策启动独立合成索引，再由真实 WebGateway 的用户请求验证候选、重排、上下文、答案、缓存和引用。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~RetrievalScopeTests`。详见[隔离检索示例](../../../../../docs/iam/authorization/integration.md#隔离检索示例)。

[客户完整性测试](Products/CustomerIntegrityTests.cs) 从真实网关验证隐藏编码、跨租户同码、并发写入及不可见订单对删除的约束。并发用例让第二个请求在第一个请求保存前提交，断言一笔成功、一笔冲突。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~CustomerIntegrityTests|FullyQualifiedName~ResourcePurposeTests'`。

[商品写入测试](Products/ProductWriteTests.cs) 通过同一网关和隔离数据库验证默认归属、实际提交字段、原记录与转移目的地。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~ProductWriteTests`。并发用例在保存前通过独立 HTTP 请求转移商品，随后从目标组织的列表读取结果。

[任务身份测试](Tasks/TaskIdentityTests.cs) 在隔离 PostgreSQL、AuthServer 与 IAM API 实例上验证排队撤权、执行中撤权、发起关系、系统任务和退出清理。执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~TaskIdentityTests`。

## 异步导出结果

在 `aspnet-core/` 执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~ExportDownloadTests|FullyQualifiedName~ProductExportTests|FullyQualifiedName~TaskIdentityTests'`。使用 [ProductExportQueue](Fixtures/ProductExportQueue.cs) 的提交和执行入口、[真实网关下载测试](Tasks/ExportDownloadTests.cs)与隔离数据库。工单场景和交付约束见[任务身份](../../../../../docs/iam/authorization/task-identity.md#异步导出)。

## 指定版本在线委派

[在线委派](../../../../../docs/iam/authorization/file-qa-online.md)测试在独立 PostgreSQL、Redis、AuthServer、IAM API、网关和 File API 中验证服务授予、撤销和两跳复核。先在 `nodejs` 运行 `pnpm --filter @nexus/file-access build`，回到 `aspnet-core` 运行 `NEXUS_NODE_FILE_ACCESS=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~OnlineDelegationTests`。省略环境开关时只运行 .NET HTTP 链路，不能证明 Node 已联调。

## 指定版索引机器

在 nodejs 目录按[工作区说明](../../../../../nodejs/README.md)安装并构建 @nexus/knowledge-core。使用同一 Node 24 环境，在 aspnet-core 目录运行下方命令。使用临时 PostgreSQL、Redis 和磁盘，测试客户端只连接隔离的 AuthServer、IAM、WebGateway 和 File。Node 通过匿名管道向真实 TestServer 发送请求。没有 NEXUS_NODE_FILE_ACCESS 时只验证 .NET 路径，不计为 Knowledge 联调。

```sh
NEXUS_NODE_FILE_ACCESS=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~IndexReadTests
```

### 代用户任务读取文件

按 [Node 工作区](../../../../../nodejs/README.md)在 nodejs 下用 Node 24.19.0 构建 @nexus/ai-api，保留相同 PATH 后在 aspnet-core 下运行 `NEXUS_NODE_FILE_ACCESS=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~TaskDelegationTests`。测试启动隔离 PostgreSQL、Redis、AuthServer、IAM、WebGateway、File 和独立 Node 进程。匿名管道仅转交 HTTP 请求与测试命令。未设置开关时仅核验服务许可管理，不能代替联调。参见[任务边界](../../../../../docs/ai/assistant/file-jobs.md)。

### 三种身份读取同一 V3

在 [Node 工作区](../../../../../nodejs/README.md)安装锁定依赖并用 Node 24.19.0 执行 `pnpm --filter @nexus/ai-api build`。该命令通过项目引用构建 Assistant、Knowledge 和文件访问客户端。保留相同 PATH，在 aspnet-core 运行下方命令。未提供环境开关时，本用例跳过。

```sh
NEXUS_NODE_FILE_ACCESS=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~Same_version_is_protected
```

[同版联调](Gateway/TaskDelegationTests.cs)在同一组隔离服务和数据库中上传四个版本，固定读取 V3。在线用户和 Worker 访问 File 的内部委派入口，索引专机通过机器网关和直调读取。观察公开 HTTP、任务恢复结果、IAM 审计和 File 结构化日志。使用 TestServer 与匿名管道，不接入企业资料。范围见[工单 07](../../../../../.scratch/ai-file-qa/issues/07-same-version-access.md)。

## File 来源事件与增量消费

[SourceEventTests](Gateway/SourceEventTests.cs) 使用合成资料、隔离 PostgreSQL、Redis、RabbitMQ 4.2.9-management 和磁盘。先在 [Node 工作区](../../../../../nodejs/README.md)执行冻结安装及 `pnpm --filter @nexus/knowledge-core build`，再在 aspnet-core 运行以下命令。

```sh
NEXUS_NODE_FILE_ACCESS=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~SourceEventTests
```

完整验收必须开启上述开关。关闭时只验证 .NET 端。Node 进程经匿名管道调用 AuthServer、IAM 与 File TestServer，直接连接隔离 RabbitMQ 和 Knowledge 数据库。测试覆盖 [File 订阅](../../../../../docs/file/authorization/source-events.md)和[消费与完整对账](../../../../../docs/ai/knowledge/design.md#隔离来源事件消费)。在 File 中用原始样本建立 101 个获准文件，注入第二页不可用、页间换版和末页后权限变化，分别使用用户 QA 许可与独立索引许可核对版本。不接入企业资料或生产网络。

## 单文件可信启动

按[启动说明](../../../../../docs/ai/assistant/file-launch.md)核对独立应用站点与凭据。Node 24 下构建 @nexus/ai-api，并在各应用根目录分别构建 sso、iam-admin、file-admin 和 ai-assistant。需本机 Chrome、Docker 和本地 HTTPS 开发证书。回到 aspnet-core 执行下列命令。

```sh
python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py
NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~FileSelectionTests|FullyQualifiedName~FileLaunchBrowserTests|FullyQualifiedName~FileMultipleLaunchBrowserTests'
```

[启动清单检查](Manifests/check_file_launch.py)按 File 控制器的方法与路径核对三项选版入口，按助手路由表的路径常量和字面量还原实际注册。逐项比较 HTTP 方法、路径、操作与 intent 或 action 选择器。内部签发单独核对。变更路由表写法时同步维护静态检查，运行时仍以真实站点联调验证。

[选择投影](Gateway/FileSelectionTests.cs)验证网关预判、服务直调和许可可见性。[真实浏览器链路](Gateway/FileLaunchBrowserTests.cs)使用临时独立数据库、Redis、磁盘与回环站点，验证 V3 跳转期间发布 V4、历史版、小屏、双标签和撤权。不接入企业资料。


### 多文件与同文件多版本

[多选浏览器用例](Gateway/FileMultipleLaunchBrowserTests.cs)使用同一组隔离服务和登录流程，按 V3、V2、另八份 TXT 的顺序验证 10 项范围。文件列表提交已见当前版，版本详情提交固定版。在 HTTP 边界检查重复项、过时当前版、数量越界、参数冲突、证明签发后换版或夹带额外来源。移动到回收站后复验原会话及未兑换链接。正式提问由工单 10 的问答测试覆盖。

## 指定文本版本问答

沿用上节单文件启动的站点、构建和隔离环境。在 aspnet-core 目录执行以下命令。

```sh
python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py
NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~FileAnswerBrowserTests|FullyQualifiedName~FileLexicalBrowserTests'
```

[浏览器测试](Gateway/FileAnswerBrowserTests.cs)通过真实 File 上传含空行的测试手册，用受控模型核对版本、定位、改写和撤权。准备和清理模型输入只发生在本机隔离测试目录。不得对企业资料启用。上节的只读启动用例不授予提问权限。

[词法检索测试](Gateway/FileLexicalBrowserTests.cs)单独启用 FileQa.Expand，核对同型号编号与同编号型号的干扰、未选旧版、未授权手册、模型收到的唯一候选和原始行。通过隔离 IAM HTTP 入口在补全决策前撤回功能并检查审计。

在相同环境执行 `NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~FileComparisonBrowserTests`。[多版比较](Gateway/FileComparisonBrowserTests.cs)在同一浏览器提交重复项、手册 V2、V3 和维修记录 V1。核对各自原始行、模型实际收到的资料、数值冲突和缺证。模型出站前回收维修记录，复验整组访问。

### 同版回答派生

沿用本节构建和真实登录环境，在 aspnet-core 运行 `NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~FileRegenerationBrowserTests`。[派生联调](Gateway/FileRegenerationBrowserTests.cs)从 File Admin 选择 V3，在发布 V4 后重生成，检查分支、原文位置、模型出站、IAM 决策与审计、缺证和重新分析。拒绝探针使用同源 HTTP 与服务直调。只运行在隔离资料上。

### 原文首次披露

沿用上节环境，在 aspnet-core 执行 `NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~FileDisclosureBrowserTests`。[披露用例](Gateway/FileDisclosureBrowserTests.cs)只在独立测试资料上开启 Meter，验证未交付的水位、原句重复、额度耗尽及撤销计量。

### 披露记录生命周期

构建 [Node 助手及清理适配器](../../../../../nodejs/README.md#披露记录生命周期) 后，在 aspnet-core 目录运行以下隔离专项。浏览器准备沿用指定文本版本问答。[永久删除联调](Gateway/DisclosureRetirementTests.cs)只在测试容器为独立样本显式排除恢复和备份。清理专机经真实 IAM 准入与 File 确认，独立 Assistant 库保存计量。

```sh
python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_disclosure.py
NEXUS_NODE_FILE_ACCESS=1 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~FileDisclosureBrowserTests|FullyQualifiedName~DisclosureRetirementTests'
```

### 等待与恢复

沿用指定文本版本问答的前端与 Node 准备步骤。在 aspnet-core 下运行以下命令。

```sh
NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~FileWaitBrowserTests
python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py
```

[隔离测试](Gateway/FileWaitBrowserTests.cs)通过真实 SSO、File Admin 和助手分别提交两个用户的 V3 任务，经独立进程恢复。仅本例显式给用户和在线服务开放 TXT 原版行预览（`enableLinePreview: true`），Worker 仍只获问答许可。V4 发布后，重新登录的等待者在原 Run 点击引用，核对选中的文件和版本、模型收到的唯一证据、V3 第 4 行高亮及两跳预览审计。附加任务检验撤权、停用、V4 解析失败及通知补查。仅通过父进程标准输入交付本轮执行器配置和测试指令。

后续专项可按以下边界复用[等待夹具](Fixtures/AiBrowserFixture.Wait.cs)。同一个事实测试只启动一次站点，需重新验证身份时建立新的浏览器上下文。每次启动站点仍使用独立库，不能用旧用户或凭据跨测试重放。

1. 初始化 `new AiBrowserFixture("Assistant", "FileQa")` 并调用 `StartWaitAsync()`。默认 V3 是 75℃、V4 是 65℃。只有验证损坏文本时传入 `corruptNext: true`。IAM 在启动时载入可信回查地址，须先固定独立端口再启动 IAM 和助手。
2. 对每个新上下文调用 `AskWaitingAsync(context, "bob")`，从 File Admin 实际选择并返回页面、Run 路径和原请求。需要别的文本问题或版本时传入 question 和 label。已就绪版本应直接在页面提问，不走等待断言。
3. 在 `WorkerAsync("pending")` 返回任务号后，可以先断开订阅、撤回 `AllowAnswerTaskAsync(false)` 或执行 `PublishNextAsync()`。对同一批任务调用 `WorkerAsync("wake", messages)` 测试并发，对 `WorkerAsync("reconcile")` 测试漏发补查。每次仅重启 Node 执行器，SSO、IAM、File、站点和持久库均保留。
4. 通过页面原 Run 的快照、事件和任务 API 核验结果。用 WorkerReads、ModelCalls 和 ExecutionSteps 区分读取、模型外发和回查状态。日志仅用于本轮隔离资料，不能代替真实授权审计。重新运行同一构建可给上述 dotnet test 指令加 `--no-build`，改动 .NET 代码或内嵌清单后必须重建。

## 原版行预览

沿用指定文本版本问答的隔离环境，构建 Node AI API、助手和站点后，在 aspnet-core 运行 `NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~FilePreviewBrowserTests`。[浏览器测试](Gateway/FilePreviewBrowserTests.cs)验证换版后 TXT 原始行、Markdown 标题及空行、篡改与撤权。仅使用隔离手册，按[预览说明](../../../../../docs/ai/assistant/file-answer.md#原版行预览)复核各入口。

### 复用引用与授权联调

在仓库根目录更新 Node 和助手产物，再执行清单、IAM 架构与原版预览回归。SSO、IAM Admin、File Admin 的构建和浏览器环境沿用[指定文本版本问答](#指定文本版本问答)。

```sh
(cd nodejs && pnpm --filter @nexus/ai-api build)
(cd apps/ai-assistant && pnpm build && node --test test/file-qa.test.mjs)
(cd aspnet-core && python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py && \
 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 \
 --filter 'FullyQualifiedName~FilePreviewBrowserTests|FullyQualifiedName~IntegrationTests.Architecture')
```

- [站点夹具](Fixtures/AiBrowserFixture.Launch.cs)的 `StartAnswerAsync` 只开问答，`StartPreviewAsync` 另外发布行预览、设置在线委派并给用户和服务分别授予版本许可。PDF 页面用独立目标操作和页码，新样本保持原版可区分。下载应使用独立发布和许可开关，保留仅问答、仅能预览两种拒绝路径。
- 通过真实 File Admin 选版，在问题响应中取 runId，点击 [FileLocation](../../../../../apps/ai-assistant/src/FileLocation.vue) 取得实际引用路径。沿用[助手入口](../../../../../nodejs/services/ai-api/src/file-launch.ts)的本人、执行、证据及版本检查，定位取自已采纳证据。页图与行文本分别校验响应，不接受客户端指定的版本或位置。
- `PublishNextAsync` 后仍请求原引用。同源浏览器 fetch 与 `DirectAsync` 分别验证网关及直调。参考[预览夹具](Fixtures/AiBrowserFixture.Preview.cs)在签发后只篡改 File 入站请求，按操作、用途及同一调用链核对签发和目标复核审计。撤销目标能力后重开，再单独撤销助手操作，核对拒绝响应及请求到达次数。

### 同版原件下载

沿用[指定文本版本问答](#指定文本版本问答)的隔离构建及浏览器环境，在 aspnet-core 运行 `NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~FileDownloadBrowserTests`。[下载测试](Gateway/FileDownloadBrowserTests.cs)经真实登录选择 V3，在 V4 发布前后用 Chrome 同源 fetch 检查完整响应，并对照服务直调、File 实际路径与两跳审计。覆盖跨人、替换文件或版本、目标鉴权中断和撤销后再次请求。另见[发布与权限](../../../../../docs/ai/assistant/file-answer.md#原版下载)。

### 并发委派签发

[数据库约束测试](Bootstrap/DatabaseConstraintTests.cs)的 File_qa_concurrent_delegations 使用两个可重复读快照重叠签发。两次签发均应成功，重复调用标识、错链、过期与再次消费均应拒绝。

## 另询最新版本

使用“等待与恢复”的环境，在 aspnet-core 运行 `NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~FileLatestBrowserTests`。运行 `python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py` 核对清单。

[浏览器测试](Gateway/FileLatestBrowserTests.cs)从 File Admin 选择 V3。发布 V4 后在助手另询，等待真实执行器。保持部分回答未交付，在另一个任务即将请求模型出站许可时发布 V5。通过同源请求核对历史、事件、拒绝响应和未自动读取新版，并测试撤销当前版核验功能和目标响应缺字段。

## 文件历史与回放撤权

沿用[指定文本版本问答](#指定文本版本问答)的站点、Node、前端构建和隔离运行条件。在 aspnet-core 执行以下命令。

```sh
python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py
NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~FileHistoryBrowserTests
```

[真实站点用例](Gateway/FileHistoryBrowserTests.cs)使用以下夹具。每次运行新建站点、数据库、原件和浏览器上下文，不得跨测试复用令牌。

- [StartFileHistoryAsync](Fixtures/AiBrowserFixture.Derivation.cs) 开启问答、派生、计量、搜索和行预览。RestrictHistoryReaderAsync 将 alice 改为仅能查看本人历史、搜索、快照、事件和引用的助手用户。UnavailableOperation 只在 IAM 请求入口注入某一操作的 503，恢复时设回 null。
- [AskAsync 和 FetchAsync](Fixtures/FileHistoryRequests.cs) 从真实 File Admin 选版，返回会话路径。在已登录助手页面发起同源 fetch，指定预期状态、十进制回放水位或已序列化的 JSON 命令。先验证允许，再用同一路径检查拒绝和 [DirectAsync](Fixtures/AiBrowserFixture.cs) 服务直调。
- [RevokeManualGrantAsync](Fixtures/AiBrowserFixture.Preview.cs) 使用独立管理账号从受控来源查到原版手册的用户整件授权，分别撤销 preview 或 qa。用另一份 pump.md 验证独立结果仍可访问。

## PDF 问答与单页预览

沿用[指定文本版本问答](#指定文本版本问答)的站点、依赖及隔离环境。在仓库根目录准备[解析进程](../../../../../fast-api/page-reader/README.md#指定版-pdf)和受影响工程，再执行以下检查。

```sh
(cd fast-api/page-reader && uv sync --frozen)
(cd nodejs && pnpm --filter @nexus/ai-api build)
(cd apps/ai-assistant && pnpm build)
(cd aspnet-core && python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py && \
 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 \
 --filter 'FullyQualifiedName~FilePdfBrowserTests|FullyQualifiedName~FilePreviewBrowserTests|FullyQualifiedName~IntegrationTests.Architecture')
```

[PDF 夹具](Fixtures/AiBrowserFixture.Pdf.cs)的 StartPdfAsync 组合等待与在线预览。独立 Worker 只取得问答资格。通过真实 File 上传隔离资料并在同一文件追加 V2（60℃）、V3（75℃），均在物理第 32 页并列 E002 的 85℃。另有私有干扰文件、设备照片、部分扫描、图纸及纯扫描文件。可用 AskWaitingAsync(context, "bob", label: "sample.pdf · V3") 提交到本人会话。用 WorkerAsync("pending") 取得不含原文的任务号，WorkerAsync("reconcile") 在新进程中补查并执行。PublishNextAsync 将 80℃ 的 V4 发布至同一文件，另有 55℃ 的 V5 供后续换版。RestartAssistantAsync 重启固定端口的助手进程，保留原库与身份服务。

[联调](Gateway/FilePdfBrowserTests.cs)通过原页面 fetch 对照 Run、已采纳证据与单页响应，核对图像尺寸、覆盖位置、越界拒绝和两跳审计。PreviewFault 仅在已签发证明后改动 File 入站实参。限制来源、问题与模型记录只用于本轮隔离样本。

## 逐环节撤权与 T10

沿用[指定文本版本问答](#指定文本版本问答)的 Node、前端、浏览器和隔离服务环境。在 aspnet-core 下逐组执行。三种身份的 HTTP 测试必须开启 Node 适配器，站点用例需要同时打开两个浏览器开关。

```sh
export NEXUS_NODE_FILE_ACCESS=1 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1
python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py
dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1
for name in VersionGrantTests WholeGrantTests OnlineDelegationTests IndexReadTests TaskDelegationTests FileLaunchBrowserTests FileLexicalBrowserTests FileWaitBrowserTests FileRevocationBrowserTests FileHistoryBrowserTests FilePreviewBrowserTests FileDownloadBrowserTests; do
  dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter "FullyQualifiedName~Gateway.$name." || break
done
```

[任务撤权](Gateway/FileRevocationBrowserTests.cs)在真实 File 和 IAM 许可下对同一 V3 登记多个问题，断开浏览器订阅后分别启动执行器。先证明受控接收端拿到 75℃，再用独立管理员会话撤回文件许可。工具、重排、推理和发布在 IAM 本地用途通过后暂停，下一次 File 检查必须拒绝。重试场景在丢失准入响应后启动新执行器。未交付的已完成结果在取回时再次鉴权。仅测试执行器的 probe 指令装配重排接收端，不得用于任何真实资料。

[夹具](Fixtures/AiBrowserFixture.Revocation.cs)可在启动后调用 `CaptureFileAudit(log)`。按 `WorkerCalls` 的 taskId、callId、方法、路径和状态核对 File 审计，再用 decisionId 查询 IAM 两跳记录。`VerifyWorkerCheckAsync` 只核对指定任务最后一次 FileRead.Check。`VerifyWorkerContentAsync` 核对该任务唯一一次成功的 FileRead.Content。模型接收端的 `ModelCalls` 保留实际候选与证据标识，仅存在本次隔离测试临时目录，夹具结束时删除。常规等待与恢复沿用 `WorkerAsync("wake", messages)`，不会启用重排。

## 指定文件问答 T16 与 R4

沿用 [PDF 站点](#pdf-问答与单页预览)、[逐环节撤权](#逐环节撤权与-t10)的隔离环境。在 Node 24 下构建 AI API 和 Knowledge，分别在 sso、iam-admin、file-admin、ai-assistant 的根目录构建静态站点，安装本机 Chrome 和开发证书，启动 Docker。在 aspnet-core 运行以下命令。重编后再使用 --no-build。确认各组确实执行且无跳过。

```sh
export NEXUS_NODE_FILE_ACCESS=1 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1
project=modules/iam/test/Nexus.Iam.IntegrationTests
dotnet build Nexus.slnx -m:1
python3 "$project/Manifests/check_file_launch.py"
python3 "$project/Manifests/check_disclosure.py"
for test in FileMilestoneBrowserTests FileAnswerBrowserTests FileLatestBrowserTests FilePdfBrowserTests FileRegenerationBrowserTests FileDisclosureBrowserTests DisclosureRetirementTests FileRevocationBrowserTests; do
    dotnet test "$project" -m:1 --no-build --filter "FullyQualifiedName~$test" || exit 1
done
```

[主场景](Gateway/FileMilestoneBrowserTests.cs)按真实浏览器发出的 scope 固定 V3。模型接收端只在测试进程内按实际投递的 taskId 登记证据号，再与 File 请求的 taskId、callId、双 ID、IAM 决策及浏览器 Run 的快照、SSE、原版引用核对。不要把任务身份发给模型。Worker 每次命令均为独立进程。首次解析在得到原版文字且尚未提交产物时退出。旧租约有效时立即重投不得领取。发布 V4，等待旧租约到期，核对同任务仅以两个不同调用号各读取一次 V3。接管完成解析后再用两个进程并发重投同一完成通知，核对模型只收到一次调用。重启助手，核对同一回答、同一完成通知、原文高亮与重连水位。另询 V4 后，撤回用户唯一的整件问答许可，分别核对另一人的等待任务和原用户的已答分支。V5 切换与不可见新版由[最新版本专项](Gateway/FileLatestBrowserTests.cs)覆盖。

R4 还在两个浏览器中同时等待。仅允许本人补充或停止，丢失唤醒后由补查恢复，撤回补充授权后重试同一命令需重新验证。与原版 PDF 分开验证 TXT 条款中的补充更正，重生成和跨分支计量另跑[复用专项](Gateway/FileRegenerationBrowserTests.cs)。[验收记录](../../../../../docs/ai/assistant/changes/0095-milestone-t16.md)限定首批用途和格式。

### 两个受控目录的超温统计

按指定文本版本问答准备 Chrome、Docker、开发 HTTPS 证书与 SSO、IAM Admin、File Admin、助手产物。使用 Node.js 24.19.0、pnpm 10.33.4 在 nodejs 目录执行 `pnpm install --offline --frozen-lockfile` 和 `pnpm build`。在 aspnet-core 目录运行独立专项。

```bash
export DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1
project=modules/iam/test/Nexus.Iam.IntegrationTests
dotnet build "$project" -m:1
python3 "$project/Manifests/check_assistant_scopes.py"
dotnet test "$project" --no-build -m:1 --filter FullyQualifiedName~Gateway.StatisticsBrowserTests
```

[浏览器测试](Gateway/StatisticsBrowserTests.cs)从真实 SSO 登录后的助手页面发起同源 POST。独立 [Node 测试宿主](../../../../../nodejs/services/ai-api/test/statistics-host.mjs)按 alice 与合成库 controlled-csv 注入受信目录，站点、委派和 File 数据均走 HTTPS。测试进程仅通过标准输入交付凭据。File 的普通上传只接受新文件，使用 [File 自有夹具](../../../file/test/Nexus.File.IntegrationTests/Fixtures/VersionPublication.cs)在隔离数据库建立真实目录与手动来源、将预上传样本发布为下一版。仅目录中的两个样本有统计许可。核对 [B 的边界及证据](../../../../../docs/ai/assistant/changes/0109-40-real.md)。不得连接共享环境。
