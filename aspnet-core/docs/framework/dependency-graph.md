# 项目依赖方向

[返回入口](README.md) · [架构检查工单](../../../.scratch/dotnet-framework/issues/02-architecture.md)

下表描述允许的依赖方向，具体引用按需声明。当前编译关系以 [Nexus.slnx](../../Nexus.slnx) 和项目文件为准。

| 消费方 | 可引用 | 需阻止的依赖 |
|---|---|---|
| 纯技术 Core | .NET 和必要的纯技术库 | Web、EF、业务实现 |
| Domain.Shared | 轻量共享定义 | 领域实现、持久化 |
| Domain | 自身 Domain.Shared、相应领域基础能力 | HTTP、EF、其他模块内部实体 |
| Application.Contracts | 自身 Domain.Shared、公共契约能力 | 实体、DbContext、实现项目 |
| Application | 自身领域与契约、公共应用能力、其他模块发布的契约 | EF Core、Npgsql、其他模块的仓储 |
| EntityFrameworkCore | 自身领域、通用 EF 与对应提供程序 | Web 宿主、应用实现 |
| HttpApi | 应用契约与协议适配能力 | 业务实现及数据访问 |
| 宿主 | 所需实现、模块和运行时装配 | 业务规则、测试项目 |
| Framework 生产组件 | 职责所需的其他技术组件 | IAM 等业务项目、测试及示例 |

ProjectReference 解决编译引用，DependsOn 声明需要加载的模块。纯技术库可以没有 ABP 入口。通用规则按项目性质自动验证，业务测试继续检查运行时解析、代理和公开 API。

## 自动检查

在 aspnet-core 下执行 `dotnet test test/Nexus.Architecture.Tests`，详见[检查范围](../testing.md)。业务分层依据 modules 下的项目确定。框架项目按完整项目名和技术职责组织命名空间，不套用 IAM 的实体、控制器或 DTO 目录。框架测试只引用技术项目和自有夹具。生产项目不得引用测试项目。

业务层与宿主均提供模块入口。纯技术库和纯测试可以没有模块入口。装配项目逐项声明需要加载的本地模块，直接引用的纯库不进入 DependsOn。集成测试可在宿主的传递依赖范围内选择要装配的模块。

现有 IAM 服务继续由手写控制器发布。检查约定发布时以服务实现上的显式 `[RemoteService(true)]` 声明为准，不允许同一契约另设手写控制器。继承的发布标记不生效。[Nexus.HttpApi](../../framework/src/Nexus.HttpApi/README.md) 按具名契约限制标准操作。[约定发布测试](../../framework/test/Nexus.HttpApi.Tests/Publication/PublicationTests.cs) 和 [IAM 宿主验收](../../modules/iam/test/Nexus.Iam.IntegrationTests/Architecture/ArchitectureTests.cs) 分别对照实际端点和 ABP API 描述。
