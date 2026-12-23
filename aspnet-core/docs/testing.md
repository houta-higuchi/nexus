# .NET 测试与架构检查

[开发入口](../AGENTS.md) · [项目结构](project-structure.md) · [编码约定](coding-conventions.md)

## 按测试对象选择项目

业务模块在 `modules/<module>/test/` 下按需选择以下项目，前缀为模块名，如 `Nexus.Iam`。测试项目名描述对象，验收分类遵循[仓库规则](../../AGENTS.md#8-构建测试与验证)。

| 项目后缀 | 责任 | 文件示例 |
| --- | --- | --- |
| TestBase | 共享装配、作用域和夹具，作为类库由消费方测试验证 | `Fixtures/ModuleFixture.cs` |
| Domain.Tests | 实体、值对象、策略与领域服务 | `Authentication/PasswordPolicyTests.cs` |
| Application.Tests | 用例、契约、授权、校验和映射 | `Users/UserMapperTests.cs` |
| EntityFrameworkCore.Tests | 实体配置、仓储、事务及数据库约束 | `Sessions/SessionRepositoryTests.cs` |
| IntegrationTests | HTTP、真实宿主、跨组件流程、浏览器集成及架构检查 | `Users/UserManagementTests.cs`、`Users/UserBrowserTests.cs` |

分层测试镜像业务名称，文件多时再细分职责。集成测试按业务场景分组，浏览器和 HTTP 测试同目录。跨场景装配、数据和架构检查分别放 Fixtures、TestData 和 Architecture。需要独立运行或共享检查时再考虑 HttpApi.Tests 或 Architecture.Tests。技术项目的独立测试目标路径见[目录规范](project-structure.md)。

## 验证选择

| 改动 | 优先验证 |
| --- | --- |
| 聚合、值对象、领域服务 | 单元测试覆盖业务不变量、边界值和非法状态转换 |
| 应用服务、HTTP 接口 | 通过 ABP 测试宿主验证权限、输入校验、响应契约和事务回滚 |
| EF Core、迁移 | 使用能体现目标数据库语义的集成测试验证约束、查询、并发和租户隔离 |
| 模块依赖、宿主装配 | 构建受影响项目，验证模块加载、依赖解析和宿主启动 |

在包含 `Nexus.slnx` 的工作树中从 `aspnet-core/` 执行。下列命令适用于 IAM 集成工程。先按该工程的 README 准备 .NET SDK 和 Docker，确认可运行隔离的 PostgreSQL、Redis 容器。其他工程优先使用项目已配置的验证脚本。

```bash
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore
dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~IntegrationTests.Architecture
dotnet test Nexus.slnx --no-build
```

只对已构建且配置一致的测试项目使用 `--no-build`。默认测试会跳过需要浏览器的场景。完整 IAM 回归需按集成测试项目 README 准备前端产物、Chrome 和开发证书，再执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build -m:1`。交付时列出实际验证范围、结果和未验证项。缺少工程或必要环境时标明 `BLOCKED` 及原因，不能以构建成功代替测试通过。

## 已启用的架构检查

[IAM 集成工程](../modules/iam/test/Nexus.Iam.IntegrationTests/README.md) 包含下列检查。运行时从测试输出向上查找 Nexus.slnx 和源码。分层测试工程只需保留源码和项目文件，无需单独加载其构建产物。

- **Unit Test** 用 [StructureRuleTests](../modules/iam/test/Nexus.Iam.IntegrationTests/Architecture/StructureRuleTests.cs) 验证路径、公开顶级类型数量和文件名、命名空间、技术职责、特殊 HTTP 签名、生成文件、项目和模块依赖的正反例。可单独筛选 `FullyQualifiedName~StructureRuleTests`。
- **Static Analysis** 用 [ArchitectureTests](../modules/iam/test/Nexus.Iam.IntegrationTests/Architecture/ArchitectureTests.cs) 对照解决方案和四个工程目录。核对项目路径、项目引用、README、模块入口和本地模块依赖。检查模块入口时解析当前源码作用域中的特性及类型别名。生产项目与分层测试的模块依赖对照直接引用，集成测试可经宿主装配引用图内的模块。另以反射检查 IAM 六层的程序集、ABP 模块依赖和控制器实现。
- **Integration Test** 验证模块装配、DI 代理、映射器解析、远程描述、路由、授权、敏感字段和审计行为。数据库相关用例使用隔离的实际数据库环境。浏览器自动化归入集成测试。
- **Build Verification** 检查解决方案、工程引用、资源路径、生成器及受影响宿主的构建。迁移项目路径时同步验证脚本和发布入口。

### 源码和协议边界

路径检查覆盖根目录、禁用目录、领域职责和技术层分组。Roslyn 按 C# 声明检查文件范围命名空间、显式构造函数和属性、服务定位、公开类型独占同名文件，以及 Input、Dto、Repository 和 Controller 的层次和目录。构建输出、生成标记或生成后缀的源码、EF 迁移及模型快照除外。嵌套类型不计入顶级声明。宿主根目录 `Program.cs` 中声明 `static Main` 的实际入口类型可以沿用宿主名称，检查时以编译后程序集的 EntryPoint 确认。其他公开类型仍须与文件同名。

普通控制器须实现并注入同一远程应用服务契约。逐个检查公开操作，包括从基类继承的业务操作。标记为 `[NonAction]` 的方法、对象基础方法和释放资源的接口实现不作为操作检查。文件上传、流、文件结果和显式请求头绑定可以使用独立签名，仍须注入远程契约。同一控制器的普通方法继续对照契约。回调等其他协议差异按实际需求评审并补充正反例。

代码评审判断业务归属、领域规则位置、服务拆分、DTO 复用及抽象成本。评审不替代自动化验收。四类验证无法覆盖必需条件时，在测试设计阶段返回 `needs_input`。仅改文档时至少检查相对链接、目录结构和示例一致性。
