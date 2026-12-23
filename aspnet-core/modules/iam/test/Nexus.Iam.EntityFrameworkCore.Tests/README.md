# Nexus.Iam.EntityFrameworkCore.Tests

## 持久化测试

[PersistenceTests](Persistence/PersistenceTests.cs) 对比设计时模型和已有迁移快照，并验证五个仓储接口的容器装配。新增映射后应先核对模型差异，再验证真实 PostgreSQL 迁移。[BootstrapTests](../Nexus.Iam.IntegrationTests/Bootstrap/BootstrapTests.cs) 验证空库迁移与重复初始化。[DatabaseConstraintTests](../Nexus.Iam.IntegrationTests/Bootstrap/DatabaseConstraintTests.cs) 在隔离 PostgreSQL 中验证用户软删除唯一索引与业务应用并发冲突。

## 装配和验证

模块入口为 [NexusIamEntityFrameworkCoreTestsModule](NexusIamEntityFrameworkCoreTestsModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests/Nexus.Iam.EntityFrameworkCore.Tests.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~PersistenceTests
```
