# Nexus.EntityFrameworkCore.PostgreSql

在 EF 项目引用本项目并在模块的 `[DependsOn]` 加入 [NexusEntityFrameworkCorePostgreSqlModule](NexusEntityFrameworkCorePostgreSqlModule.cs)。它加载通用 EF 和 ABP PostgreSQL 模块，为 [AddNexusDbContext](../Nexus.EntityFrameworkCore/Registration/NexusDbContextServiceCollectionExtensions.cs) 提供 PostgreSQL 配置。宿主按 ABP 约定提供 `ConnectionStrings__Default` 或上下文对应的命名连接。沿用 ABP 的连接和工作单元，启动时不执行迁移。

只为显式接入的上下文配置提供程序。其他模块已有的上下文仍由所属模块自行配置。首期只验证 PostgreSQL。如需覆盖单个上下文，用 ABP 的 `AbpDbContextOptions.Configure<TContext>`，覆盖时保留工作单元内的连接。

在 aspnet-core 下运行 `dotnet test framework/test/Nexus.EntityFrameworkCore.Tests`，需 Docker。参见[标准仓储接入](../Nexus.EntityFrameworkCore/README.md)和 [IAM 实例](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md)。

## 设计时

在模块的 IDesignTimeDbContextFactory 中使用 [`PostgreSqlOptions.ForDesignTime<TContext>()`](Configuration/PostgreSqlOptions.cs)，无需启动宿主或读取连接串。与运行时共享 SplitQuery 设置，运行时连接仍由 ABP 提供。示例见 [IamDbContextFactory](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/Data/IamDbContextFactory.cs)。

## 数据库错误

[PostgreSqlErrors.Classify](Diagnostics/PostgreSqlErrors.cs) 沿 InnerException 识别 EF 与 ABP 的乐观并发异常、PostgreSQL 唯一约束、外键、非空、死锁、连接及服务不可用错误。驱动连接失败使用 Npgsql 的瞬时故障标志。未识别时返回 Unknown，不匹配消息文本，不修改原异常，也不自动重试。

由模块按场景选择需要转换的错误并保留原异常作为内层异常。参见 [IAM 唯一冲突转换](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/Interceptors/UniqueConstraintInterceptor.cs)和[分类测试](../../test/Nexus.EntityFrameworkCore.Tests/Diagnostics/PostgreSqlErrorTests.cs)。协议层决定响应状态。
