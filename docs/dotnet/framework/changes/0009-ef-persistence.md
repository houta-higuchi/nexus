# 0009 持久化异常、事务与迁移

## 背景与行为基线

[工单 08](../../../../.scratch/dotnet-framework/issues/08-ef-persistence.md) 从 07 集成 `89fc3cd` 建树，包含结构收口 `b067117` 和 main `ac45f34`。IAM 在四个上下文的异步保存失败时识别直接内层的 PostgreSQL 唯一冲突，管理端和个人资料对并发异常分别返回 409 和 412。设计时工厂单独选择 PostgreSQL。DbMigrator 先迁移再在独立事务内调用 InitialSeed。

## 内容与范围

由 PostgreSQL 组件提供异常分类和设计时支持，由通用 EF 组件复用迁移、种子调度。IAM 仍决定业务错误码。以分类入口测试异常链和未知错误，在隔离 PostgreSQL 验证多个上下文、软删除和租户过滤、并发、批量写与事务，在宿主验证 HTTP 协议和重复初始化，在模型入口验证迁移差异。

## 不涉及范围

不更改生产模型、迁移、快照、错误契约、锁与审计规则。业务宿主不自动迁移，不开放默认物理删除。

## 影响

DbMigrator 增加对 Nexus.EntityFrameworkCore 的直接项目引用和对应模块依赖，原先通过 IAM EF 间接加载。沿用 PostgreSQL、IAM 及现有测试项目和包。无新增项目、包或跨业务模块依赖。

## 最终实施结果

[异常分类](../../../../aspnet-core/framework/src/Nexus.EntityFrameworkCore.PostgreSql/Diagnostics/PostgreSqlErrors.cs) 独立测试 8 项通过。IAM 保留唯一冲突到 DuplicateRecord 的转换，ABP 和 EF 的乐观并发错误继续由协议入口处理。[设计时工厂](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Data/IamDbContextFactory.cs) 与运行时共享 SplitQuery 配置，原来离线工厂未设置。IAM 持久化测试 5 项通过，迁移快照无模型差异。迁移目录 Git 树保持 `fbd7c1d04bcdcaef49a3031830db5253c960b061`。DbMigrator 通过 [MigrationRunner](../../../../aspnet-core/framework/src/Nexus.EntityFrameworkCore/Migration/MigrationRunner.cs) 调度指定上下文和种子，保留迁移与种子两个独立工作单元。

### 真实数据库暴露的两项偏差

- 结构基线与 07 都在基类调用后导入 Identity 等模型。ABP 安装过滤器时看不到这些实体。即使 IDataFilter 开关开启，在新工作单元内用 AsNoTracking 也能读出已软删和异租户用户。改为先导入内置模型，再由 ABP 基类安装过滤器，最后应用业务配置。IAM 的用户、会话、授权和安全日志仓储使用这些查询，原有显式条件继续保留，授权操作仍可按作用域切换。未新增 DbSet 或默认仓储。
- 在独立数据库中用触发器让指定用户更新影响零行。IdentityUserStore 已将并发异常转换为失败结果，两条 HTTP 路径原先都当作无效输入返回 400。按已有管理 API 和个人资料的公开约定，[UserAccountManager](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Users/DomainServices/UserAccountManager.cs) 仅对保存资料的 ConcurrencyFailure 恢复 ABP 并发异常。IdentityResult 没有携带原始异常，无法在此分支恢复驱动堆栈。数据库分类和唯一冲突转换保留原始异常链。

### 验证

31 个项目构建 0 警告、0 错误，通用架构 121 项、IAM 领域 13 项、通用 EF 10 项通过。Docker API 清理超时后使用本机 PostgreSQL 16.16、Redis 7.4.7 隔离运行，临时替换测试夹具启动方式，未修改生产连接方式。默认 Docker 全量与浏览器流程留待 19 复验。修复后的 IAM 宿主与数据库专项 12 项通过。两个上下文均在正常返回和抛异常后恢复过滤。管理端返回 409 和 ConcurrencyConflict，个人资料返回 412，输入校验仍返回 400。重复迁移、种子失败回滚、批量更新及唯一约束验证通过。详见[工单记录](../../../../.scratch/dotnet-framework/issues/08-ef-persistence.md)。

同步 `ecd1e1c` 后，37 个项目构建零警告、零错误，通用架构 121 项通过。Docker 恢复后通过原版 Testcontainers 夹具和 PostgreSQL 16 Alpine 复验并发响应与过滤隔离，两项均通过。未更改历史迁移、快照或生产表结构。
