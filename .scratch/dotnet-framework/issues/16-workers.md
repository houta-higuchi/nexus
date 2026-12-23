Status: ready-for-agent
Blocked by: 05

# 16 周期任务与审计清理迁移

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q56、61 · [前置 05](05-domain.md)

## Nexus.BackgroundWorkers

**现有入口**　IAM Host/Auditing/AuditCleanup.cs、AuditCleanupJob.cs，SecurityHistoryAppService，AuditTests。

提取调度、作用域、时间、取消和失败日志。保留启动即执行、每 24 小时一次和每轮独立工作单元。IAM 管理留存及清理谓词。

**验收示例**　可控时间推进一天触发下一轮，不发生进程内重叠。

## 技术约束与不涉及范围

每轮创建独立作用域和工作单元，不捕获作用域服务。

**不涉及范围**　强制引入调度服务器或集群锁、改变留存策略。

## 验收条件

- [ ] Unit Test 模拟立即执行、失败后恢复、取消与作用域销毁。
- [ ] Integration Test 真实数据库验证默认 90 天和自定义 7 天留存、失败回滚及下轮独立事务。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
