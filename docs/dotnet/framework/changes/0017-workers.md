# 0017 周期任务与 IAM 审计清理

## 背景与前置

依据[工单 16](../../../../.scratch/dotnet-framework/issues/16-workers.md)和[设计 Q56、Q61](../../../../.scratch/dotnet-framework/design.md)，在集成版 `89fc3cd` 上实施。已核对结构收口 `b067117`、main `ac45f34` 和 05 集成 `e1ab50f` 为祖先。

## 行为基线

IAM API 的 AuditCleanup 使用 PeriodicTimer，启动即执行，此后每 24 小时串行执行。每轮 Autofac Owned 创建新作用域，AuditCleanupJob 包裹工作单元并向本地安全历史服务传 UTC 时间。IAM 仅清理严格早于截止时间的 Nexus 和 Nexus.DbMigrator 事件，Audit:RetentionDays 默认 90，允许正整数覆盖。既有 AuditTests 从应用服务直接清理，经审计 HTTP 接口验证默认 90 天、自定义 7 天及外层事务回滚。

## 内容与范围

将周期调度、取消、每轮作用域、可选独立事务及失败日志提取到 Nexus.BackgroundWorkers。IAM API 注册本地清理任务，留存及删除条件继续由 IAM 管理。以公开的托管服务生命周期和可控时间验证执行、恢复及资源释放，以真实数据库和 HTTP 验证审计清理结果。

## 不涉及范围

不改变 IAM 业务留存、审计接口、数据库结构及迁移、其他宿主任务或部署拓扑。不引入调度服务器、分布式锁或集群唯一执行承诺。

## 影响分析

新增 framework/src/Nexus.BackgroundWorkers、framework/test/Nexus.BackgroundWorkers.Tests 和解决方案、文档入口。技术模块引用 Microsoft.AspNetCore.App、Volo.Abp.Autofac 和 Volo.Abp.Uow 10.7.1，通过 AbpAutofacModule 与 AbpUnitOfWorkModule 装配。IAM API 宿主显式引用项目并加载 NexusBackgroundWorkersModule。测试复用 Nexus.TestBase、xUnit 和现有测试 SDK，集中声明 Microsoft.Extensions.TimeProvider.Testing 与 Microsoft.Extensions.Diagnostics.Testing 10.0.0。IAM 集成测试也使用前者推进计时器。无框架到业务模块的反向依赖。

## 最终实施结果

[Nexus.BackgroundWorkers](../../../../aspnet-core/framework/src/Nexus.BackgroundWorkers/README.md) 基于 PeriodicTimer 串行调度，异步释放每轮 Autofac Owned 作用域。可选事务以 requiresNew 启动，异常或取消时不提交。失败仅记录任务名和异常类型。IAM API 明确选择启动执行、24 小时周期和独立事务。[AuditCleanupJob](../../../../aspnet-core/services/src/Nexus.Iam.HttpApi.Host/BackgroundServices/AuditCleanupJob.cs) 仅将 UTC 时间和取消令牌传给原安全历史服务。未改变 IAM 应用契约、留存条件或数据库。

独测 6 项、通用架构 121 项、IAM 完整架构 4 项、IAM 审计 4 项通过，默认跳过浏览器 1 项，初次构建 33 个项目。合并 12 的宿主管道后构建 41 个项目，0 警告、0 错误，同组测试复验 135 通过、0 失败、1 默认跳过的浏览器用例。命令、产物及阶段性结果见[工单 16](../../../../.scratch/dotnet-framework/issues/16-workers.md)。Docker 恢复后，实际宿主和隔离 PostgreSQL 验证了默认和自定义留存、严格早于截止时间的条件，以及事务提交失败后下一轮恢复。无业务行为偏差。
