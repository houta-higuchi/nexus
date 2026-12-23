Status: ready-for-agent
Blocked by: 05

# 07 通用 DbContext、仓储与映射发现

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q3、5、16–20、22、25 · [前置 05](05-domain.md)

## Nexus.EntityFrameworkCore 与 Nexus.EntityFrameworkCore.PostgreSql

**现有入口**　EntityFrameworkCore/Data/IamDbContext.cs、IamDbContextModelBuilderExtensions、NexusIamEntityFrameworkCoreModule，PersistenceTests。

实现 AddNexusDbContext 与 PostgreSQL 装配入口。基于 DbSet 和实体约定注册标准仓储，按上下文限定映射扫描，先 ABP 再业务再覆盖。新建测试聚合，接入 IAM 的配置发现，核对专用接口绑定与旧快照。

**验收示例**　显式 DbSet<Product> 后可解析 IRepository<Product, Guid>。

## 技术约束与不涉及范围

检查实体满足仓储接口约束，显式映射顺序优先于扫描顺序。

**不涉及范围**　扫描所有程序集、为子实体默认开放仓储、替换专用锁。

## 验收条件

- [x] Integration Test 两个上下文映射不串用，合格聚合可读写，子实体无默认仓储，业务覆盖只执行一次。
- [x] Integration Test 无 Web 服务也能加载，HasPendingModelChanges 为 false，索引和并发字段不变。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0008](../../../docs/dotnet/framework/changes/0008-ef-registration.md) 从 05 集成 `e1ab50f` 建树，已核对结构收口 `b067117` 与 main `ac45f34`。在 aspnet-core 下使用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2`，独立测试起设置 `Logging__LogLevel__Default=Warning`。每轮使用 `out=$(mktemp -d /private/tmp/nexus-fw-07.XXXXXXXX)`，下列后缀相对于 `/private/tmp/nexus-fw-07.`，每条测试命令均追加 `-m:1 --logger trx --results-directory "$out"`。
- 迁移前执行 `dotnet restore Nexus.slnx -m:1`、`dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore`，原快照与五个接口装配 2 通过，0 失败、0 跳过（`jYB1nZKc`）。
- `dotnet test framework/test/Nexus.EntityFrameworkCore.Tests` 首先确认只注册上下文无法解析 IRepository（`AqEvg4aU`，1 失败），接入后两个工作单元在隔离 PostgreSQL 读写同一聚合，子实体没有仓储（`in6TaUxd`，1 通过）。`dotnet test framework/test/Nexus.EntityFrameworkCore.Tests --no-restore --filter FullyQualifiedName~MappingTests` 首轮另加 `-p:BuildProjectReferences=false`，普通程序集扫描使长度错误地变为 40（`xZxy92EY`，1 失败）。按上下文和显式优先级分组后长度为 80，表名后缀只出现一次（`1stvwapy`，1 通过）。以上各轮 0 跳过。
- `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore -p:BuildProjectReferences=false` 复现原 IAM 选择全局数据库提供程序（`1A201DHJ`，2 通过、1 失败、0 跳过）。
- 接入后 `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests`（`19EtIfq7`）3 通过、0 失败、0 跳过。四个上下文按类型启用 PostgreSQL，无全局提供程序。五个专用接口、会话联合索引、业务应用四项并发标记保持原状，HasPendingModelChanges 为 false。
- 完整还原和构建 `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`，27 个项目，0 警告、0 错误（`DC0pnbHv`）。同目录 `dotnet test test/Nexus.Architecture.Tests --no-build` 121 通过，`dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-build` 3 通过，`dotnet test framework/test/Nexus.EntityFrameworkCore.Tests --no-build` 2 通过，`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture|FullyQualifiedName~DatabaseConstraintTests'` 6 通过（IAM 架构 4、数据库约束 2）。合计 132 通过、0 失败、0 跳过。未执行全量和浏览器回归。
- 实施提交 `9e367ad`，执行 `git merge nexus-framework-integration` 同步 14 集成 `f9c0de6`（含 11 集成 `e882f48`）。合并提交 `8e0428a` 保留 Nexus.slnx、aspnet-core/README.md 和 docs/framework/README.md 双方新增入口，无生产代码冲突。执行 `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`，31 个项目、0 警告、0 错误。执行 `dotnet test test/Nexus.Architecture.Tests --no-build`、`dotnet test framework/test/Nexus.EntityFrameworkCore.Tests --no-build`，复验分别 121、2 通过，0 失败、0 跳过（`WjDqx7JZ`）。相对链接 124 项及 `git diff --check` 通过。
- 本单集成提交 `89fc3cd` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
