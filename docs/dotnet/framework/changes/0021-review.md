# 0021 首期双轴审查修复

## 背景与内容

结构收口 b067117、基线 ac45f34 和 19 验收均已集成，修复起点为 51ae579。[规格](../../../../.scratch/dotnet-framework/spec.md)要求兼容 IAM 与特殊宿主，普通 API 默认开启存活检查并按请求记录日志。本轮按双轴报告补齐未覆盖路径、修正规范偏差并删除确认重复。

## 变更范围与影响分析

涉及普通 Web、HTTP 发布、分页校验、Redis、IAM 用户并发与审计，以及对应架构规则和测试。复用已有工程与标准测试入口，无新增项目、包、包版本或跨业务模块依赖。
- [直接引用图](../../../../aspnet-core/docs/framework/dependency-graph.md) 已更新。Application.Contracts 复用 Domain.Shared 的纯 .NET 资源查找。HttpApi 复用 HttpClients 的故障判断。二者均无新的 ABP 模块依赖。
- Redis.Tests 引入 AspNetCore 模块，在普通宿主验证探针。AspNetCore.Tests、HttpClients.Tests、DataProtection.Tests 引用 TestBase 复用日志收集器。AspNetCore.Tests 显式加载 TestBase 模块，后两个纯测试项目只使用日志类型。
- 内部 DI 接入调整见 [Redis 说明](../../../../aspnet-core/framework/src/Nexus.Redis/README.md)。同步工厂无法为冷连接提供可取消的等待。BFF、探针与测试改用单例 RedisConnection.GetAsync 获取原生 IConnectionMultiplexer，原有命令、超时和重连配置继续生效。

## 不涉及范围

不改变已发布 API 形状、权限、凭证或票据协议，不改生产模型、迁移和快照，不更改部署、前端或扩展 P1/P2。全量复验由 19 验收在最终集成提交独立执行。

## 复现与验收

- IAM HTTP 与真实 PostgreSQL 触发用户状态写入冲突，核对管理 409、自助 412 和审计。
- 普通宿主 HTTP 验证依赖失败、真实超时、存活与就绪、请求语言、正常和异常的租户日志。启动入口验证可信指纹配置。真实 Redis 验证冷连接、取消和恢复。
- 架构正反例与真实发布、直接分页校验和 API 描述互证。构建、两套架构检查、受影响组件与 IAM 回归验证其他等价替换。

## Standards

两轴原审查均为静态核对，范围 ac45f34 到 51ae579，共 43 个提交和 396 个文件。位置按修复前版本列出，代码路径相对 aspnet-core，规格路径相对 .scratch/dotnet-framework。下列处置依据[编码约定](../../../../aspnet-core/docs/coding-conventions.md)、[栈内规则](../../../../aspnet-core/AGENTS.md)和[已批准设计](../../../../.scratch/dotnet-framework/design.md)。

### 规范及组件约定

