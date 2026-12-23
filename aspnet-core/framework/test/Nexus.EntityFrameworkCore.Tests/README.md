# Nexus.EntityFrameworkCore.Tests

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.EntityFrameworkCore.Tests`。需要 Docker 和 postgres:16-alpine。独立测试不加载 IAM 或 Web 服务，不修改业务数据库。

- [模块入口](NexusEntityFrameworkCoreTestsModule.cs) 依赖 [Nexus.TestBase](../Nexus.TestBase/README.md) 及 PostgreSQL 模块。只注册一次 [ProductDbContext](Products/ProductDbContext.cs)。
- [RepositoryTests](Registration/RepositoryTests.cs) 用[隔离数据库](../Nexus.Integration.TestBase/README.md)建表，分别在两个工作单元写入和读取聚合，验证 DbSet 中的子实体不提供默认仓储。
- [PostgreSqlErrorTests](Diagnostics/PostgreSqlErrorTests.cs) 验证约束、并发、死锁、连接故障和未知错误的分类。仅执行此组可用 `--filter FullyQualifiedName~PostgreSqlErrorTests`，无需 Docker。
- [MappingTests](Registration/MappingTests.cs) 对比同一实体在两个上下文中的表名、列名与长度。表名后缀只出现一次，长度按显式优先级覆盖，列名由上下文最终决定。

建表仅用于本测试的临时库。正式迁移和 IAM 快照验证见 [IAM 持久化测试](../../../modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests/README.md)。
