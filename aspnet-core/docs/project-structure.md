# .NET 项目结构与类型归属

[开发入口](../AGENTS.md) · [编码约定](coding-conventions.md) · [测试与检查](testing.md)

先确定业务模块，再按类型的职责选择项目。下文使用 IAM 举例，路径相对各项目根目录。示例表示新代码的目标位置，已有工程分阶段迁移。定位现有实现时以当前工作树的解决方案和项目文件为准。

## 新增类型速查

以用户管理为例，项目列省略 `Nexus.Iam.`。沿同一行查找文件位置，沿各行可追踪同一业务跨层的实现。

| 我要新增什么 | 项目 | 文件示例 |
| --- | --- | --- |
| 跨层用户状态 | Domain.Shared | `Users/Enums/UserStatus.cs` |
| 共享字段长度 | Domain.Shared | `Users/Constants/UserConsts.cs` |
| 用户错误码 | Domain.Shared | `Errors/UserErrorCodes.cs` |
| 用户聚合根或实体 | Domain | `Users/Entities/User.cs` |
| 邮箱值对象 | Domain | `Users/ValueObjects/UserEmail.cs` |
| 用户领域服务 | Domain | `Users/DomainServices/UserAccountManager.cs` |
| 仓储接口 | Domain | `Users/Repositories/IUserDirectoryRepository.cs` |
| 应用服务接口 | Application.Contracts | `Users/IUserAppService.cs` |
| 创建用户的输入 | Application.Contracts | `Users/Inputs/CreateUserInput.cs` |
| 用户列表项 | Application.Contracts | `Users/Outputs/UserSummaryDto.cs` |
| 权限名称 | Application.Contracts | `Permissions/IamPermissions.cs` |
| 用例实现 | Application | `Users/UserAppService.cs` |
| Mapperly 映射 | Application | `Users/Mappings/UserToUserDtoMapper.cs` |
| 实体配置 | EntityFrameworkCore | `Configurations/Users/IdentityUserConfiguration.cs` |
| 仓储实现 | EntityFrameworkCore | `Repositories/Users/EfCoreUserDirectoryRepository.cs` |
| 显式控制器 | HttpApi | `Controllers/Users/UserController.cs` |
| 应用服务测试 | Application.Tests | `Users/UserAppServiceTests.cs` |

示例不要求替换已有 ABP Identity 模型或为每个类型创建新实现。

## 目录与文件

- 按稳定业务概念命名。业务对象用复数，如 `Users`、`Roles`、`Applications`。跨聚合且含义独立的能力可用 `Authentication`、`Auditing`。应用停用归入 Applications，普通操作不单设一级目录。同一概念跨层同名，缺少相应职责的层可省略。
- 业务项目先业务后职责，EF Core 和 HttpApi 先技术职责后业务。相对项目根通常两级，有独立子业务可到三级，例如 `Organizations/Departments/Entities/`。超过三级先评估归属。生成代码、迁移和静态资源可例外。
- 标准职责目录即使只有一个文件也创建，不预建空目录。应用服务及接口直接放在业务目录。每个手写公开顶级类型独占同名文件，私有嵌套类型可随外层类型。保留生成代码、EF 迁移及快照原貌。
- 项目根保留项目文件、README、模块入口、Program.cs 和必要配置。每个 ABP 项目提供独立的 `Nexus…Module.cs` 与 README。测试夹具也要归类。
- 禁止 `Misc`，默认禁止 `Common`、`Helpers`、`Utils`，避免笼统的 `Models`。先找业务归属，再检查框架已有能力。共享代码按具体职责放置，如 `Pagination`、`Validation`。扩展方法应明确扩展对象。跨项目调用本身不足以将类型放进 Domain.Shared 或 framework。

## 业务模块

