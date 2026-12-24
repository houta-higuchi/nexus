Status: ready-for-agent
Blocked by: None

# 01 建立 File 模块、宿主和独立迁移

## 交付内容

按架构建立七个模块项目、API 与 Worker 宿主和测试项目。让 DbMigrator 分别调度 File 与 IAM。

[实施规格](../spec.md) · [对应设计](../../../docs/file/architecture.md) · 阶段 1 · F01 F03

## 验收条件

- [ ] Build Verification　解决方案构建通过，两个宿主可以独立装配和启动，业务宿主启动时不执行迁移。
- [ ] Static Analysis　仅允许新增 Storage 对本模块 Domain 的必要引用，其他模块不能引用 File 实现。架构测试覆盖允许与拒绝样例。
- [ ] Integration Test　隔离 PostgreSQL 空库可独立迁移 nexus_file，重复执行不重复建表，现有 IAM 迁移回归通过。

## Comments