1. **存活误执行依赖检查**。见 `framework/src/Nexus.AspNetCore/NexusAspNetCoreModule.cs:54`、`framework/src/Nexus.Redis/NexusRedisModule.cs:31–35`。默认健康检查不按标签隔离，与两个组件 README 第 13、15 行的边界冲突。已显式跳过存活端点的一切注册检查。由 `framework/test/Nexus.Redis.Tests/Connections/RedisTests.cs:97–110` 同时验证故障就绪与正常存活，保留 `framework/test/Nexus.AspNetCore.Tests/Hosting/HostTests.cs:24` 的环境差异。
2. **冷连接同步阻塞且取消不覆盖建连**。见 `framework/src/Nexus.Redis/NexusRedisModule.cs:27–29,39–45`、`HealthChecks/RedisHealthCheck.cs:19–22`。按编码约定第 44 行和 Q51，采用 ConnectAsync 与每次请求各自的 WaitAsync，失败后下一次重新连接，释放时等待已有建连完成。真实 Redis 暂停命令时，原探测取消等待超时，修改后另一探测仍能成功。独立覆盖首次鉴权失败后恢复和跨作用域复用。
3. **用户可见消息硬编码**。见 `framework/src/Nexus.Application.Contracts/Pagination/PageInput.cs:50–55`、`framework/src/Nexus.Application/Services/NexusReadOnlyAppService.cs:36`、`framework/src/Nexus.AspNetCore/Middleware/RequestExceptionMiddleware.cs:30–32`。按编码约定第 47 行和 Q48，分页与排序共用中英文资源，普通 API 从请求语言特性读取脱敏资源。测试覆盖英文、简体中文、异常响应和直接调用。
4. **Minimal API 绑定服务依赖**。见 `framework/test/Nexus.AspNetCore.Tests/Hosting/RequestTests.cs:33`、`modules/iam/test/Nexus.Iam.IntegrationTests/Authentication/AdminLoginTests.cs:43–44`。按 AGENTS 第 73 行改为作用域内 AuditProbe 和 RollbackProbe 构造注入，保留关联审计和请求回滚断言。
5. **创建与更新共用输入**。见 `framework/test/Nexus.HttpApi.Tests/Catalog/INoteAppService.cs:8`、`Catalog/NoteAppService.cs:34–38`、`Publication/PublicationTests.cs:57–64`。按编码约定第 71 行和 Q30，创建使用 CreateNoteInput.quantity，更新使用 UpdateNoteInput.adjustment。分别检查 HTTP 绑定和 API 描述。
6. **隐式构造函数**。按 AGENTS 第 69 行和编码约定第 41 行，已补齐 `framework/src/Nexus.AspNetCore/Options/NexusWebOptions.cs:3`、`framework/src/Nexus.HttpClients/Configuration/NexusHttpClientOptions.cs:3`、`framework/test/Nexus.HttpClients.Tests/Configuration/ClientTests.cs:10`、`Requests/OutboundTests.cs:10` 的显式构造。余下四个日志类随下述重复实现删除。原 `test/Nexus.Architecture.Tests/Rules/SourceRules.cs:43–44` 仅拦截主构造函数，本轮不扩展成全库历史整改。
7. **异步测试命名**。按 AGENTS 第 72 行和编码约定第 44 行，为本期新增的 46 个异步测试补 Async 后缀。保留原名称作为前缀，已核对历史工单 15、18 仍可按子串筛选，标准命令不变。

### 已确认的重复和标记处理

1. `framework/src/Nexus.HttpClients/Correlation/TrustedCorrelation.cs:11–12` 和 `framework/src/Nexus.AspNetCore/Middleware/RequestContextMiddleware.cs:65–66` 重复 32 位非空 GUID 校验。按 Q11，双方共用 TrustedCorrelation.IsValid，目标源和来源证书仍各自核验。
2. `modules/iam/src/Nexus.Iam.Application/Auditing/AdminSecurityLogContext.cs:7–10`、`AdminSecurityLogStore.cs:36–46` 分别读写布尔标记。按 Q14、Q35，在上下文内封装标记写入及消费，区分普通、成功、拒绝。成功随当前事务，拒绝单独保存，普通事件继续走 ABP 原路径。
3. `framework/test/Nexus.AspNetCore.Tests/Hosting/RequestTests.cs:114–128`、`framework/test/Nexus.DataProtection.Tests/Configuration/PersistedKeysTests.cs:68–81`、`framework/test/Nexus.HttpClients.Tests/Requests/OutboundTests.cs:105–125`、`modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/CorrelationTests.cs:196–236` 重复收集日志。按 Q13，统一到 [CapturedLogs](../../../../aspnet-core/framework/test/Nexus.TestBase/Logging/CapturedLogs.cs)，保留作用域、格式化消息、异常及原始结构化字段。网关仍核验 TraceId 与 SpanId 类型和值。

### 异步测试原位置

