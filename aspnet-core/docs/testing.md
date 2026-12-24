# .NET 测试与架构检查

[开发入口](../AGENTS.md) · [项目结构](project-structure.md) · [编码约定](coding-conventions.md)

## 按测试对象选择项目

业务模块在 `modules/<module>/test/` 下按需选择以下项目，前缀为模块名，如 `Nexus.Iam`。测试项目名描述对象，验收分类遵循[仓库规则](../../AGENTS.md#8-构建测试与验证)。

| 项目后缀 | 责任 | 文件示例 |
| --- | --- | --- |
| TestBase | 业务模块有共享数据或业务夹具时按需建立 | `Fixtures/IdentityFixture.cs` |
| Domain.Tests | 实体、值对象、策略与领域服务 | `Authentication/PasswordPolicyTests.cs` |
| Application.Tests | 用例、契约、授权、校验和映射 | `Users/UserMapperTests.cs` |
| EntityFrameworkCore.Tests | 实体配置、仓储、事务及数据库约束 | `Sessions/SessionRepositoryTests.cs` |
| IntegrationTests | HTTP、真实宿主、跨组件流程、浏览器集成及架构检查 | `Users/UserManagementTests.cs`、`Users/UserBrowserTests.cs` |

分层测试镜像业务名称，文件多时再细分职责。集成测试按业务场景分组，浏览器和 HTTP 测试同目录。跨场景装配、数据和架构检查分别放 Fixtures、TestData 和 Architecture。跨项目检查在 [Nexus.Architecture.Tests](../test/Nexus.Architecture.Tests/README.md)，无需 Docker。技术项目的独立测试目标路径见[目录规范](project-structure.md)。

通用装配在 framework/test 下。用 [Nexus.TestBase](../framework/test/Nexus.TestBase/README.md) 启动 ABP 模块、替换配置或时钟。需要真实数据库、缓存或 Web 宿主的测试另引 [Nexus.Integration.TestBase](../framework/test/Nexus.Integration.TestBase/README.md)，每个用例独立创建和释放资源。IAM 的登录、业务权限和种子仍在 IAM 集成测试内。

## 验证选择

| 改动 | 优先验证 |
| --- | --- |
| 聚合、值对象、领域服务 | 单元测试覆盖业务不变量、边界值和非法状态转换 |
| 应用服务、HTTP 接口 | 通过 ABP 测试宿主验证权限、输入校验、响应契约和事务回滚 |
| EF Core、迁移 | 使用能体现目标数据库语义的集成测试验证约束、查询、并发和租户隔离 |
| 模块依赖、宿主装配 | 构建受影响项目，验证模块加载、依赖解析和宿主启动 |

在包含 `Nexus.slnx` 的工作树中从 `aspnet-core/` 执行。下列命令适用于 IAM 集成工程。先按[集成工程说明](../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)准备 .NET SDK 和本机 Docker，确认可运行隔离的 PostgreSQL、Redis 和 `nacos/nacos-server:v3.2.4` 容器。为避免覆盖测试文档，运行前清除环境变量 `Audit__RetentionDays`。其他工程优先使用项目已配置的验证脚本。

```bash
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter FullyQualifiedName~Architecture
dotnet test Nexus.slnx --no-build
```

只对已构建且配置一致的测试项目使用 `--no-build`。默认测试会跳过需要浏览器的场景。完整 IAM 回归需按集成测试项目 README 准备前端产物、Chrome 和开发证书，再执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build -m:1`。交付时列出实际验证范围、结果和未验证项。缺少工程或必要环境时标明 `BLOCKED` 及原因，不能以构建成功代替测试通过。

### Nacos 启动配置

在 `aspnet-core/` 下构建后执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~Nacos|FullyQualifiedName~IntegrationTests.Architecture'`。受控 HTTP 端点验证禁用、覆盖顺序、超时、取消、代理和敏感日志。真实服务测试使用临时身份与回环端口，在 IAM API 宿主内验证权限、资源定位、审计清理与重启行为。发布和浏览器产物检查见[配置中心部署说明](../../docs/framework/configuration-center/deployment.md#自动化验证)。

### 监测出口

在 `aspnet-core/` 执行 `dotnet test framework/test/Nexus.Observability.Tests` 和 `dotnet test framework/test/Nexus.AspNetCore.Tests`。验证启动快照、开关、原生诊断源、OTLP 两种协议、出口白名单与同进程多宿主。测试按用例启动[隔离接收端](../framework/test/Nexus.Integration.TestBase/README.md#otlp-接收端)，不连接外部监测服务。架构测试检查监测依赖边界及项目引用环。

## 已启用的架构检查

[通用架构检查](../test/Nexus.Architecture.Tests/README.md) 从测试输出向上查找 Nexus.slnx 和源码，自动引用生产项目进行反射检查。[IAM 集成工程](../modules/iam/test/Nexus.Iam.IntegrationTests/README.md) 保留六层必需依赖、权限名称、显式控制器、容器解析与真实 API 描述验收。

- **Unit Test** 用 [StructureRuleTests](../test/Nexus.Architecture.Tests/Rules/StructureRuleTests.cs)、[DependencyRuleTests](../test/Nexus.Architecture.Tests/Rules/DependencyRuleTests.cs) 和 [PublicationRuleTests](../test/Nexus.Architecture.Tests/Rules/PublicationRuleTests.cs) 验证源码、引用与发布规则的正反例。
- **Static Analysis** 用 [ArchitectureTests](../test/Nexus.Architecture.Tests/Solution/ArchitectureTests.cs) 对照解决方案与 framework、gateways、modules、services、test。核对路径、项目引用、README、包、程序集引用和模块入口。对生产程序集的 ErrorCodes 类型检查错误码命名及重复声明。按[依赖方向](framework/dependency-graph.md)区分业务层、框架、宿主和测试。模块声明解析作用域内的类型与特性别名，只比对需要加载的本地模块。集成测试可通过宿主加载引用图内的模块。公开服务接口检查嵌套输入、返回值的实体和查询对象，以及显式控制器与约定声明的互斥。约定发布与运行时共享 [CanPublish](../framework/src/Nexus.HttpApi/Registration/NexusControllerExtensions.cs) 条件，要求具名应用契约继承标准只读或 CRUD 接口、具体实现直接启用远程服务且未实现禁用远程服务的接口。
- **Integration Test** 验证模块装配、DI 代理、映射器解析、远程描述、路由、授权、敏感字段和审计行为。[普通 HTTP 宿主](../framework/test/Nexus.HttpApi.Tests/README.md) 核对约定发布的实际路由与错误结构，IAM 单独核对显式控制器的每个契约动作只发布一次。数据库相关用例使用隔离的实际数据库环境。浏览器自动化归入集成测试。
- **Build Verification** 检查解决方案、工程引用、资源路径、生成器及受影响宿主的构建。迁移项目路径时同步验证脚本和发布入口。

### 源码和协议边界

路径检查覆盖根目录、禁用目录、领域职责和技术层分组。Roslyn 按 C# 声明检查文件范围命名空间、显式构造函数和属性、服务定位、公开类型独占同名文件，以及 Input、Dto、Repository 和 Controller 的层次和目录。构建输出、生成标记或生成后缀的源码、EF 迁移及模型快照除外。嵌套类型不计入顶级声明。宿主根目录 `Program.cs` 中声明 `static Main` 的实际入口类型可以沿用宿主名称，检查时以编译后程序集的 EntryPoint 确认。其他公开类型仍须与文件同名。

配置中心检查覆盖 Nacos 路径、根级和 `/api` 下的通用配置路由，以及 Minimal API 内联处理器直接通过 `IConfiguration` 参数按动态键取值或枚举配置的情况。允许 `/api/iam/config` 等业务路由。动态拼接路径、跨方法调用和固定键是否适合公开仍需评审，禁止向浏览器返回 Nacos 地址、凭据和原始文档。

普通控制器须实现并注入同一远程应用服务契约。逐个检查公开操作，包括从基类继承的业务操作。标记为 `[NonAction]` 的方法、对象基础方法和释放资源的接口实现不作为操作检查。文件上传、流、文件结果和显式请求头绑定可以使用独立签名，仍须注入远程契约。同一控制器的普通方法继续对照契约。回调等其他协议差异按实际需求评审并补充正反例。

代码评审判断业务归属、领域规则位置、服务拆分、DTO 复用及抽象成本。评审不替代自动化验收。四类验证无法覆盖必需条件时，在测试设计阶段返回 `needs_input`。仅改文档时至少检查相对链接、目录结构和示例一致性。
