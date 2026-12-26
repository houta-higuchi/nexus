# .NET 编码约定

[开发入口](../AGENTS.md) · [类型归属速查](project-structure.md) · [测试与检查](testing.md)

## 统一工程配置

| 文件 | 负责内容 |
| --- | --- |
| `global.json` | SDK 版本 |
| `Directory.Build.props` | 目标框架、可空类型、公共编译选项 |
| `Directory.Packages.props` | NuGet 版本集中管理，ABP 相关包保持一致 |
| `.editorconfig` | 格式、命名和静态分析规则 |
| `Directory.Build.targets` | 需要时增加统一构建检查 |
| `Nexus.slnx` | 解决方案组织，虚拟目录尽量对应物理目录 |

项目文件只声明所需依赖，特有配置说明理由。纯技术库和纯单元测试可省略模块入口。需要装配的项目直接继承 AbpModule。项目引用和 ABP 的 `[DependsOn]` 分别检查，确保直接使用的层有明确依赖。

## 领域服务和应用服务

依照 ABP [领域服务](https://abp.io/docs/latest/framework/architecture/domain-driven-design/domain-services)和[应用服务](https://abp.io/docs/latest/framework/architecture/domain-driven-design/application-services)的职责划分，按以下顺序决定代码位置。

1. 单个聚合或值对象能维护的约束由它自身维护。跨对象、需要仓储或外部领域能力的核心规则放入 Domain 的领域服务。例如登录锁定策略由 LoginAttempts 计算，LoginManager 负责认证和账号状态变更。
2. 领域服务按职责命名为 XxxManager 等，继承 DomainService 或实现 IDomainService。需要抽象时将接口也放在 Domain。使用领域对象、值对象、标识或领域结果，不依赖应用契约、DTO、HTTP、当前请求、EF 实现或上层服务。参与调用方的工作单元，不控制请求事务的提交。
3. 每个应用用例通过 Application.Contracts 的 IXxxAppService 与具名 DTO 定义。Application 中的 XxxAppService 继承 ApplicationService，通过构造函数注入依赖，使用可拦截的异步方法。负责调用者权限与归属、用例编排、事务边界、审计、结果映射。查询允许直接通过仓储投影。禁止对外暴露实体，禁止把核心规则复制到应用层或控制器。
4. 领域访问资格与调用者操作授权分开处理。例如账号锁定和应用准入属于领域规则，是否有权重置他人密码由应用服务检查。登录应用服务调用领域认证和会话管理，失败也要按原约定保存失败次数与审计。跨协议操作需要统一事务时，由外层适配器维持工作单元直到协议处理结束。
5. 控制器或宿主处理路由、Cookie、CSRF、OIDC 协议和 HTTP 状态。仅本地调用的应用服务在契约和实现上显式标记 [RemoteService(false)]，不生成控制器或代理。凭证禁止进入自动审计。公开服务遵循下文的控制器和 RPC 契约约定。
6. 评审时以领域测试覆盖规则及边界，用应用和集成测试覆盖权限、事务、审计与映射。架构测试检查程序集依赖、服务接口、模块装配以及本地契约未出现在远程 API 描述中。

## 用例示例

以“停用用户”为例，按以下职责定位改动和测试。

1. **契约**　在 Contracts 中表达用户 ID、必要的并发信息和返回结果。输入 DTO 只开放调用方可写字段，校验格式、长度和范围。
2. **授权**　按[统一授权接入指南](../../docs/iam/authorization/integration.md#新增或修改功能的接入示例)核对契约操作、实际路由、清单和执行器。应用服务入口独立校验操作及适用的租户、行与字段范围。仅有 `[Authorize]` 或网关放行不足以保护业务用例。匿名入口须明确用途。
3. **业务规则**　由聚合方法（如 `user.Disable()`）维护合法状态变化。涉及多个对象且无法自然归属某个实体的规则交给领域服务。避免让 DTO 映射直接改写受保护状态。
4. **应用服务**　通过仓储加载聚合、调用领域方法、按需持久化并返回 DTO。控制器只负责协议适配。使用 ABP 约定式控制器时，检查公开方法和路由，避免重复暴露或意外公开内部操作。
5. **验收**　覆盖允许停用、无权停用、重复请求以及并发修改时约定的行为。涉及会话失效等额外效果时，以已确认的业务规则为准。

## C# 与 ABP 实现约定

- 手写类型显式声明字段、属性访问器和构造函数。依赖使用 private readonly 字段，在普通构造函数中逐项赋值。字段初始化写全类型，禁止类主构造函数、位置记录、自动属性和表达式体属性。DTO、实体、宿主和测试遵循同一规则。保留框架生成的迁移及快照原貌。

- 类型和公开成员使用 PascalCase，参数与局部变量使用 camelCase，接口以 `I` 开头。遵循项目的可空引用类型设置，明确区分可缺省值和必填值。
- I/O 调用保持异步，异步方法以 `Async` 结尾，支持取消的调用链传递 `CancellationToken`。避免 `.Result`、`.Wait()` 和请求内未等待的后台任务。
- 所有 .NET 项目的服务依赖统一通过构造函数注入，优先使用 ABP 约定注册。禁止属性注入、业务方法注入以及在业务代码中通过 IServiceProvider、RequestServices 或 LazyServiceProvider 查找服务。Minimal API 路由只绑定请求数据和由框架创建的处理器。容器解析仅限启动入口创建根对象、测试装配及验证容器注册。单例不得捕获作用域内的 DbContext 或仓储。依赖动态代理拦截时，检查调用经过 DI 代理，类代理的目标方法可被重写。
- 普通实体优先注入 `IGuidGenerator`。业务时间使用 `TimeProvider.GetUtcNow()` 或与它共享 UTC 时钟的 ABP `IClock.Now`，见 [IAM 领域模块](../modules/iam/src/Nexus.Iam.Domain/README.md)。租户、用户和审计身份取自可信上下文，忽略客户端伪造的身份字段。
- 可预期的业务冲突使用带稳定错误码的 `BusinessException`，例如 `Nexus.Iam:UserAlreadyDisabled`。错误码集中声明，面向用户的消息走本地化。保留框架异常处理和授权语义。
- 使用结构化日志记录操作、关联标识和必要的业务 ID。禁止记录密码、令牌、Cookie、密钥或完整敏感请求体。凭据通过宿主配置或密钥服务注入。

## 数据访问与事务

- 优先使用 ABP 仓储。复杂查询可定义专用查询接口并由 EF Core 实现。不要把 `IQueryable` 暴露给 API 调用方。
- 列表在数据库端过滤、投影、稳定排序和分页。限制页大小，对外部排序字段使用允许列表。只读查询按需禁用跟踪，避免循环查询和无界加载。
- 用数据库唯一约束保护并发下的唯一性，按业务范围考虑租户和软删除。修改共享数据时明确并发冲突处理方式，避免静默覆盖。
- 保留 ABP 租户和软删除过滤器。确需跨租户或读取已删除数据时，先验证权限，限定切换作用域，并测试正常和异常退出后的隔离行为。
- 优先使用应用服务的约定工作单元。区分刷新数据与提交事务，避免每次仓储写入都设置 `autoSave: true`。后台任务等入口须确认工作单元和事务边界，避免长事务包含远程调用。
- 模型变更先定位实际迁移项目和启动项目，检查生成的迁移及快照。涉及删列、类型收窄或数据回填时说明兼容、备份和恢复方案。未经授权不更新共享数据库。

## 事件与外部集成

- 同一进程内的业务协作用本地事件。跨部署单元异步协作用 `IDistributedEventBus` 和独立、可版本化的事件契约，载荷只包含消费方需要的数据。
- 要求数据库写入与消息发布可靠衔接时，检查宿主实际启用的 Outbox、Inbox 和重试配置。消费者按消息标识或业务键实现幂等，覆盖重复投递与失败重试。
- 外部 API 调用明确超时、取消和失败处理。对可能产生重复业务效果的写操作，先设计幂等机制再启用重试。

参考 [ABP 领域驱动设计与分层](https://abp.io/docs/latest/framework/architecture/domain-driven-design)。具体 API 以目标项目引用的版本为准。

## 应用用例的拆分与复用

- 从聚合对应的服务开始。按调用者、权限、发布方式和独立流程拆分，如管理员的 UserAppService 与个人自助的 ProfileAppService。同一业务可有多个服务，无需按行数拆分或强制分离读写。
- 同一模块内默认避免应用服务互调。可复用查询提取到 Queries，流程提取到 Workflows，授权放 Authorization，核心规则交给领域对象或服务。复用完整用例时通过接口调用，确认没有循环，验证权限、审计、工作单元及失败语义。
- 输入按用例独立定义，创建、更新各用自己的 Input，输出用 Dto 后缀。输入与输出分离，含义和可见范围一致的输出可以复用。按页码查询的新列表使用 [PageInput 和 PageResultDto](../framework/src/Nexus.Application.Contracts/README.md)。已发布接口保留总数字段、页码语义和序列化格式，适配层可复用 PageInput.IsValidPage。
- Contracts 负责必填、长度、范围、格式和基本字段关系，优先使用 Data Annotations 与 ABP 验证。应用层处理上下文和复杂组合条件，必要时提取 Validators。状态变更、唯一性、密码策略等约束由领域层维护。不要为简单校验引入新的验证框架。

### 权限与准入

按[统一授权接入指南](../../docs/iam/authorization/integration.md#新增或修改功能的接入示例)核对当前执行器支持的主体和用途。新受控用例缺少计划时拒绝，不能复制存量未切换路径的空计划兼容逻辑或跨模块引用 IAM 内部服务。

权限名称和 PermissionDefinitionProvider 由 Contracts 发布。可在契约方法上用 [OperationPermission](../framework/src/Nexus.Application.Contracts/README.md#操作权限) 声明联合权限，由入口和应用层分别校验。角色约束与应用准入归 Domain。若领域规则需要共享标识，先明确其业务含义，由领域模型或 Domain.Shared 提供，禁止 Domain 反向引用 Contracts。初始化授权由 DbMigrator 等上层执行。迁移 IAM 时分别验证内置权限、动态应用准入标识和初始授权。

### 对象映射

新目录的列表与详情可复用 [Nexus.Application](../framework/src/Nexus.Application/README.md) 的强类型查询与只读服务。标准写入按需选择 CRUD 基类。复用时仍由业务模块实现操作授权、数据范围和聚合行为。复杂流程继续保留独立用例。

常规映射使用 Mapperly，应用服务通过构造函数注入 ABP 的模块级映射抽象，如 `IObjectMapper<NexusIamApplicationModule>`。在使用映射的项目中核实映射包、源生成器、模块注册和服务解析，不能以存在传递依赖推断配置已生效。详见 [ABP 对象映射](https://abp.io/docs/latest/framework/infrastructure/object-to-object-mapping)。

| 场景 | 做法 |
| --- | --- |
| 实体或投影转普通输出、DTO 间转换 | 在业务目录的 Mappings 定义可复用映射，检查只读属性、构造参数和可空值 |
| 数据库筛选、排序、分页 | 仓储先完成数据库端投影，应用层再构造输出 |
| 涉及时间、锁定状态、登录失败等计算或敏感数据 | 显式选择输出字段，允许手写。失败结果不能泄漏用户或会话标识 |
| 输入创建或更新实体 | 调用领域工厂、构造函数、聚合方法或领域服务，禁止直接覆盖受保护属性 |

## EF Core 装配与仓储

1. DbContext 保留 DbSet 和装配入口。ABP 基类只为调用时已在模型中的实体配置查询过滤器。直接声明 DbSet 的上下文先调用基类。涉及导入 Identity、权限等内置模块的上下文，先导入这些模型，再调用基类。随后应用业务映射和显式覆盖。参见 [IamDbContext](../modules/iam/src/Nexus.Iam.EntityFrameworkCore/Data/IamDbContext.cs)。
2. 独立的 `IEntityTypeConfiguration<T>` 用 [NexusConfiguration](../framework/src/Nexus.EntityFrameworkCore/README.md) 标注上下文，按需指定顺序，避免重复注册。ABP 内置模型的补充配置排在默认配置之后。检查索引、过滤条件、主键和并发标记。参见 [ABP EF Core 集成建议](https://github.com/abpframework/abp/blob/dev/docs/en/framework/architecture/best-practices/entity-framework-core-integration.md)。
3. 标准聚合优先复用 ABP 仓储。确有自定义需求才增加接口和 `EfCoreXxxRepository`，标准实现优先继承 EfCoreRepository。特殊查询可用专用接口。Application 可在工作单元内通过通用仓储组合提供程序无关的 LINQ，使用异步执行抽象。SQL、行锁和提供程序专用查询留在实现内。
4. 设计时工厂单独命名为 XxxDbContextFactory。模块维护迁移和快照，DbMigrator 调度执行。业务宿主不在启动时自动迁移数据库。

## HTTP 与应用契约

IAM 和特殊协议保留显式控制器。普通手写操作实现与注入同一个应用服务接口。沿用请求方法、路由、参数绑定和响应契约。RPC 使用可序列化的具名 DTO，禁止返回实体、匿名对象、元组或查询对象。新标准 CRUD 可以显式选择约定发布，禁止默认发布全部应用服务。同一操作只发布一次。本地服务在接口和实现上均标记 `[RemoteService(false)]`。

文件上传下载、流、响应头和回调等特殊协议可使用独立签名。仅在存在协议差异时增加 Request 或 Response，控制器完成转换后调用应用服务契约。`IFormFile` 和 `HttpContext` 留在 HTTP 适配层。迁移过滤器时保留身份、权限、拒绝审计、事务和错误转换的顺序，并验证应用层自身的授权。