生产项目在 `modules/<module>/src/`，测试在同级 `test/`。依赖边界见[分层表](../AGENTS.md#2-模块与分层)。以下目录均按需使用。

### Domain.Shared

仅放跨层共享的领域定义及模块错误码、本地化资源。

- `<业务>/Constants`、`<业务>/Enums` 放共享领域常量和枚举。例如登录结果枚举 LoginOutcome。密码长度与列表默认页大小分开，后者留在应用层。只在领域使用的枚举留在 Domain。
- `Errors` 中每个业务独立声明错误码，如 UserErrorCodes 和 RoleErrorCodes。模块通用错误使用 IamErrorCodes。迁移时保留已发布的字符串及本地化键。
- `Localization` 放资源标记类和资源文件。移动时检查嵌入资源名称与读取路径。
- 实体、仓储、服务、DTO、数据库配置、浏览器解析和通用工具不得进入本层。

### Domain

| 业务目录下的子目录 | 归属 |
| --- | --- |
| `Entities`、`ValueObjects` | 聚合根与普通实体同放 Entities，值对象单独归类 |
| `DomainServices`、`Policies` | 跨对象领域服务及其接口、可独立复用的业务策略 |
| `Repositories`、`ReadModels` | 仓储接口、仓储返回的查询投影，如 OnlineSession |
| `Results`、`Enums` | 领域执行结果和内部枚举，如 LoginResult、SessionState |
| `Specifications`、`Exceptions` | 领域规格、自定义领域异常 |
| `Events`、`EventHandlers` | 领域事件、维护领域规则的事件处理器 |

例如 LoginResult 可以持有领域对象。应用服务选择允许公开的字段生成 LoginResultDto。Domain 不建立 Dtos 目录。模块可独立初始化的基础数据放项目级 `Data`，需要权限契约或环境配置的初始化交给上层。

### Application.Contracts 与 Application

```text
Nexus.Iam.Application.Contracts/       Nexus.Iam.Application/
├── Users/                            ├── Users/
│   ├── IUserAppService.cs            │   ├── UserAppService.cs
│   ├── IProfileAppService.cs         │   ├── ProfileAppService.cs
│   ├── Inputs/                       │   ├── Mappings/
│   │   ├── CreateUserInput.cs        │   └── Validators/
│   │   └── UpdateUserInput.cs        ├── Authorization/
│   └── Outputs/                      └── Errors/
│       └── UserDto.cs
└── Permissions/
    ├── IamPermissions.cs
    └── IamPermissionDefinitionProvider.cs
```

- 输入用动词和对象命名，如 GetUserListInput。输出按业务含义命名，如 UserDetailDto、LoginResultDto。本地与远程服务按同一业务归类，不增设 Local、Remote 或 AppServices。
- `Mappings` 管理映射，`Validators` 放独立用例校验，`Queries` 编排可复用查询，`Workflows` 编排独立的多步骤用例。按需使用 `Authorization`、`EventHandlers`、`BackgroundJobs`、`Auditing` 和 `Errors`。任务参数默认随任务，跨层使用时另定契约。
- 单个业务专有组件放业务目录下。多个业务共享的应用职责可以提升到项目一级，如 `Errors/AdministrationResultMapper.cs` 将领域结果转换为应用异常。权限名称和 ABP 权限定义归 Contracts 的 `Permissions`，授权检查归 Application。领域准入规则的依赖见[编码约定](coding-conventions.md)。

### EntityFrameworkCore 与 HttpApi

| 项目 | 目录 | 放置内容 |
| --- | --- | --- |
| EF Core | `Data` | IamDbContext、IamDbContextFactory、IamDbContextModelBuilderExtensions 分文件 |
| EF Core | `Configurations/<业务>` | 每个需配置的实体独立一个 XxxConfiguration |
| EF Core | `Repositories/<业务>` | EfCoreXxxRepository |
| EF Core | `Interceptors`、`Migrations` | 数据库拦截器、模块迁移及模型快照 |
| HttpApi | `Controllers/<业务>` | XxxController |
| HttpApi | `Requests/<业务>`、`Responses/<业务>` | 仅协议专有的 XxxRequest、XxxResponse，如 UploadFileRequest |
| HttpApi | `Attributes`、`Filters` | 自定义特性、MVC 过滤器 |
| HttpApi | `ModelBinders`、`Converters` | HTTP 模型绑定、序列化转换 |

## 宿主、网关与技术组件

`services/`、`gateways/` 和 `framework/` 下的生产项目放在 `src/<项目>/`，独立测试按需放在 `test/<测试项目>/`。独立架构检查在 [test/Nexus.Architecture.Tests](../test/Nexus.Architecture.Tests/README.md)。纯技术库和纯单元测试可省略 ABP 入口，仍需 README 和职责目录。跨宿主的 IAM 场景测试保留在 `modules/iam/test/Nexus.Iam.IntegrationTests/`。移动时同步更新解决方案、项目引用、资源路径、启动和部署脚本、测试及文档链接。

| 项目 | 目录与职责 |
| --- | --- |
| Web 宿主 | `Configuration` 服务注册、认证、CORS 和 OpenAPI，`Middleware` 请求管道，`Options` 强类型配置，`HealthChecks` 健康检查，`Properties` 启动配置 |
| 后台执行 | 宿主在 `BackgroundServices` 定义任务，注册到 [Nexus.BackgroundWorkers](../framework/src/Nexus.BackgroundWorkers/README.md) 管理周期、作用域和工作单元。业务执行由应用服务或模块的 BackgroundJobs 承担 |
| AuthServer | 可增加 `Authentication`、`Logout`、`Profile` 组织协议端点与处理器，凭证和账号规则由模块处理 |
| DbMigrator | `Commands` 处理命令，`Migration` 调度各模块迁移，`Seeding` 负责环境和权限初始化 |
| WebGateway | 通用宿主目录之外按需使用 `Routing`、`Transforms`、`DataProtection`。站点差异优先配置，通用浏览器会话能力放 Nexus.Bff |
| Framework | 每项可复用技术能力独立成项目。Nexus.Bff 可按 `Authentication`、`Endpoints`、`Middleware`、`Options`、`Extensions` 组织 |

Program.cs 管理宿主创建、启动和关闭。根模块声明依赖、装配服务、初始化应用。简单配置留在模块入口，独立配置提取到 Configuration。一个宿主可装配多个模块。网关不访问业务数据库或决定业务授权。需要独立协议、部署或隔离时再评估拆分网关。

提取 framework 组件前确认跨模块或宿主复用、独立维护与测试价值，并评估 ABP 和 .NET 现有能力。禁止建立无明确边界的 Nexus.Common 或 Nexus.Shared。仅在替换实现或隔离依赖确有需要时拆分抽象项目。

## 命名空间

手写 C# 使用文件范围命名空间，顶级语句与生成代码除外。物理目录调整后按下表判断是否需要改名。

| 适用范围 | 规则 | 示例 |
| --- | --- | --- |
| Domain.Shared、Domain、Contracts、Application | 模块加业务名，省略 Entities、Inputs、Mappings 等技术目录 | `Nexus.Iam.Users` |
| 模块公共定义 | 模块根或明确的公共职责 | `Nexus.Iam`、`Nexus.Iam.Errors`、`Nexus.Iam.Localization`、`Nexus.Iam.Permissions` |
| EF Core、HttpApi | 项目标识加业务名，无业务归属时可用项目根 | `Nexus.Iam.EntityFrameworkCore.Users`、`Nexus.Iam.HttpApi.Users` |
| 宿主、网关、Framework、测试 | 完整项目名起步，加职责或业务 | `Nexus.Iam.HttpApi.Host.Middleware`、`Nexus.Bff.Authentication`、`Nexus.Iam.Domain.Tests.Users` |

多级业务目录保留各级业务名，只省略末尾的技术职责目录。例如 `Organizations/Departments/DepartmentAppService.cs` 和 `Organizations/Departments/Inputs/CreateDepartmentInput.cs` 均使用 `Nexus.Iam.Organizations.Departments`。同一业务的跨层类型共享命名空间时，仍由程序集引用约束依赖。修改公开类型全名之前检查客户端、反射、资源、持久化及 API 描述中的引用。
