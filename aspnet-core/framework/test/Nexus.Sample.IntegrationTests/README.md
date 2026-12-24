# Nexus.Sample.IntegrationTests

[快速入门](../../../docs/framework/getting-started.md) · [应用服务](../../src/Nexus.Application/README.md) · [发布约定](../../src/Nexus.HttpApi/README.md)

在 aspnet-core 下运行 `dotnet test framework/test/Nexus.Sample.IntegrationTests`。需要 .NET 10、Docker 和 postgres:16-alpine。测试按用例创建空库、执行迁移和种子、启动 TestServer，结束时一并释放。仅检查代码可加 `--filter FullyQualifiedName~SampleArchitecture`。工程不依赖 IAM，不发布商品宿主。测试认证直接选择预设的 reader 或 editor，禁止用于真实服务。

## 接入需要的文件和声明

以下名称均对应同名 .cs 文件，生成历史单列。为了让接入步骤可在一个测试项目中执行，业务、持久化和宿主按目录组织。正式模块继续按[分层规范](../../../docs/project-structure.md)分项目。

| 位置 | 文件 | 开发者声明 |
|---|---|---|
| [Data](Data/) | CatalogDataModule、CatalogDbContext、CatalogDbContextFactory | 依赖 PostgreSQL 和测试模块，配置 UTC，注册一次上下文。每个聚合一处 DbSet。工厂仅供 EF 设计时生成迁移 |
| [Categories](Categories/) | Category、CategoryDto、ICategoryAppService、CategoryAppService | BasicAggregateRoot，具名只读契约，PageInput，读取授权、投影和发布标记 |
| [Products](Products/) | Product、ProductDto、CreateProductInput、RenameProductInput、GetProductListInput | 完整审计聚合根、改名行为、详情和列表共用的输出、创建与改名输入、前缀筛选和排序白名单 |
| [Products](Products/) | IProductAppService、ProductAppService、ProductMapper | CRUD 契约及实现，构造注入默认仓储，按操作授权，定义领域写入钩子、查询表达式、只读输出映射和发布标记 |
| [Data](Data/ProductConfiguration.cs) | ProductConfiguration | 额外的名称长度约束，按上下文发现。分类没有额外配置 |
| [Migrations](Migrations/) | 20261223190016_Categories、20261223190238_Products、各自的 Designer 文件、CatalogDbContextModelSnapshot | EF 生成并核对。第二次迁移只创建 Products，保留 Categories。仅用于隔离测试 |
| [项目根](Nexus.Sample.IntegrationTests.csproj) | Nexus.Sample.IntegrationTests.csproj、NexusSampleIntegrationTestsModule、README.md | 项目引用、模块依赖、测试认证、按程序集启用 Mapperly 和 CRUD 发布 |
| [Fixtures](Fixtures/) | CatalogAuthentication、CategorySeed、CatalogFixture | 固定测试身份、只读分类种子、ModuleFixture 迁移和 TestEnvironment 隔离资源 |
| [可选专用查询](SpecialQueries/) | IProductSearchRepository、EfCoreProductSearchRepository | PostgreSQL ILIKE 模式查询，显式只暴露专用接口，通过 ABP 约定注册。使用者可省略整个目录 |

## 验收入口

- [CategoryTests](Categories/CategoryTests.cs) 从迁移后的 Office 分类读取列表和详情，检查三个写方法均不可用。
- [ProductTests](Products/ProductTests.cs) 验证写入、查询、同名翻页、授权、无效输入、单一关联头和删除后不可见。通过独立工作单元确认创建、修改及软删除的操作者与时间。应用服务追踪用例分别开启和关闭自动拦截，在同一事务内写入并刷新后读取，回滚后通过 HTTP 验证商品不可见，并检查 OTLP 接收端的写操作数量。
- [ProductSearchTests](SpecialQueries/ProductSearchTests.cs) 通过 HTTP 写入，分别解析通用和专用仓储，验证 PostgreSQL 的大小写不敏感匹配及未命中结果。
- [SampleArchitectureTests](Architecture/SampleArchitectureTests.cs) 用 Roslyn 核对标准路径的模块注册，排查手写管道、控制器、专用仓储、逐项注册及通用分页。保留七种违规反例。生成迁移的识别见 [StructureRuleTests](../../../test/Nexus.Architecture.Tests/Rules/StructureRuleTests.cs)。
