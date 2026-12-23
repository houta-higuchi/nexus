# Nexus Framework 详细设计与实施计划

[正式规格与验收场景](spec.md)

**设计已确认，代码待实施。** 首期用两个结果验收。普通 API 宿主不手写请求管道，符合约定的聚合在 EF Core 项目声明 DbSet 后，应用服务直接注入通用仓储。IAM 验证兼容性，隔离示例验证新模块开发成本。

[设计变更记录](../../docs/dotnet/framework/changes/0001-design.md) · [工程结构计划](../dotnet-structure/spec.md) · [长期文档](../../aspnet-core/docs/framework/README.md) · [验收规则](../../aspnet-core/docs/testing.md)

## 基线与范围

设计取样自 `dd271ca`，其中结构工单 05 已完成。当前 IAM 已有 `PageResultDto<T>`、`PageLimits`、分组错误码和 Application 层的 `BrowserInfo`，详见[现状记录](../../docs/iam/login/changes/0031-structure-contracts.md)。不要重复执行 06–10 的映射、权限、服务整理、路径迁移和检查任务。正式实施从这些任务完成并通过回归的集成版本开始。

| 现有入口 | Framework 接管 | 保留在调用方 |
|---|---|---|
| IAM Host、AuthServer 的 Program 和关联中间件 | 启动、默认管道、请求跟踪 | 认证方案、端点与事务例外 |
| IamDbContext、ConfigureIam、EF 仓储 | 注册、配置发现、符合约定的标准读写 | 模块映射、行锁、并发更新、索引 |
| UserAppService、AdminFilter | 分页、授权执行、错误转换和审计机制 | 操作权限、资源归属、拒绝事件与协议 |
| TicketCache、AuditCleanup、两个 HTTP 客户端 | Redis 连接、调度、HTTP 默认值 | 票据原子操作、留存策略、协议超时 |
| ModuleFixture、ArchitectureTests | 测试装配与通用规则 | IAM 流程、种子、API 兼容断言 |

## 首期组件清单

在 aspnet-core 下，生产技术项目放 framework/src，独立测试放 framework/test。现有业务模块保留 `modules/<module>/src` 和同级 test。普通模块模板沿用当前六层规范，裁剪层次按仓库评审流程处理。

| P0 能力 | 目标组件或位置 | 工单 |
|---|---|---|
| 测试与边界 | test/Nexus.Architecture.Tests、Nexus.TestBase | 01–03 |
| 纯技术与领域 | Nexus.Core、Nexus.Domain.Shared、Nexus.Domain | 04–05 |
| 契约与用例 | Nexus.Application.Contracts、Nexus.Application | 06、09–10 |
| 持久化 | Nexus.EntityFrameworkCore、Nexus.EntityFrameworkCore.PostgreSql | 07–08 |
| 服务接入 | Nexus.HttpClient、Nexus.AspNetCore、Nexus.HttpApi | 11–13 |
| 基础设施 | Nexus.Redis、Nexus.Bff、Nexus.DataProtection、Nexus.BackgroundWorkers | 14–16 |
| 整体验证 | 现有宿主与 IAM、隔离示例、文档 | 17–19 |

## 目标开发体验

以下 C# 片段是目标接口草案，具体签名以编译通过的示例为准。业务项目仍声明模块依赖、实体、授权和必要的数据库约束。

```csharp
// 普通宿主 Program.cs
await NexusApplication.RunAsync<ProductHttpApiHostModule>(args);

// EF Core 模块的 ConfigureServices
context.Services.AddNexusDbContext<ProductDbContext>();

// ProductDbContext 中显式声明聚合
public DbSet<Product> Products
{
    get { return Set<Product>(); }
}
```

```csharp
// 业务用例通过构造函数注入，查询由支持异步执行的抽象完成
public class ProductAppService : ApplicationService, IProductAppService
{
    private readonly IRepository<Product, Guid> products;

    public ProductAppService(IRepository<Product, Guid> products)
    {
        this.products = products;
    }
}
```

标准 CRUD 使用 `INexusCrudAppService` 和 `NexusCrudAppService` 或等价的现有能力。只读示例验证不产生写端点。新增一个标准聚合的持久化增量为一个实体文件、一处 DbSet 声明及生成并检查的迁移。额外约束才增加配置文件。手写专用仓储要说明无法由通用仓储表达的语义。

