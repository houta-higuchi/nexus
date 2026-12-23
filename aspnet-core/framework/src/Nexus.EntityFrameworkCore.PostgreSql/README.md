# Nexus.EntityFrameworkCore.PostgreSql

在 EF 项目引用本项目并在模块的 `[DependsOn]` 加入 [NexusEntityFrameworkCorePostgreSqlModule](NexusEntityFrameworkCorePostgreSqlModule.cs)。它加载通用 EF 和 ABP PostgreSQL 模块，为 [AddNexusDbContext](../Nexus.EntityFrameworkCore/Registration/NexusDbContextServiceCollectionExtensions.cs) 提供 PostgreSQL 配置。宿主按 ABP 约定提供 `ConnectionStrings__Default` 或上下文对应的命名连接。沿用 ABP 的连接和工作单元，启动时不执行迁移。

只为显式接入的上下文配置提供程序。其他模块已有的上下文仍由所属模块自行配置。首期只验证 PostgreSQL。如需覆盖单个上下文，用 ABP 的 `AbpDbContextOptions.Configure<TContext>`，覆盖时保留工作单元内的连接。

在 aspnet-core 下运行 `dotnet test framework/test/Nexus.EntityFrameworkCore.Tests`，需 Docker。参见[标准仓储接入](../Nexus.EntityFrameworkCore/README.md)和 [IAM 实例](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md)。
