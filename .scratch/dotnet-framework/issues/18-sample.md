Status: ready-for-agent
Blocked by: 13

# 18 独立 Product 与 Category 开发体验验收

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q3、6、17、21、31、36–37、77 · [前置 13](13-http-api.md)

## framework/test 内的隔离样例

**现有入口**　framework/test 下的示例测试、Nexus.slnx，目标开发体验片段。

在隔离测试项目中创建 Product 和 Category、独立 DbContext 与测试宿主。验证标准路径和一个专用仓储扩展，列出新增文件与声明。用编译通过的片段更新快速入门。

**验收示例**　一处 DbSet 后注入 IRepository<Product, Guid>，Category 只读。

## 技术约束与不涉及范围

样例使用公开入口，不读取 IAM 内部实现。

**不涉及范围**　正式商品业务、生产种子、生产迁移或常驻部署。

## 验收条件

- [x] Static Analysis 标准路径无手写管道、仓储接口实现或注册、逐项映射注册、通用分页和 CRUD 转发控制器。
- [x] Integration Test 从空库迁移后通过 HTTP 验证 CRUD、过滤分页、权限、只读无写路由、软删除及审计，专用仓储可单独解析。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0019](../../../docs/dotnet/framework/changes/0019-sample.md)。基于 13 集成 `e5dde5a` 建树，已用 git merge-base 核对 `b067117`、`ac45f34` 及前置提交。
- 在 aspnet-core 用 SDK 10.0.107、`DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning` 执行。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-18.XXXXXXXX)`，下文为目录后缀，数字依次为通过、失败、跳过。测试统一追加 `-m:1 --logger trx --results-directory "$out"`。样例路径 `proj=framework/test/Nexus.Sample.IntegrationTests`。
- `dotnet test test/Nexus.Architecture.Tests --filter FullyQualifiedName~Integration_migrations` 首轮 4/1/0（cV3PsdSk），加入迁移结构识别后加 `--no-restore -p:BuildProjectReferences=false` 复验 5/0/0（hplFiiSj）。保留 EF 生成内容与既有工程检查。
- `dotnet test "$proj"` 缺少测试宿主，编译失败（xwBpz1Pe）。其后专项测试使用 `dotnet test "$proj" --no-restore -p:BuildProjectReferences=false`。生成迁移使用 `dotnet build "$proj" --no-restore -m:1 -p:BuildProjectReferences=false` 后执行 `dotnet ~/.nuget/packages/dotnet-ef/10.0.6/tools/net8.0/any/dotnet-ef.dll migrations add <名称> --project "$proj" --no-build`，缓存工具提示版本低于运行时 10.0.11。Categories 生成成功（k0u1iIz5）。迁移模块缺少工作单元拦截器，0/1/0（9hqMBz8t）。
- 迁移模块加入 NexusTestBaseModule 后 1/0/0（V82zM94H）。`--filter FullyQualifiedName~Editor_can` 缺少 ProductDto 编译失败（oDfD90St）。Products 增量迁移生成成功（DgltqPD5），核对只新增 Products 表。商品写入本地时间不符合 PostgreSQL 审计列要求，0/1/0（2lfPx5FT）。配置 ABP UTC 后写入成功，删除后比较修改时间的断言失败，0/1/0（sT9DyoxP），改为删除前单独读取修改审计。
- `--filter FullyQualifiedName~Products_are_filtered_before_count_and_ties_are_stable_across_pages` 缺少白名单返回 400，0/1/0（uncXXX57）。加入筛选与排序后 `--filter FullyQualifiedName~ProductTests`，审计和分页通过，读者身份尚未识别，2/1/0（upFagOpc）。`--filter FullyQualifiedName~Readers_cannot_write_and_direct_calls_also_check_permissions_and_input` 收到 401，预期为 403，0/1/0（mRVbAmaV）。
- `--filter FullyQualifiedName~SampleArchitecture` 首轮缺检查器，编译失败（8ePkF2QK）。补充 Roslyn 检查后标准路径和七种反例 8/0/0（BOpKHCoz）。
- 补充独立 reader 身份后 `--filter FullyQualifiedName~Readers_cannot` 1/0/0（sKxE4iKK），HTTP 和直接入口分别验证拒绝与输入校验。`--filter FullyQualifiedName~PostgreSql_pattern` 缺少专用接口，编译失败（1edPt9GN）。加入单独暴露的 ILIKE 查询后 1/0/0（XNRmTLuX），默认仓储和专用查询均可用。
- `dotnet restore Nexus.slnx -m:1` 和 `dotnet build Nexus.slnx --no-restore -m:1` 44 项目成功，0 警告、0 错误（8lt8DpdE）。`dotnet ~/.nuget/packages/dotnet-ef/10.0.6/tools/net8.0/any/dotnet-ef.dll migrations has-pending-model-changes --project "$proj" --no-build` 无待迁移变更（UsdXH4No）。`dotnet test test/Nexus.Architecture.Tests --no-build` 127/0/0（oSln3QNe）。
- `dotnet test "$proj" --no-build` 13/0/0（7cJENbmc），其中 5 项隔离 PostgreSQL 与 TestServer 集成，8 项源码与反例。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~Architecture` 5/0/0（eaXUUpY8）。最终去重 145/0/0。未运行全量和浏览器回归，由 19 收口。
- `python3` 核对六份文档的相对链接和快速入门 C# 片段（逐行消去缩进后对照项目源码）。121 个链接和 5 段代码通过（YOzd9ioA），回填变更记录后 124 个链接和 5 段代码通过（lOoWkOGM）。`git diff --check` 与 `git diff --cached --check` 无错误。
- 本单集成提交 `59ad7bf` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