## 设计决策

每项编号对应评审结论。项目名表达职责，只有独立复用和测试价值成立时才建项目。产品行为以已发布契约和兼容性测试为准。

### 定位与接入

- **Q1** 通用技术价值决定归属。Q1.1 按技术能力划分。Q1.2 纯 .NET 实现可与 ABP 装配同项目，存在独立消费需求再拆分。Q1.3 一个使用者也可准入，须无业务依赖、有明确复用场景、可独立引入和测试。
- **Q2** 普通宿主引入模块获得默认管道，Options 覆盖，特殊宿主可自行启动。
- **Q3** 标准 CRUD 直接注入 ABP 通用接口，免写业务接口及 EF 实现。复杂持久化才定义专用接口。
- **Q4** Application 可在工作单元内编写提供程序无关的 LINQ，支持同模块关联、过滤、投影和分页。禁止引用 EF Core、泄露 IQueryable 或跨模块查表。
- **Q5** 统一实体能力，支持自然键与复合键。默认只为符合约定的聚合根注册仓储。
- **Q6** 管理型 CRUD 可选基类，复杂状态机和敏感写入保留显式用例。
- **Q7** 每项提取同步接入 IAM 或实际宿主。通过差异验证后删掉旧实现。

### Web 宿主

- **Q8** Nexus.AspNetCore 将启动器与管道装配分离。保留配置注入、测试宿主构建、初始化与释放入口，防止重复挂载。
- **Q9** 普通 API 默认顺序为关联 ID → 结构化请求日志 → 异常处理 → 本地化 → 路由 → 按需 CORS → 认证 → 按需租户 → 授权 → 审计和用例工作单元 → 端点。特殊宿主显式声明差异。
- **Q10** 优先使用既有生命周期。必要时开放路由前、认证前后、授权前后、端点前的扩展。网关来源校验先于静态资源，AuthServer 事务包住认证，通用异常捕获位于事务及网关专用异常处理外层。
- **Q11** Activity 的 TraceId/SpanId 对应整条追踪和单次调用。业务关联 ID 同步写入日志、ABP 审计上下文与单一 X-Correlation-Id 响应头。外部入口重新生成，只有能验证来源的内部链路可接收传播值，禁止仅凭头值判定可信。
- **Q12** 成功 DTO 原样返回。新普通 API 复用 ABP 错误结构，校验、未认证、拒绝、缺失、冲突、未知异常、依赖不可用分别以 400、401、403、404、409、500、503 为默认值。现有 204、空响应、409/412、OAuth、流、下载和网关 503 + no-store 优先遵循原协议。
- **Q13** 记录方法、路由模板、耗时、状态、服务、关联与追踪标识及可用的用户、租户标识。默认排除正文、Cookie、Authorization、密钥、原始查询串及敏感异常数据。
- **Q14** 普通查询非事务，写入按用例开启事务，异常回滚，避免重复开启。登录失败计数和拒绝审计按既有路径提交，登录提交后写 Cookie，网关默认无数据库工作单元。
- **Q15** 普通 API 默认获得日志、追踪、异常、校验、本地化、认证授权管道、审计、工作单元、基础健康检查及开发环境 OpenAPI。认证方案由宿主提供。跨域、多租户、限流、压缩、静态文件、缓存、消息、外部追踪导出和数据库探针按需启用。

### EF Core

