# Nexus.Domain.Tests

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.Domain.Tests`。使用真实嵌入式资源和 ABP 领域类型，无需宿主、外部配置、数据库或容器。资源入口见 [Nexus.Domain.Shared](../../src/Nexus.Domain.Shared/README.md)。

## 领域约定

[Product 示例](Products/ProductTests.cs) 验证按标识比较聚合、按名称比较值对象以及无效更名保留原值。新模块在 Domain 项目直接使用 ABP 的 Entity、BasicAggregateRoot 与 ValueObject。单键选泛型版本，复合键覆盖 GetKeys。默认仓储面向聚合根，聚合内的实体经聚合行为修改。需要扩展属性及并发戳时选 AggregateRoot，需要创建审计或完整审计时选 CreationAuditedAggregateRoot 或 FullAuditedAggregateRoot。完整审计包括软删除。租户隔离按需实现 IMultiTenant，实际过滤与持久化由 EF 层验证。选择基类前检查附加字段、相等性和迁移影响。

值对象创建时校验，按组成值比较，默认不可变。ABP 10.7.1 的 ValueObject 提供 ValueEquals。若需要 .NET 默认相等比较和哈希集合语义，像示例一样显式实现 Equals 与 GetHashCode。复杂创建或跨聚合约束由领域服务处理。业务冲突用 BusinessException 和集中错误码，多个正常结果保留具名类型。模块内部及同进程公开事件可复用 ABP 本地事件，跨进程另行定义版本化集成契约。权限回收、会话撤销保留同步执行。
