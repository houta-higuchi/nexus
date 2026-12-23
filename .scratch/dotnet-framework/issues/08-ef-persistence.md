Status: ready-for-agent
Blocked by: 07

# 08 持久化异常、事务与迁移

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q23–26、39 · [前置 07](07-ef-registration.md)

## PostgreSQL 适配器、设计时工厂与 DbMigrator

**现有入口**　UniqueConstraintInterceptor、SecurityLogInterceptor、IamDbContextFactory、DbMigrator，DatabaseConstraintTests。

在 PostgreSQL 层识别数据库异常，保留内层错误与未知异常。IAM 决定业务码，兼顾 IAM 和 Identity 上下文的实际保存路径。统一设计时与运行时提供程序，复用迁移和种子调度，验证过滤与批量写边界。

**验收示例**　同一并发异常在管理端 409、个人资料 412。

## 技术约束与不涉及范围

覆盖多个已注册上下文，保留原异常链，避免把未知异常判为重复记录。

**不涉及范围**　改历史迁移、自动迁移业务宿主、物理删除默认化。

## 验收条件

- [x] Unit Test 覆盖唯一、外键、非空、死锁、连接异常和未知异常透传。
- [x] Integration Test 真实 PostgreSQL 验证软删复用、并发、过滤恢复、批量更新与事务回滚，重复迁移无新增模型差异。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0009](../../../docs/dotnet/framework/changes/0009-ef-persistence.md) 从 07 集成 `89fc3cd` 建树，已核对结构收口 `b067117` 和 main `ac45f34`。在 aspnet-core 使用 SDK 10.0.107、`DOTNET_PROCESSOR_COUNT=2`。首次分类编译设为 1 核。除初始基线外设置 `Logging__LogLevel__Default=Warning`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-08.XXXXXXXX)`，下列后缀相对于 `/private/tmp/nexus-fw-08.`，测试均追加 `-m:1 --logger trx --results-directory "$out"`。
- `dotnet restore Nexus.slnx -m:1` 后执行 `dotnet test framework/test/Nexus.EntityFrameworkCore.Tests --no-restore --filter FullyQualifiedName~PostgreSqlErrorTests`，分类入口缺失导致 CS0234（`pwSgDiR4`）。补唯一约束识别后 1 通过（`Y5YX6n9O`），扩展分类用例后 6 失败、2 通过（`V9xrO83m`）。补全 SQLSTATE、连接和并发识别后 8 通过、0 失败（`4ijaHhR7`）。各轮 0 跳过。还原完成前的空日志 `If24y77l` 不计入验收。
- `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore -p:BuildProjectReferences=false --filter FullyQualifiedName~PersistenceTests`，3 通过、1 失败、0 跳过（`hXbfiqKq`）。ABP 运行时的 SplitQuery 与离线工厂的默认值不同。
- IAM 初始回归执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --filter 'FullyQualifiedName~DatabaseConstraintTests|FullyQualifiedName~BootstrapTests'`（`usWmKkGZ`）。新增用例执行同一项目，追加 `-p:BuildProjectReferences=false` 并将过滤条件换成 `'FullyQualifiedName~ConcurrencyProtocolTests|FullyQualifiedName~Identity_keeps|FullyQualifiedName~Soft_delete_and_tenant|FullyQualifiedName~Ending_sessions'`（`o7h1kVys`）。两轮各出现 1 次 Docker 清理容器时返回 500，随后取消，只有日志，无完整 TRX，不计入验收。
- `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`，31 项目，0 警告、0 错误（`D5Cl0fI1`）。
- 同目录 `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-build`、`dotnet test test/Nexus.Architecture.Tests --no-build` 分别 4 和 121 通过，均 0 失败、0 跳过。设计时与运行时同为 SplitQuery，建表脚本、迁移清单一致，历史快照无模型差异。
- 第一阶段曾因 Docker 故障标为 BLOCKED。Docker 仍有启动和释放超时，按协调安排暂缓后续容器测试。未完成 IAM 宿主架构、Bootstrap 组、通用 EF 真实库复验和提交集成。待恢复后重点核对 Identity 保存时的 ConcurrencyFailure 是否由现有协议分别返回 409、412。
- Docker 故障期间经协调切换到本机隔离的 PostgreSQL 16.16 / Redis 7.4.7。下列本机测试统一在 aspnet-core 下使用 `NEXUS_LOCAL_REUSE=1 /private/tmp/nexus-fw-localdb/run <项目> [--filter '条件'] --logger trx --results-directory "$out"`。运行器在临时副本复用本树已构建的 Debug 依赖，并重新编译测试。临时夹具只替换数据库和缓存的生命周期，各用例使用独立库，沿用业务迁移、真实宿主与原断言。单节点参数由运行器设置。每组结束确认端口关闭、临时目录清理。未验证 Docker / Alpine / Testcontainers 生命周期，默认流程的完整回归留 19 复验。
- 本机 `modules/iam/test/Nexus.Iam.IntegrationTests`，条件 `FullyQualifiedName~Architecture|FullyQualifiedName~Bootstrap`，10 通过、2 失败、1 跳过（`lG5T0u2M`）。IAM 架构 4 通过，含并发写、软删唯一值复用、Identity 原始异常链、批量写回滚和种子故障恢复等 6 项通过。DeliveryTests 的 Bootstrap 浏览器用例因未启用 NEXUS_BROWSER 跳过。独立工作单元无跟踪读取时返回已删除和异租户两条用户。真实请求中同一个受影响行数为零的用户更新在两端均返回 400，未达到既有的 409 / 412 契约。
- 本机 `framework/test/Nexus.EntityFrameworkCore.Tests` 全项目 10 通过、0 失败、0 跳过（`5ZHUUcUi`）。
- `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore -p:BuildProjectReferences=false --filter FullyQualifiedName~Imported_identity`，1 失败、0 通过、0 跳过（`JHqJFGbJ`）。过滤器开关均启用，IdentityDbContext 有查询过滤，IamDbContext 导入的用户模型没有。基线 ac45f34 和前置 89fc3cd 都在基类注册过滤后才导入 Identity。调整顺序后执行 `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore`，5 通过、0 失败、0 跳过（`7hb3sBOL`），历史模型无差异。
- IdentityUserStore.UpdateAsync 在目标版本把 AbpDbConcurrencyException 折为 IdentityResult 的 ConcurrencyFailure，未附原异常。限定用户资料写入时还原并发语义，其他失败继续按原规则处理。修复后 `dotnet build Nexus.slnx --no-restore -m:1` 零警告、零错误，`dotnet test test/Nexus.Architecture.Tests --no-build`、`dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-build` 分别 121 和 13 通过、0 失败、0 跳过（`XFWu2SjQ`）。
- 修复后本机 `modules/iam/test/Nexus.Iam.IntegrationTests`，条件 `FullyQualifiedName~Architecture|FullyQualifiedName~.Bootstrap.|FullyQualifiedName~Create_and_edit_validate_required_fields_and_unique_contacts`，12 通过、0 失败、0 跳过（`iVZwmfKA`）。覆盖 IAM 和 Identity 两个上下文过滤启用、正常与异常退出后恢复，管理端 409 + ConcurrencyConflict、个人资料 412、无效输入 400，以及用户资料创建、编辑、重复校验。两次本机回归均确认临时数据目录删除，Docker 全量与浏览器保留给 19。
- 实施提交 `3c7fb4d`。执行 `git merge --no-edit nexus-framework-integration` 同步 09 集成 `ecd1e1c`，合并提交 `a713c93`。核对 coding-conventions 和 IAM 集成测试 README 自动合并后的新增条目。执行 `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`，37 项目、0 警告、0 错误。`dotnet test test/Nexus.Architecture.Tests --no-build` 121 通过、0 失败、0 跳过（`wdVJOmLM`）。
- 合并后 Docker 恢复，使用仓库默认 Testcontainers 夹具执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~ConcurrencyProtocolTests|FullyQualifiedName~Soft_delete_and_tenant'`，2 通过、0 失败、0 跳过（`2I2kUCzn`）。两项先前失败的行为在原生 PostgreSQL 与默认容器两种方式均已通过。相对链接 158 项及 `git diff --check` 通过。未执行全量及浏览器回归。
- 本单集成提交 `5ae3eaf` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