- `framework/test/Nexus.Application.Tests/Labels/LabelServiceTests.cs:55`
- `framework/test/Nexus.Application.Tests/Queries/PageTests.cs:16`
- `framework/test/Nexus.AspNetCore.Tests/Hosting/HostTests.cs:17`
- `framework/test/Nexus.AspNetCore.Tests/Hosting/RequestTests.cs:26,56,81`
- `framework/test/Nexus.BackgroundWorkers.Tests/Scheduling/PeriodicWorkerTests.cs:19,43,67,100`
- `framework/test/Nexus.DataProtection.Tests/Configuration/PersistedKeysTests.cs:20`
- `framework/test/Nexus.DataProtection.Tests/Configuration/RegistrationTests.cs:31`
- `framework/test/Nexus.EntityFrameworkCore.Tests/Registration/RepositoryTests.cs:19`
- `framework/test/Nexus.HttpApi.Tests/Publication/PublicationTests.cs:18,50,83`
- `framework/test/Nexus.HttpClients.Tests/Configuration/ClientTests.cs:33`
- `framework/test/Nexus.HttpClients.Tests/Requests/OutboundTests.cs:13,46,81`
- `framework/test/Nexus.Redis.Tests/Connections/RedisTests.cs:25,38,53,82,97`
- `framework/test/Nexus.Sample.IntegrationTests/Categories/CategoryTests.cs:18`
- `framework/test/Nexus.Sample.IntegrationTests/Products/ProductTests.cs:28,77,102`
- `framework/test/Nexus.Sample.IntegrationTests/SpecialQueries/ProductSearchTests.cs:20`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Auditing/AuditCleanupTests.cs:25`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Auditing/AuditTests.cs:56`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Bootstrap/ConcurrencyProtocolTests.cs:17`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/CorrelationTests.cs:34,75`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/DataProtectionTests.cs:30,86`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GatewayTests.cs:60`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/SiteSessionTests.cs:21`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/TicketRenewalTests.cs:35,67`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Pagination/PaginationTests.cs:24`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Roles/RoleTests.cs:240`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Sessions/DevicesTests.cs:20`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Sessions/DirectLogoutTests.cs:16`
- `modules/iam/test/Nexus.Iam.IntegrationTests/Sessions/SessionCreationTests.cs:16`

## Spec

1. **P2 管理状态冲突误报 400**。`spec.md:102`、`issues/08-ef-persistence.md:12` 要求覆盖 Identity 实际保存路径。`modules/iam/src/Nexus.Iam.Domain/Users/DomainServices/UserAccountManager.cs:59–74,135–136` 仅在资料保存识别 ConcurrencyFailure，状态操作经 `Nexus.Iam.Application/Errors/AdministrationResultMapper.cs:10–20`、`Nexus.Iam.HttpApi/Filters/AdminFilter.cs:77–88` 变为 InvalidUser。已复用 WriteSucceeded。真实 PostgreSQL 触发零行写入，管理资料、停用、删除均返回 409 和 ConcurrencyConflict，自助资料保持空 412，未产生停用或删除成功审计。
2. **P2 出站超时误报 500**。按 `design.md:88`、`framework/src/Nexus.HttpApi/README.md:26`，`framework/src/Nexus.HttpApi/Errors/NexusHttpStatusCodeFinder.cs:14–19` 和 `framework/src/Nexus.AspNetCore/Middleware/RequestExceptionMiddleware.cs:22–32` 共用依赖故障判定。原生 HttpClient.Timeout 产生的内层 TimeoutException 和普通端点的 HttpRequestException 均返回 503。单纯取消不归入依赖故障，特殊宿主协议保持原样。
3. **P2 存活误执行就绪**。按 `spec.md:89`、`design.md:91` 和 `framework/src/Nexus.AspNetCore/README.md:13`，与 Standards 第 1 项一并修复。同一宿主 Redis 不可达时 /health 200、/ready 503。
4. **P2 架构检查放行无路由契约**。按 `spec.md:73` 和 `issues/13-http-api.md:12`，`test/Nexus.Architecture.Tests/Rules/ControllerRules.cs:41–49` 改为与 `framework/src/Nexus.HttpApi/Registration/NexusControllerExtensions.cs:31–43` 共用判定。`PublicationRuleTests.cs:17,28–31,54–60` 将仅有 ReadAsync 的约定发布改为反例，加入具名标准只读正例和混入本地接口反例，保留显式控制器和互斥检查。
5. **P2 非法可信指纹静默失效**。按 `spec.md:70,109`、`design.md:149`，`framework/src/Nexus.AspNetCore/Middleware/RequestContextMiddleware.cs:25,59–62` 改用启动验证的选项。未配置仍自动生成，配置空串、非十六进制或长度错误阻止启动，只报告键名。合法证书及单头校验不变。
6. **P3 租户日志作用域错误**。按 `design.md:89`，`framework/src/Nexus.AspNetCore/NexusAspNetCoreModule.cs:41–50` 和 `Middleware/RequestContextMiddleware.cs:44–53` 在租户解析后、授权前通过作用域中间件保留租户值。正常与异常请求均在最终日志中携带请求租户。

