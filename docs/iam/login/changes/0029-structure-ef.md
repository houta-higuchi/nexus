# 0029 IAM 数据上下文与实体配置分离

## 变更背景与内容

[工单 03](../../../../.scratch/dotnet-structure/issues/03-ef-core.md) 以 `a538ded` 为基线。设计时工厂已独立，仍需依照目录约定更名并迁至 Data。保留 IamDbContext 中的 ABP 配置顺序，在 ConfigureIam 中逐项装配四个实体的补充配置。五个仓储实现按业务归档并增加 EfCore 前缀。

## 变更范围与影响分析

涉及 IAM EntityFrameworkCore、相关持久化和集成测试及说明。直接依赖工厂或仓储具体类型的 .NET 调用方须更新名称。通过设计时模型、ABP 服务解析及隔离 PostgreSQL 检查迁移、索引、并发与装配。保持仓储接口与模块依赖不变。

## 不涉及范围

不改历史迁移、快照、数据库结构、锁和事务语义、业务与 HTTP 契约、宿主初始化顺序。禁止更新共享数据库。

## 实施结果

- 设计时工厂和五个仓储先按新名称运行持久化测试，分别得到 1 个和 5 个 CS0246。改名后两项持久化测试均通过。五个实现仍由 ABP 通过 ITransientDependency 约定注册，无需重复手工注册。与基线逐文件比对，工厂和仓储除改名与移动外无差异。
- 提取配置前，静态检查发现上下文仍含内联映射且缺少四个独立配置。完成后，基类、Identity、OpenIddict、权限、设置和审计装配顺序及 ConfigureIam 的四项显式注册通过检查。历史迁移、设计文件和快照共 11 个文件与基线一致。
- 在隔离 PostgreSQL 上，新增 [DatabaseConstraintTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Bootstrap/DatabaseConstraintTests.cs) 验证三个唯一索引分别拒绝冲突，软删除后可复用原值。两个工作单元经应用仓储分别变更名称、主页、图标、启用状态后，持有旧版本的写入均因并发冲突而被拒绝。
- 已核对工单 01（`78796ae`）与 02（`a538ded`）回归日志。空库时权限表 AbpPermissionGroups 缺失（`42P01`）在二者均有记录，重复初始化断言均通过。本次对未修改的基线运行空库测试三次均通过，观察到宿主停止时权限初始化取消，未稳定重现该错误。本轮专项回归中，宿主在迁移前访问 AbpPermissionGroups 和 AbpSecurityLogs 时均出现 `42P01`，后者也见于工单 01 的审计清理日志。空库迁移与重复初始化仍通过。未调整宿主启动或迁移时序。

## 验证

在 aspnet-core 下运行。EF CLI 10.0.10 与项目 Design 包版本一致，低于运行时 10.0.11 一个补丁版本，命令输出版本提示。改动前后五条迁移清单一致，均无待迁移模型差异。`--no-connect` 不查询共享数据库，真实迁移在测试容器中完成。

```sh
export DOTNET_PROCESSOR_COUNT=2
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore
dotnet ef migrations list --no-connect --no-build --context IamDbContext --project modules/iam/src/Nexus.Iam.EntityFrameworkCore --startup-project services/Nexus.DbMigrator
dotnet ef migrations has-pending-model-changes --no-build --context IamDbContext --project modules/iam/src/Nexus.Iam.EntityFrameworkCore --startup-project services/Nexus.DbMigrator
Logging__LogLevel__Default=Warning dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~BootstrapTests|FullyQualifiedName~DatabaseConstraintTests|FullyQualifiedName~PersistenceTests|FullyQualifiedName~UserManagementTests|FullyQualifiedName~RoleTests|FullyQualifiedName~RegistrationTests|FullyQualifiedName~AuditTests|FullyQualifiedName~SessionTests' --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false
NEXUS_BROWSER=1 Logging__LogLevel__Default=Warning DOTNET_PROCESSOR_COUNT=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Both_gateways_renew_for_active_users|FullyQualifiedName~Personal_history_hides_failure_reason' --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false
```

16 个项目构建通过，0 警告、0 错误。首次专项持久化 2 项和集成 22 项通过，默认跳过的会话和审计浏览器测试在启用 NEXUS_BROWSER 后均通过。合计 26 项通过，0 失败、0 未执行。浏览器测试复用相同 apps 版本的前端构建产物。全量回归留给工单 10。
