Status: ready-for-agent
Blocked by: 02

# 03 分离 DbContext、实体配置和仓储实现

按[实施计划](../spec.md)的共同要求执行。将 IamDbContext 与设计时工厂分文件。用 ConfigureIam 聚合独立实体配置，保留 ABP 配置顺序。仓储实现改用 EfCore 前缀并同步注册、README 与拦截器说明。

## 不涉及范围

更换数据库、改写历史迁移、改变锁或事务语义、更新共享数据库。

## 验收条件

- [ ] Build Verification 验证设计时工厂和迁移项目可加载，比较迁移清单与模型快照，目录调整不得产生数据库变更。
- [ ] Integration Test 在隔离 PostgreSQL 上验证空库迁移、重复初始化、软删除唯一索引、并发标记和仓储解析。

## Comments