- **Q16** 一次 AddNexusDbContext 注册上下文、默认仓储、工作单元与拦截器。提供程序由依赖模块配置，避免全局覆盖无关上下文。
- **Q17** 保留显式 DbSet 作为实体归属入口，不扫描整个 Domain 自动纳入所有类型。
- **Q18** 在指定程序集按上下文发现 IEntityTypeConfiguration。先基类及 ABP 模块默认映射，再业务配置，最后显式覆盖。存在顺序依赖时显式排序，避免依赖反射顺序。
- **Q19** Nexus.EntityFrameworkCore 负责通用装配和抽象，PostgreSql 组件负责 UseNpgsql、异常识别及提供程序特性。首期仅验证 PostgreSQL。
- **Q20** 遵循现有键、表名、审计、过滤、并发与时间映射。业务定义长度、精度、索引。去除 DbSet 或改基类引起的表名、额外列、比较语义变化均需阻止。
- **Q21** 复用 WhereIf、PageBy 与异步执行抽象，提供分页组合。先过滤，再计数，稳定排序含唯一兜底键，数据库端分页和投影，排序字段用白名单。
- **Q22** 专用仓储优先继承 EfCoreRepository，额外行为确认后再封装。行锁、原生 SQL、跨表优化、显式跟踪更新与无聚合根的专用查询留在 EF 项目。
- **Q23** 技术层识别唯一、外键、非空、并发、死锁和不可用，保留原始异常链，模块转换业务码，协议端决定状态。保留 IAM 与 Identity 多上下文覆盖，禁止在通用层引用 IAM 错误码。
- **Q24** 普通批量写复用现有仓储。条件更新及物理删除显式选择，记录过滤、审计、事件、并发和跟踪影响。禁止默认为所有实体开放物理删除。
- **Q25** 软删除和多租户按实体接口启用。仅授权的特例允许临时切换过滤器，并在作用域结束后恢复。
- **Q26** 复用设计时配置、工厂辅助、迁移执行与种子机制。模块拥有迁移与快照，DbMigrator 调度，业务宿主不自动迁移。

### 应用、契约与 API

- **Q27** Nexus.Application.Contracts 承载 DTO 和契约，Nexus.Application 提供用例通用能力，Nexus.HttpApi 管理协议适配，宿主管道由 Nexus.AspNetCore 负责。
- **Q28** 应用基类只增加可复用行为，保留构造注入，允许直接使用 ApplicationService。
- **Q29** 新接口默认 Page=1、PageSize=20、上限 100，Sorting 可选。输出 total/items，检查页码乘法溢出。保留 IAM 原有签名、固定 50/20 页大小及特定页码上限。
- **Q30** 单键直接传递，复杂查询、创建、修改和特殊动作分别使用具名 Input，输出使用 Dto，保留 CancellationToken。简单操作不造空类型。
- **Q31** Mapperly 和模块级 IObjectMapper 处理常规输出。复杂、敏感字段显式映射，大列表优先数据库投影。输入通过聚合构造或领域行为写入。
- **Q32** 契约负责必填、长度、格式，Framework 负责分页，Application 处理组合校验，Domain 维护不变量，数据库约束兜底。覆盖直接调用和 HTTP。
- **Q33** 权限要求只有一份定义，供 HTTP 和应用服务共同使用。直接调用必须授权，保留联合权限、资源归属、拒绝审计与默认拒绝。不得重复写审计。
- **Q34** 业务模块拥有权限名称和定义，推荐 模块.资源.操作，技术层注册发现，IAM 管理授权数据。既有 IAM.Users 等名称、准入及组合语义保持。
- **Q35** 分离请求日志、应用操作审计、安全事件。通用操作可声明，敏感字段默认排除，安全审计内容及特殊提交由业务管理。
- **Q36** 普通 CRUD 显式选择约定式发布，特殊 HTTP 与既有 IAM 保留手写控制器。禁止默认扫描并发布全部服务。本地接口与实现均标 RemoteService(false)，同一动作不能重复发布。
- **Q37** 提供标准和只读服务契约。列表、详情、权限、排序、过滤、映射和写流程可复用。复杂写操作保留必要领域钩子，只读无写路由。

### 领域与纯技术组件

