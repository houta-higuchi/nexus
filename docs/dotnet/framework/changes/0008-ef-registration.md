# 0008 EF Core 上下文、仓储与映射注册

## 背景与行为基线

[工单 07](../../../../.scratch/dotnet-framework/issues/07-ef-registration.md) 从 05 集成 `e1ab50f` 建树，包含结构收口 `b067117` 和 main `ac45f34`。IAM 当前显式注册 IamDbContext，配置全局 PostgreSQL 和两个保存拦截器，按清单应用四项业务映射。两个 DbSet 是专用 POCO，五个仓储按约定注入。迁移目录 Git 树为 `fbd7c1d04bcdcaef49a3031830db5253c960b061`。

## 内容与范围

复用 ABP 的上下文、工作单元和默认聚合仓储，按上下文选择 PostgreSQL、发现业务配置。先用独立模块和真实 PostgreSQL 检验仓储读写与子实体边界，用两个上下文的模型核对配置归属、顺序和覆盖，再接入 IAM。以无 Web 的 PersistenceTests、迁移快照和数据库约束回归判断等价性。

## 不涉及范围

不变更数据库结构、历史迁移、业务实体、专用仓储及其锁、协议或业务错误。数据库异常分类、设计时工厂和迁移调度归工单 08，完整 HTTP 示例归 18。

## 影响

新增 Nexus.EntityFrameworkCore、Nexus.EntityFrameworkCore.PostgreSql 及 Nexus.EntityFrameworkCore.Tests。通用层依赖 Volo.Abp.EntityFrameworkCore，提供程序层依赖通用层和既有 Volo.Abp.EntityFrameworkCore.PostgreSql，均使用 10.7.1。IAM EF 模块改为依赖提供程序模块。独立测试复用 Nexus.TestBase 与 Nexus.Integration.TestBase。无跨业务依赖。

## 最终实施结果

[通用装配](../../../../aspnet-core/framework/src/Nexus.EntityFrameworkCore/README.md) 复用 ABP 对 DbSet、IEntity 与 IAggregateRoot 的判断。新上下文只需 AddNexusDbContext，已有 ABP 上下文用 ConfigureNexusDbContext 保留原仓储。提供程序模块将 PostgreSQL 配置限定到所选上下文。业务映射按上下文标识与优先级分组，交由 EF Core 应用。显式覆盖留在发现步骤之后。

[独立测试](../../../../aspnet-core/framework/test/Nexus.EntityFrameworkCore.Tests/README.md) 验证真实数据库的跨工作单元读写、子实体边界及同程序集内两个模型的配置顺序。IAM 接入后保留显式 DbSet，四项业务映射通过标识发现，原有清单已移除。保存拦截器仅应用于实际注册的 IAM、Identity、OpenIddict 和 PermissionManagement。设置与审计仍按 IAM 模型映射。无 Web 的持久化测试 3 项通过，迁移快照无差异，原有并发字段、联合索引和五个专用接口保持不变。

解决方案构建 0 警告、0 错误。通用架构、两套 EF 测试、IAM 宿主架构与数据库约束专项合计 132 通过、0 失败、0 跳过。未运行浏览器及全量回归。命令、产物和合并记录见[工单](../../../../.scratch/dotnet-framework/issues/07-ef-registration.md)。未改变数据库结构或发布契约。未引入其他提供程序，未偏离工单范围。
