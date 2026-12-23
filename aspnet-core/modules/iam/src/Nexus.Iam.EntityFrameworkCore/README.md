# Nexus.Iam.EntityFrameworkCore

为 [Domain](../Nexus.Iam.Domain/README.md) 提供 PostgreSQL 仓储、实体映射与迁移。模块入口为 [NexusIamEntityFrameworkCoreModule](NexusIamEntityFrameworkCoreModule.cs)，业务用例由 [Application](../Nexus.Iam.Application/README.md) 编排。

## 从需求定位代码

- [IamDbContext](Persistence/IamDbContext.cs) 配置模型与唯一索引。[DesignFactory](Persistence/DesignFactory.cs) 供 EF 工具在设计时创建上下文。
- [UserDirectoryRepository](Repositories/UserDirectoryRepository.cs) 查询用户、串行化登录和管理员变更。[RoleRepository](Repositories/RoleRepository.cs) 查询与更新角色授权。
- [ApplicationRepository](Repositories/ApplicationRepository.cs) 持久化业务应用。[SessionRepository](Repositories/SessionRepository.cs) 加锁读取会话并批量结束指定会话。
- [SecurityLogRepository](Repositories/SecurityLogRepository.cs) 查询和清理审计记录。[SecurityLogInterceptor](Interceptors/SecurityLogInterceptor.cs) 在写入前过滤额外字段。

## 数据变更

`IamDbContext` 位于 `Nexus.Iam.EntityFrameworkCore`，迁移与快照位于其子命名空间 `Migrations`。历史快照中的 `Nexus.Iam.BusinessApplication`、`Nexus.Iam.UnifiedSession` 对应当前的 `Nexus.Iam.Applications.BusinessApplication`、`Nexus.Iam.Sessions.UnifiedSession`。保持既有表映射，使用 `PersistenceTests` 验证没有待迁移的模型差异。

宿主提供 `ConnectionStrings__Default`。模型变更时先检查 [Migrations](Migrations/) 及快照。安装匹配项目 EF Core 版本的 dotnet-ef 后，可在 `aspnet-core/` 下列出迁移，无需连接业务数据库。

```sh
dotnet ef migrations list --no-connect --context IamDbContext --project modules/iam/src/Nexus.Iam.EntityFrameworkCore --startup-project services/Nexus.DbMigrator
```

使用 `--no-connect` 时只列出项目中的迁移，无法判断目标库已应用哪些迁移。

检查迁移对既有数据、索引和回滚的影响后，通过 [DbMigrator](../../../../services/Nexus.DbMigrator/README.md) 单独部署。跨模块访问使用公开 API，避免直接依赖这里的数据库实体。

## 构建与验证

在 `aspnet-core/` 下执行。数据库相关测试需要 Docker，使用独立测试容器。

```sh
dotnet build modules/iam/src/Nexus.Iam.EntityFrameworkCore/Nexus.Iam.EntityFrameworkCore.csproj
dotnet test Nexus.slnx --filter 'FullyQualifiedName~UserManagementTests|FullyQualifiedName~RoleTests'
```

更多场景见[集成测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)。