- **Q38** Nexus.Domain.Shared 仅承载跨层共享定义。Domain 与 Application.Contracts 可引用它，契约不得引用领域实现。
- **Q39** 按需组合普通实体、聚合、创建或完整审计、扩展属性、软删除、租户与并发能力。保留 BusinessApplication 五字段相等性和 UnifiedSession 返回新实例的更新语义。
- **Q40** 普通实体优先可注入的 GUID 生成器，有序、随机及自然键按场景选择。令牌、验证码与密钥沿用专用安全随机机制。
- **Q41** TimeProvider 统一 UTC 时间来源并协调 ABP 时钟，支持替换测试时钟。领域方法可显式接收当前时间。
- **Q42** 错误码采用 Nexus:名称 或 Nexus.模块:名称，统一唯一性检查、参数、本地化和状态映射机制。模块持有业务码。
- **Q43** 普通业务错误使用 BusinessException，多种正常结果使用具名类型。保留 LoginOutcome、已有 UserResult 契约与按用例映射，不强制 Result<T>。
- **Q44** 值对象按组成值比较、创建时校验、默认不可变。只共享含义一致的技术类型，金额、邮箱、回调地址等规则由业务决定。
- **Q45** 实体和聚合维护内部规则，Manager 或 DomainService 负责复杂创建及跨聚合条件，应用层编排，仓储持久化。无替换需求不额外建接口。
- **Q46** 区分模块内部事件、同进程公开事件和跨进程集成事件。复用 ABP 事件机制。权限回收与撤销等强一致动作保留同步执行。可靠事件按 Q57 接入。
- **Q47** 默认分页等技术限制集中管理，可变参数使用 Options。密码、会话期限、特殊列表和业务字段约束归模块。
- **Q48** 统一资源注册、查找、参数化、回退和缺失检查，保留 IAM 中文资源，按需扩充语言。
- **Q49** Nexus.Core 保持轻量，可独立于 ABP、Web、EF 使用。浏览器识别只提取无 HTTP 依赖的解析，展示文案由消费者决定，避免 Application 引入 Web。

### 基础设施

- **Q50** 技术组件独立装配、独立配置和验证，按需引入，不建立全量聚合依赖。
- **Q51** Redis 统一连接生命周期、超时、重连、隔离、健康与监控。BFF 保留加密票据、索引、租约和条件更新，现有 Key 与 TTL 兼容。
- **Q52** P1 普通缓存复用强类型接口，统一序列化、环境与租户前缀、默认过期和覆盖。业务控制失效，安全状态不可静默降级。
- **Q53** P1 复用成熟分布式锁管理跨实例协调。数据库事务锁、行锁及 BFF 续期时对旧值和持有者的原子校验保持专用。
- **Q54** HttpClient 统一工厂、超时、连接、日志、脱敏与可信传播。重试仅显式选择幂等调用，凭证不向任意地址转发。保留 Issuer 10 秒和 logout 4 秒、禁止自动跳转和 Cookie。
- **Q55** P1 跨模块依赖公开契约，同进程本地调用，跨进程优先 ABP HTTP 代理。显式考虑网络失败、授权、超时和独立事务。
- **Q56** 后台持续任务、周期任务、异步作业选用已有机制。首期落实周期调度、独立作用域、可选工作单元、取消及失败日志。显式配置启动、周期、互斥和重试需求，不承诺集群只执行一次。
- **Q57** P2 首个可靠消息场景采用 RabbitMQ，规划路由、版本、关联、Outbox/Inbox、重试、死信、监控和业务幂等。提交后 HTTP 登出通知不具备可靠消息保证。
- **Q58** Data Protection 复用证书加载、密钥存储、配置验证、测试替换。保留 AuthServer 与网关各站点的应用隔离，协议签名和加密证书仍归认证模块。
- **Q59** P2 文件流、容器及提供程序归 BlobStoring，优先 ABP。文件归属、权限、版本、配额、分享等归 File 模块。
- **Q60** P2 Excel、PDF、图像、压缩随实际需求独立建设。流、格式、模板与行错误归技术层，导出权限和导入业务校验归业务。
- **Q61** 每个组件独立 Options，合理默认、配置文件、环境变量与代码覆盖，启动验证必需值。保留 ConnectionStrings 等标准节，Nexus 自有配置用 Nexus 前缀，敏感值外部提供。

### 工程治理

