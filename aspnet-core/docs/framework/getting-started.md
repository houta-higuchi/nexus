# 用 Product 和 Category 接入普通 API

[返回入口](README.md) · [样例文件清单](../../framework/test/Nexus.Sample.IntegrationTests/README.md) · [工程规范](../project-structure.md) · [示例验收工单](../../../.scratch/dotnet-framework/issues/18-sample.md)

在 aspnet-core 下准备 .NET 10 SDK 和 Docker，执行 `dotnet test framework/test/Nexus.Sample.IntegrationTests`。每个 HTTP 用例使用独立 PostgreSQL 16 容器和 TestServer，无需 IAM、Redis 或 Compose。所有实体、认证、种子和迁移均在测试项目，生产宿主不会加载。

## 从空库到通用仓储

[数据模块](../../framework/test/Nexus.Sample.IntegrationTests/Data/CatalogDataModule.cs) 依赖 PostgreSQL 提供程序，按上下文调用一次注册。ABP 审计值使用 UTC 以匹配 PostgreSQL 带时区列。测试用的 NexusTestBaseModule 为独立迁移夹具提供 Autofac 拦截。

```csharp
Configure<AbpClockOptions>(options => options.Kind = DateTimeKind.Utc);
context.Services.AddNexusDbContext<CatalogDbContext>();
```

在 [CatalogDbContext](../../framework/test/Nexus.Sample.IntegrationTests/Data/CatalogDbContext.cs) 增加一处 DbSet 声明。

```csharp
public DbSet<Product> Products
{
    get { return Set<Product>(); }
}
```

[Product](../../framework/test/Nexus.Sample.IntegrationTests/Products/Product.cs) 选择完整审计及软删除。因为商品名称限长，另有 [ProductConfiguration](../../framework/test/Nexus.Sample.IntegrationTests/Data/ProductConfiguration.cs)。上下文在基类配置后调用一次 `builder.ApplyNexusConfigurations<CatalogDbContext>();`，按上下文发现配置。生成并检查 [EF 迁移](../../framework/test/Nexus.Sample.IntegrationTests/Migrations/)，确认商品增量只创建 Products 表。测试用 [CatalogFixture](../../framework/test/Nexus.Sample.IntegrationTests/Fixtures/CatalogFixture.cs) 通过 ModuleFixture 调用 MigrationRunner 完成迁移和分类初始化，再启动 Web 宿主。

## 编写与发布服务

在 [ProductAppService](../../framework/test/Nexus.Sample.IntegrationTests/Products/ProductAppService.cs) 直接注入聚合根仓储。标准写入调用领域构造和 Rename，再由 Mapperly 映射输出。详情与分页通过投影读取。分类使用 [只读服务](../../framework/test/Nexus.Sample.IntegrationTests/Categories/CategoryAppService.cs) 和 IReadOnlyRepository。

```csharp
public ProductAppService(IRepository<Product, Guid> products,
    IObjectMapper<NexusSampleIntegrationTestsModule> mapper, IGuidGenerator ids, ICurrentUser user)
    : base(products, mapper)
{
    _ids = ids;
    _user = user;
}
```

在两项服务实现上显式标注 `[RemoteService(true)]`。[样例宿主模块](../../framework/test/Nexus.Sample.IntegrationTests/NexusSampleIntegrationTestsModule.cs) 提供认证方案，并统一启用映射和发布。两次注册均以程序集为单位。

```csharp
context.Services.AddMapperlyObjectMapper<NexusSampleIntegrationTestsModule>();
context.Services.AddNexusCrudControllers<NexusSampleIntegrationTestsModule>();
```

[测试宿主](../../framework/test/Nexus.Sample.IntegrationTests/Fixtures/CatalogFixture.cs) 通过普通启动器创建，交给 TestEnvironment 启停。

```csharp
var host = await NexusApplication.CreateAsync<NexusSampleIntegrationTestsModule>(
    [], environment.Settings, web => web.UseTestServer());
await environment.StartHostAsync(host);
```

## 检查可见行为

- `GET /api/app/category` 与 `GET /api/app/category/{id}` 返回分类。即使是编辑者，对应的提交、修改和删除请求也返回 405。
- `POST /api/app/product` 和 `PUT /api/app/product/{id}` 接受 `{"name":" Ink "}`，领域行为去掉前后空白。删除返回 204，此后详情返回 404，普通列表也看不到该记录。验证夹具另在临时作用域中检查保留的软删除行及审计字段。
- `GET /api/app/product?prefix=Ink&sorting=Name%20desc&pageSize=1&page=2` 返回筛选后的 total 和第二页 items。允许 Name 或 Name desc，框架追加 Id 打破同名排序。Page 从 1 开始，PageSize 默认 20，上限 100。非法页码和排序返回 400。
- 样例认证仅供 TestServer。匿名访问商品返回 401，reader 可以读，写入返回 403。editor 可写。业务应用实现自己的认证和操作授权。直接调用仍经过授权和输入校验。

普通读取可用 [Nexus.Application](../../framework/src/Nexus.Application/README.md) 提供的查询组合。需要 PostgreSQL ILIKE 时，参照[独立专用查询](../../framework/test/Nexus.Sample.IntegrationTests/SpecialQueries/EfCoreProductSearchRepository.cs)，只对专用接口公开该实现。标准 CRUD 不依赖它。
