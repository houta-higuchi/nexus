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

- [ ] Integration Test 两个上下文映射不串用，合格聚合可读写，子实体无默认仓储，业务覆盖只执行一次。
- [ ] Integration Test 无 Web 服务也能加载，HasPendingModelChanges 为 false，索引和并发字段不变。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