- **Q62** aspnet-core 下 framework、services、gateways 分 src/test，modules 按业务再分 src/test，工具放 tools。路径移动归结构工单 09。
- **Q63** 直接继承 AbpModule，通过 DependsOn 与扩展组合，避免空的分层基类。
- **Q64** 需要 ABP 装配的组件提供模块入口，纯库、分析器、生成器及纯单元测试可无 Module。按项目性质校验。
- **Q65** 应用、领域、仓储、映射和事件沿用约定注册，普通服务显式生命周期，多个实现显式选择。禁止无差别扫描与业务服务定位器。
- **Q66** 提取模块生命周期、容器、测试时钟、迁移及宿主辅助。按需拆分测试依赖，IAM 登录、权限、数据准备留在 IAM。
- **Q67** 通用规则进入 test/Nexus.Architecture.Tests，自动发现模块。IAM 专有流程、契约和宿主验收留在业务测试。
- **Q68** P1 用 Roslyn 逐步替代脆弱文本检查，验证正反例、排除生成件，先警告后收紧。保留程序集与运行时检查。
- **Q69** P1 优先 dotnet new nexus-module、nexus-host，按需增加 nexus-framework。模板生成引用、入口、测试与 README，配套工具注册解决方案，验收生成、构建、启动和测试。
- **Q70** P1 功能模板从 nexus-crud 开始，按需扩展 entity、app-service、repository。预览增量，检查冲突，禁止覆盖已有业务代码。
- **Q71** 常规映射复用 Mapperly。其他 Source Generator 只在维护成本或性能数据证明必要时引入。
- **Q72** 继续使用 global.json、Directory.Build.props、Directory.Packages.props 和 ProjectReference，保留技术栈版本。独立发布需求出现后再决定 NuGet 分发。
- **Q73** 每个组件 README 写明职责、接入、默认值、配置、示例、扩展、限制和测试。长期入口随实际实现更新。

### 实施与验收

- **Q74** 与 dotnet-structure 分开管理，实施前核对其最终提交和实际测试记录。
- **Q75** 先锁定行为，再提取、独测、接入、复验，最后删除重复实现。每项可独立回退。
- **Q76** 路由、绑定、DTO、状态与错误码、权限、数据模型、历史迁移、OAuth/OIDC、会话、事务、票据及部署保持兼容。新增可信关联传播单独测，任何破坏性变化另行评审。
- **Q77** 测试目录中使用 Product 和 Category 验证普通开发体验，不部署商品业务。
- **Q78** P0 完成以下工单，P1 与 P2 只记录触发条件及边界，见后续计划。
- **Q79** 依赖满足后独立工作树并行开发，隔离共享文件冲突，每单验证、提交、集成、复验。
- **Q80** 使用 Unit Test、Integration Test、Static Analysis、Build Verification，记录实际命令与未覆盖项。完整收口含浏览器与发布。
- **Q81** 交付规格、工单与长期文档规划。此次仅设计，代码待单独启动。

## P0 工单与并行顺序

所有入口名按取样版本记录，路径以实施时 Nexus.slnx 为准。编号仅表示本计划内的依赖，外部结构验收由 01 检查。ready-for-agent 表示范围可执行，前置工单完成和设计评审仍须核实。

| 工单 | 前置 | 主决策 |
|---|---|---|
| [01 冻结结构重构后的兼容基线](issues/01-baseline.md) | 无 | Q74–76 |
| [02 独立通用架构检查](issues/02-architecture.md) | 01 | Q62–65、67、72 |
| [03 提取通用测试装配和容器](issues/03-test-base.md) | 02 | Q66 |
| [04 统一时间、ID 和纯技术解析](issues/04-core.md) | 02 | Q40–41、47、49、61 |
| [05 领域约定、错误与本地化](issues/05-domain.md) | 03、04 | Q38–39、42–48 |
| [06 通用分页契约与参数校验](issues/06-contracts.md) | 05 | Q27、29–30、32、47 |
| [07 通用 DbContext、仓储与映射发现](issues/07-ef-registration.md) | 05 | Q3、5、16–20、22、25 |
| [08 持久化异常、事务与迁移](issues/08-ef-persistence.md) | 07 | Q23–26、39 |
| [09 应用服务、查询与输出映射](issues/09-application.md) | 06、07 | Q4、21、27–28、31、37 |
| [10 统一授权元数据与操作审计](issues/10-authorization.md) | 09 | Q33–35、43 |
| [11 统一出站 HTTP 客户端](issues/11-http-client.md) | 03、04 | Q11、54、61 |
| [12 宿主启动与默认请求管道](issues/12-web-pipeline.md) | 05、11 | Q2、8–15 |
| [13 HTTP 发布、错误与契约边界](issues/13-http-api.md) | 08、10、12 | Q12、27、33、36–37 |
| [14 Redis 连接与 BFF 接入](issues/14-redis.md) | 03、04 | Q51、53、61 |
| [15 统一 Data Protection 装配](issues/15-data-protection.md) | 03、04 | Q58、61 |
| [16 周期任务与审计清理迁移](issues/16-workers.md) | 05 | Q56、61 |
| [17 IAM 与宿主联合兼容性复验](issues/17-iam-integration.md) | 13、14、15、16 | Q7、14、23、33、35、75–76 |
| [18 独立 Product 与 Category 开发体验验收](issues/18-sample.md) | 13 | Q3、6、17、21、31、36–37、77 |
| [19 首期全量回归与文档收口](issues/19-acceptance.md) | 17、18 | Q73、78–81 |