## 最终实施结果

### 复现场景与调整

先按故障路径验证，再执行下方专项回归。证据目录统一为 `/private/tmp/nexus-fw-review.<后缀>`，测试产物包括 test.log 和 TRX。初次编译测试遇到的重复声明已删除，构建失败的轮次无 TRX。

- IAM 零行更新返回 400（jFizPnES），管理冲突转换后并发、登录回滚和审计专项 6 通过、2 项浏览器跳过（rFFJh9Wt）。
- Redis 故障使存活错误返回 503（krmScDx0），隔离后通过（T5Ybs19Y）。原同步冷连接取消等待超时（y7zGyT87）。引入普通宿主后测试装配未启用 Autofac，连接所有者未随宿主释放（BTS8vsB9）。测试改为与普通启动器一致的 UseAutofac 后原释放断言及所有者关闭均通过（2jj8Ws8P）。
- 分页英文失败（Y4U9Adej），资源接入后通过（uPfvKXzt）。非法指纹失败（Oo58f88H），租户日志正常与异常路径均缺少标识（YaF9TfGd）。启动测试用命令行显式传入空串，避免链式内存配置把空值当成未配置。普通宿主分别复现未选择中文和英文资源（YNAPyf2t、KscHrsdu），补齐默认语言后通过（FMHgIYTa）。
- 发布边界两项反例误放行（YPv1iNyu），共享判定后通过（IQqwe903）。普通 API 真实超时及非 MVC 故障均错误返回 500（m1l6SKp2），统一分类后通过（BKjmLEnS）。创建与编辑描述、绑定验证原先均失败（QvDFAHLh），拆分后通过（dZqCQRnj）。日志收集器先在 TestBase 单测验证（B4mGTN2u），再替换四个消费方。

### 专项验证

从 aspnet-core 执行，SDK 10.0.107，`DOTNET_PROCESSOR_COUNT=2`。还原和构建使用 `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`，44 项目，0 警告、0 错误（Z33WC3ga）。测试设 `Logging__LogLevel__Default=Warning`，执行 `dotnet test <工程> --no-build -m:1 --logger trx --results-directory "$out"`。下表的框架工程位于 framework/test，IAM 集成工程位于 modules/iam/test/Nexus.Iam.IntegrationTests。专项重叠，分行记录。

| 工程或筛选 | 通过 | 失败 | 跳过 | 后缀 |
|---|---:|---:|---:|---|
| test/Nexus.Architecture.Tests | 129 | 0 | 0 | 2i2pJrpt |
| IAM `--filter FullyQualifiedName~Architecture` | 5 | 0 | 0 | 3VJmZRjj |
| Nexus.Redis.Tests | 10 | 0 | 0 | C7jjAGww |
| Nexus.AspNetCore.Tests | 13 | 0 | 0 | dvyx12aH |
| Nexus.HttpApi.Tests | 15 | 0 | 0 | ChvIz2UZ |
| Nexus.HttpClients.Tests | 12 | 0 | 0 | MbaE36Lp |
| Nexus.DataProtection.Tests | 6 | 0 | 0 | gtrfj0Rv |
| Nexus.Application.Contracts.Tests | 22 | 0 | 0 | Tgb3Ddbh |
| Nexus.Application.Tests | 5 | 0 | 0 | nz9Mc95u |
| Nexus.TestBase.Tests | 5 | 0 | 0 | HhTQjrNC |
| IAM 联合专项 | 18 | 0 | 2 | Kji5yqLL |
| IAM 网关与续期复验 | 9 | 0 | 0 | SlwXlUtg |

