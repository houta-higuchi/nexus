# Nexus.EntityFrameworkCore

为 ABP 模块装配上下文和默认仓储。首期使用 [PostgreSQL 提供程序](../Nexus.EntityFrameworkCore.PostgreSql/README.md)，该模块加载 [NexusEntityFrameworkCoreModule](NexusEntityFrameworkCoreModule.cs) 及 ABP EF Core 的工作单元支持。

## 注册与读写

在 EF 项目引用提供程序项目，声明 `[DependsOn(typeof(NexusEntityFrameworkCorePostgreSqlModule))]`。引入 `Nexus.EntityFrameworkCore.Registration` 后在 `ConfigureServices` 中注册一次。

```csharp
context.Services.AddNexusDbContext<ProductDbContext>();
```

[模块示例](../../test/Nexus.EntityFrameworkCore.Tests/NexusEntityFrameworkCoreTestsModule.cs) 使用 [ProductDbContext](../../test/Nexus.EntityFrameworkCore.Tests/Products/ProductDbContext.cs)。继承 `AbpDbContext<TContext>`，通过公开 `DbSet<Product>` 声明 [Product](../../test/Nexus.EntityFrameworkCore.Tests/Products/Product.cs)。应用层通过构造函数注入 `IRepository<Product, Guid>`，在工作单元内读写。

[注册入口](Registration/NexusDbContextServiceCollectionExtensions.cs) 沿用 ABP 默认仓储。只为显式 DbSet 中的聚合根提供默认仓储。键由领域实体声明，普通子实体和 POCO 没有默认仓储。软删除和租户过滤沿用 ABP 实体接口与作用域。可在注册回调中通过 ABP 的 AddRepository 指定特殊实现。行锁、条件写或不符合 ABP 实体约定的模型继续使用领域接口与专用仓储。

对已有 ABP 模块注册的上下文，只调用 `ConfigureNexusDbContext<TContext>()`，保持原仓储绑定。通过 `AbpDbContextOptions.PreConfigure<TContext>` 为指定上下文添加保存拦截器，参见 [IAM 注册](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/NexusIamEntityFrameworkCoreModule.cs)。

在 aspnet-core 下运行 `dotnet test framework/test/Nexus.EntityFrameworkCore.Tests`，见[测试说明](../../test/Nexus.EntityFrameworkCore.Tests/README.md)。

## 映射顺序

1. 对已声明的 DbSet，先调用基类的 OnModelCreating。若还要导入其他 ABP 模块的模型，在调用基类前导入，以便 ABP 注册查询过滤器。参见 [IamDbContext](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/Data/IamDbContext.cs)。
2. 引入 `Nexus.EntityFrameworkCore.Mapping`，调用 `builder.ApplyNexusConfigurations<ProductDbContext>()`。默认只看此上下文所在程序集，配置分开存放时传入对应程序集。
3. 在带无参构造函数的 `IEntityTypeConfiguration<Product>` 类上添加 `[NexusConfiguration<ProductDbContext>]`。独立配置的 order 默认 0，存在先后关系时显式指定，如 `[NexusConfiguration<ProductDbContext>(order: 10)]`。按数值从小到大应用，同级不应相互依赖。EF 同程序集内其他上下文的配置不会参与。
4. 最后在上下文中做必要的显式覆盖。不要同时按清单逐项应用相同的配置。

参见[配置发现](Mapping/NexusModelBuilderExtensions.cs)与[两个上下文共用实体的测试](../../test/Nexus.EntityFrameworkCore.Tests/Registration/MappingTests.cs)。

## 过滤、批量写与事务

- 软删除使用 ISoftDelete，租户隔离使用 IMultiTenant。普通查询保持过滤开启。只有已授权的操作才可在最小 using 作用域中切换 IDataFilter 或当前租户。正常退出和抛出异常都应恢复，见[数据库约束测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Bootstrap/DatabaseConstraintTests.cs)。
- 普通批量写优先使用仓储的 InsertManyAsync、UpdateManyAsync 和 DeleteManyAsync。刷新 SaveChanges 后仍可能回滚，由用例的事务工作单元决定是否提交。
- 专用仓储按需显式调用 ExecuteUpdateAsync 或 ExecuteDeleteAsync。查询过滤仍适用，写入立即执行，不自动刷新跟踪对象，也不经过 SaveChanges 的审计、事件和并发检查。明确并发条件并检查受影响行数。需要之后读取新值时重新加载或使用新工作单元。删除直接移除记录，仅限获准的物理清理。参见[会话条件更新](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/Repositories/Sessions/EfCoreSessionRepository.cs)和[过期安全日志清理](../../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/Repositories/Auditing/EfCoreSecurityLogRepository.cs)。

## 独立执行迁移

在独立部署入口构造注入 [`MigrationRunner<TContext, TSeed>`](Migration/MigrationRunner.cs)。上下文继承 `AbpDbContext<TContext>`，模块保留自己的迁移和快照。种子实现 IDataSeedContributor 并注册到容器。调用 RunAsync 先在非事务工作单元中执行 EF 迁移，再用单独事务运行指定种子。失败时种子回滚，已执行的迁移保留。由种子保证重复执行安全。多模块按部署顺序显式调用，不在业务宿主启动时运行。参见 [DbMigrator](../../../services/src/Nexus.DbMigrator/README.md)。
