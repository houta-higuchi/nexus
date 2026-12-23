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

1. 在 OnModelCreating 中先调用基类和所需的 ABP 模块配置。
2. 引入 `Nexus.EntityFrameworkCore.Mapping`，调用 `builder.ApplyNexusConfigurations<ProductDbContext>()`。默认只看此上下文所在程序集，配置分开存放时传入对应程序集。
3. 在带无参构造函数的 `IEntityTypeConfiguration<Product>` 类上添加 `[NexusConfiguration<ProductDbContext>]`。独立配置的 order 默认 0，存在先后关系时显式指定，如 `[NexusConfiguration<ProductDbContext>(order: 10)]`。按数值从小到大应用，同级不应相互依赖。EF 同程序集内其他上下文的配置不会参与。
4. 最后在上下文中做必要的显式覆盖。不要同时按清单逐项应用相同的配置。

参见[配置发现](Mapping/NexusModelBuilderExtensions.cs)与[两个上下文共用实体的测试](../../test/Nexus.EntityFrameworkCore.Tests/Registration/MappingTests.cs)。