### 每单交付约定

1. 在 `nexus-worktrees/dotnet-framework-NN` 按[仓库规范](../../AGENTS.md)隔离实施。按[本地工单规范](../../docs/agents/issue-tracker.md)记录前置 SHA、行为基线、变更范围和依赖影响。01 留存结构集成版本。后续按前置集成提交建立工作树。
2. 以能力为单位先测再提取，框架独测后立即验证实际消费方，等价替换后移除旧实现。涉及已发布契约或持久化变化时暂停该变化单独评审。01、02 完成后，03/04 可并行。满足依赖的 11、14、15 可独立开始。12、14、15 都可能触及 Program.cs，集成负责人串行合并注册改动，逐次验证。
3. 每单列出新增项目、包和模块依赖。集成负责人协调 Nexus.slnx、Directory.Packages.props、公共构建文件和规则表，避免覆盖并行改动。每单独立提交，合并后复验。回退按逆依赖顺序撤回对应提交，保留其他工单成果和历史迁移。
4. 同步组件 README、实际用例和受影响的现行文档。Comments 回填变更记录、命令、通过/失败/跳过数、产物位置和偏差。缺依赖记 BLOCKED。必要验收无法用四类验证覆盖则标 needs_input 并说明。未验证的框保持未勾选。

### 最终复验

在 aspnet-core 下按[集成测试说明](../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)准备隔离 PostgreSQL、Redis、开发证书、前端产物及 Chrome。先记录 SDK 与当前 SHA。以下为计划命令，尚未执行。

```sh
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore
dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~ArchitectureTests
dotnet test Nexus.slnx --no-build
NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build -- xunit.parallelizeTestCollections=false
```

按实际路径逐个执行 `dotnet publish <宿主.csproj> -c Release`，覆盖 IAM API、AuthServer、WebGateway、DbMigrator。验证发布产物启动、迁移入口、两站点隔离、真实浏览器流程和测试资源加载。普通测试默认跳过浏览器，不等于完整验收。开发成本同时检查示例文件清单与端到端行为。

## 后续建设条件

| 梯次 | 触发点 | 交付边界与验证 |
|---|---|---|
| P1 模板与脚手架 | 示例和公开装配接口稳定 | 生成模块、宿主、CRUD，验证构建、运行、重复执行与冲突预览 |
| P1 Analyzer | 架构规则已有正反例 | 先在存量工程评估诊断，排除迁移和生成文件，监测误报 |
| P1 缓存与锁 | 首个普通缓存或跨实例协调场景 | 真实 Redis 验证隔离、超时、失效、竞争与降级 |
| P1 代理 | 业务模块需要切换部署位置 | 对照本地和 HTTP 行为，验证授权、超时及网络失败 |
| P2 可靠事件 | 有必须可靠投递的跨服务用例 | RabbitMQ 与事务消息，验证崩溃恢复、重复消费、重试与死信 |
| P2 文件和文档 | File 或首个实际导入导出需求 | 按流、格式和存储适配器测试，业务权限与配额独立验收 |

## 不涉及范围

本次设计不改生产代码、前端、数据库、权限、部署或现有工单。P0 不升级技术栈、不发布内部包、不搭建通用代码生成器、不提前创建 P1/P2 空项目。框架工程与业务模块均不依赖测试示例。