IAM 联合专项使用 `--filter 'FullyQualifiedName~GatewayTests|FullyQualifiedName~TicketRenewalTests|FullyQualifiedName~CorrelationTests|FullyQualifiedName~ConcurrencyProtocolTests|FullyQualifiedName~AdminLoginTests|FullyQualifiedName~AuditTests|FullyQualifiedName~AdminDevicesTests'`。跳过项为 AdminLoginTests 和 AuditTests 各 1 项 BrowserFact，浏览器与发布验收由 19 独立执行。最后把新票据的剩余寿命计算放到取得连接之后，避免冷连接等待延长 TTL。重新构建 44 项目 0 警告、0 错误，按 `--filter 'FullyQualifiedName~TicketRenewalTests|FullyQualifiedName~GatewayTests'` 复验（SlwXlUtg）。

执行 `git diff --exit-code ac45f34 -- modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/` 确认生产迁移和快照无变化。仓库根目录执行 `python3 /private/tmp/nexus-fw-19.loEbnSj5/check.py`，97 份文档、954 处本地链接、38 个锚点、5 段快速入门代码和项目引用图通过。未修改 Program.cs、Nexus.slnx、公共构建配置或包版本。

### 集成后全量验收

[工单 19](../../../../.scratch/dotnet-framework/issues/19-acceptance.md#comments) 在独立工作树快进至 `0e9b69bdac681c58a8e4fee5c1540da8f93cb3cd`，同一版本执行以下各轮。目录统一为 `/private/tmp/nexus-fw-19.<后缀>`。SDK 10.0.107、Docker 20.10.14，沿用上述处理器数量、日志级别和标准 Testcontainers。各轮独立统计。

- **Build Verification** 在 aspnet-core 重新执行 `dotnet restore Nexus.slnx -m:1` 与 `dotnet build Nexus.slnx --no-restore -m:1`（e9JpLf3T）。44 个项目零警告、零错误。四个 Release 入口全部重新发布（mNpig1VZ），从发布目录启动（EvMrouNV）。Production 配置使用临时证书、隔离容器和回环随机端口。DbMigrator 连续两次退出 0。AuthServer 的发现文档与登录页、IAM API 未认证访问、IAM 与 File 两个网关的首页、匿名用户和交叉 Host 共 9 项 HTTPS 检查通过。原有 IAM 迁移与快照和 ac45f34 一致。
- **Static Analysis** 独立架构 129 项（VeoDJuUJ）、IAM 架构 5 项（2VraJIPa）、解决方案 ArchitectureTests 筛选 17 项（ezuOTrFU）全部通过。独立示例（VVy4PlBH）13 项通过，包括 8 项代码规则及反例和 5 项隔离 PostgreSQL 与 TestServer 验证。修复后的 44 个项目共声明 90 条直接项目引用，生产项目与示例的依赖图、快速入门 5 段代码均与源码一致。
- **Unit Test 与 Integration Test** 默认全量（sJPrU1V1）358 通过，0 失败，仅跳过 15 项浏览器测试。单独启用浏览器的全量（gx4MfPhH）373 通过，0 失败、0 跳过。两轮均为 19 份 TRX、同一组 373 个测试，IAM 测试串行无重叠。上一轮涉及驱动滞留的应用注册场景正常通过。此次启用浏览器后，专项曾跳过的管理员登录与个人审计场景均通过，全程未干预驱动或测试进程。
