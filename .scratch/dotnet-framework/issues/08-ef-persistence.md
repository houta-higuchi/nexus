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

- [ ] Unit Test 覆盖唯一、外键、非空、死锁、连接异常和未知异常透传。
- [ ] Integration Test 真实 PostgreSQL 验证软删复用、并发、过滤恢复、批量更新与事务回滚，重复迁移无新增模型差异。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
