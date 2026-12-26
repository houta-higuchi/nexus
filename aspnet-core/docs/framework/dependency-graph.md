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
| [File.Storage](../../../docs/file/architecture.md) | 仅本模块 Domain，封装 AWSSDK.S3 | 其他业务模块、应用实现及 EF Core |
| HttpApi | 应用契约与协议适配能力 | 业务实现及数据访问 |
| 宿主 | 所需实现、模块和运行时装配 | 业务规则、测试项目 |
| Framework 生产组件 | 职责所需的其他技术组件 | IAM 等业务项目、测试及示例 |

ProjectReference 解决编译引用，DependsOn 声明需要加载的模块。纯技术库可以没有 ABP 入口。通用规则按项目性质自动验证，业务测试继续检查运行时解析、代理和公开 API。

## 已接入的直接项目引用

从左列项目读取 ProjectReference，右列仅列直接项目依赖。无直接项目依赖的组件仍可能引用 NuGet 包或 .NET 共享框架。表中包含所有生产项目和[隔离样例](getting-started.md)。样例将各层放在同一个测试项目中，生产宿主不加载样例。

| 项目 | 直接引用 |
|---|---|
| [Nexus.Application](../../framework/src/Nexus.Application/Nexus.Application.csproj) | Nexus.Application.Contracts |
| [Nexus.Application.Contracts](../../framework/src/Nexus.Application.Contracts/Nexus.Application.Contracts.csproj) | Nexus.Domain.Shared |
| [Nexus.AspNetCore](../../framework/src/Nexus.AspNetCore/Nexus.AspNetCore.csproj) | Nexus.HttpClients, Nexus.Observability |
| [Nexus.BackgroundWorkers](../../framework/src/Nexus.BackgroundWorkers/Nexus.BackgroundWorkers.csproj) | Nexus.Observability |
| [Nexus.Bff](../../framework/src/Nexus.Bff/Nexus.Bff.csproj) | Nexus.HttpClients, Nexus.Redis |
| [Nexus.Configuration.Nacos](../../framework/src/Nexus.Configuration.Nacos/Nexus.Configuration.Nacos.csproj) | 无 |
| [Nexus.Core](../../framework/src/Nexus.Core/Nexus.Core.csproj) | 无 |
| [Nexus.DataProtection](../../framework/src/Nexus.DataProtection/Nexus.DataProtection.csproj) | 无 |
| [Nexus.Domain.Shared](../../framework/src/Nexus.Domain.Shared/Nexus.Domain.Shared.csproj) | 无 |
| [Nexus.EntityFrameworkCore](../../framework/src/Nexus.EntityFrameworkCore/Nexus.EntityFrameworkCore.csproj) | 无 |
| [Nexus.EntityFrameworkCore.PostgreSql](../../framework/src/Nexus.EntityFrameworkCore.PostgreSql/Nexus.EntityFrameworkCore.PostgreSql.csproj) | Nexus.EntityFrameworkCore |
| [Nexus.HttpApi](../../framework/src/Nexus.HttpApi/Nexus.HttpApi.csproj) | Nexus.Application.Contracts, Nexus.HttpClients |
| [Nexus.HttpClients](../../framework/src/Nexus.HttpClients/Nexus.HttpClients.csproj) | 无 |
| [Nexus.Observability](../../framework/src/Nexus.Observability/Nexus.Observability.csproj) | 无 |
| [Nexus.Redis](../../framework/src/Nexus.Redis/Nexus.Redis.csproj) | 无 |
| [Nexus.Sample.IntegrationTests](../../framework/test/Nexus.Sample.IntegrationTests/Nexus.Sample.IntegrationTests.csproj) | Nexus.Application, Nexus.Application.Contracts, Nexus.AspNetCore, Nexus.EntityFrameworkCore.PostgreSql, Nexus.HttpApi, Nexus.Integration.TestBase, Nexus.TestBase |
| [Nexus.WebGateway](../../gateways/src/Nexus.WebGateway/Nexus.WebGateway.csproj) | Nexus.AspNetCore, Nexus.Bff, Nexus.Configuration.Nacos, Nexus.DataProtection, Nexus.HttpClients |
| [Nexus.File.Application](../../modules/file/src/Nexus.File.Application/Nexus.File.Application.csproj) | Nexus.Application, Nexus.File.Application.Contracts, Nexus.File.Domain |
| [Nexus.File.Application.Contracts](../../modules/file/src/Nexus.File.Application.Contracts/Nexus.File.Application.Contracts.csproj) | Nexus.File.Domain.Shared |
| [Nexus.File.Domain](../../modules/file/src/Nexus.File.Domain/Nexus.File.Domain.csproj) | Nexus.File.Domain.Shared |
| [Nexus.File.Domain.Shared](../../modules/file/src/Nexus.File.Domain.Shared/Nexus.File.Domain.Shared.csproj) | 无 |
| [Nexus.File.EntityFrameworkCore](../../modules/file/src/Nexus.File.EntityFrameworkCore/Nexus.File.EntityFrameworkCore.csproj) | Nexus.EntityFrameworkCore.PostgreSql, Nexus.File.Domain |
| [Nexus.File.HttpApi](../../modules/file/src/Nexus.File.HttpApi/Nexus.File.HttpApi.csproj) | Nexus.File.Application.Contracts, Nexus.HttpApi |
| [Nexus.File.Storage](../../modules/file/src/Nexus.File.Storage/Nexus.File.Storage.csproj) | Nexus.File.Domain |
| [Nexus.Iam.Application](../../modules/iam/src/Nexus.Iam.Application/Nexus.Iam.Application.csproj) | Nexus.Application, Nexus.Application.Contracts, Nexus.Core, Nexus.Iam.Application.Contracts, Nexus.Iam.Domain |
| [Nexus.Iam.Application.Contracts](../../modules/iam/src/Nexus.Iam.Application.Contracts/Nexus.Iam.Application.Contracts.csproj) | Nexus.Application.Contracts, Nexus.Iam.Domain.Shared |
| [Nexus.Iam.Domain](../../modules/iam/src/Nexus.Iam.Domain/Nexus.Iam.Domain.csproj) | Nexus.Iam.Domain.Shared |
| [Nexus.Iam.Domain.Shared](../../modules/iam/src/Nexus.Iam.Domain.Shared/Nexus.Iam.Domain.Shared.csproj) | Nexus.Domain.Shared |
| [Nexus.Iam.EntityFrameworkCore](../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/Nexus.Iam.EntityFrameworkCore.csproj) | Nexus.EntityFrameworkCore.PostgreSql, Nexus.Iam.Domain |
| [Nexus.Iam.HttpApi](../../modules/iam/src/Nexus.Iam.HttpApi/Nexus.Iam.HttpApi.csproj) | Nexus.HttpApi, Nexus.Iam.Application.Contracts |
| [Nexus.AuthServer](../../services/src/Nexus.AuthServer/Nexus.AuthServer.csproj) | Nexus.AspNetCore, Nexus.Configuration.Nacos, Nexus.Core, Nexus.DataProtection, Nexus.HttpClients, Nexus.Iam.Application, Nexus.Iam.EntityFrameworkCore |
| [Nexus.DbMigrator](../../services/src/Nexus.DbMigrator/Nexus.DbMigrator.csproj) | Nexus.EntityFrameworkCore, Nexus.File.EntityFrameworkCore, Nexus.Iam.Application.Contracts, Nexus.Iam.EntityFrameworkCore |
| [Nexus.File.HttpApi.Host](../../services/src/Nexus.File.HttpApi.Host/Nexus.File.HttpApi.Host.csproj) | Nexus.AspNetCore, Nexus.Configuration.Nacos, Nexus.File.Application, Nexus.File.EntityFrameworkCore, Nexus.File.HttpApi, Nexus.File.Storage |
| [Nexus.File.Worker](../../services/src/Nexus.File.Worker/Nexus.File.Worker.csproj) | Nexus.BackgroundWorkers, Nexus.Configuration.Nacos, Nexus.File.Application, Nexus.File.EntityFrameworkCore, Nexus.File.Storage, Nexus.HttpClients, Nexus.Observability |
| [Nexus.Iam.HttpApi.Host](../../services/src/Nexus.Iam.HttpApi.Host/Nexus.Iam.HttpApi.Host.csproj) | Nexus.AspNetCore, Nexus.BackgroundWorkers, Nexus.Configuration.Nacos, Nexus.DataProtection, Nexus.HttpClients, Nexus.Iam.Application, Nexus.Iam.EntityFrameworkCore, Nexus.Iam.HttpApi |

