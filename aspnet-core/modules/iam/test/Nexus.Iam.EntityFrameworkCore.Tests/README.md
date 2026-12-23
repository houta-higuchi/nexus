# Nexus.Iam.EntityFrameworkCore.Tests

## 持久化测试

[PersistenceTests](Persistence/PersistenceTests.cs) 对比设计时模型和已有迁移快照，检查业务应用的四个并发字段与会话联合索引。在无 Web 模块中确认五个专用接口仍可解析、IAM 导入的用户和权限等实体具有查询过滤器，并核对 PostgreSQL 的上下文范围、设计时与运行时的提供程序、建表脚本、迁移清单和查询拆分设置。新增映射后应先核对模型差异，再验证真实 PostgreSQL 迁移。[BootstrapTests](../Nexus.Iam.IntegrationTests/Bootstrap/BootstrapTests.cs) 验证空库迁移与重复初始化。[DatabaseConstraintTests](../Nexus.Iam.IntegrationTests/Bootstrap/DatabaseConstraintTests.cs) 在隔离 PostgreSQL 中验证用户软删除唯一索引与业务应用并发冲突。

## 装配和验证

模块入口为 [NexusIamEntityFrameworkCoreTestsModule](NexusIamEntityFrameworkCoreTestsModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests/Nexus.Iam.EntityFrameworkCore.Tests.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~PersistenceTests
```