## 自动检查

在 aspnet-core 下执行 `dotnet test test/Nexus.Architecture.Tests`，详见[检查范围](../testing.md)。业务分层依据 modules 下的项目确定。框架项目按完整项目名和技术职责组织命名空间，不套用 IAM 的实体、控制器或 DTO 目录。框架测试只引用技术项目和自有夹具。生产项目不得引用测试项目。

业务层与宿主均提供模块入口。纯技术库和纯测试可以没有模块入口。装配项目逐项声明需要加载的本地模块，直接引用的纯库不进入 DependsOn。集成测试可在宿主的传递依赖范围内选择要装配的模块。

现有 IAM 服务继续由手写控制器发布。检查约定发布时以服务实现上的显式 `[RemoteService(true)]` 声明为准，不允许同一契约另设手写控制器。继承的发布标记不生效。[Nexus.HttpApi](../../framework/src/Nexus.HttpApi/README.md) 按具名契约限制标准操作。[约定发布测试](../../framework/test/Nexus.HttpApi.Tests/Publication/PublicationTests.cs) 和 [IAM 宿主验收](../../modules/iam/test/Nexus.Iam.IntegrationTests/Architecture/ArchitectureTests.cs) 分别对照实际端点和 ABP API 描述。

[监测组件](../../framework/src/Nexus.Observability/README.md) 是独立技术库。业务模块只使用原生诊断源，不直接依赖采集项目、OpenTelemetry 或厂商 SDK。静态检查同时拒绝直接和间接项目引用环。
