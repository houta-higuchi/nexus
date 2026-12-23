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

- [x] Unit Test 模拟立即执行、失败后恢复、取消与作用域销毁。
- [x] Integration Test 真实数据库验证默认 90 天和自定义 7 天留存、失败回滚及下轮独立事务。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0017](../../../docs/dotnet/framework/changes/0017-workers.md) 基于 `89fc3cd`，含 05 集成 `e1ab50f`、结构收口 `b067117`、main `ac45f34`。实际后台入口位于 IAM API 的 BackgroundServices。已与 12 核对注册位置，保留宿主专用装配。
- aspnet-core 下使用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2` 和 `Logging__LogLevel__Default=Warning`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-16.XXXXXXXX)`，下列后缀对应各轮目录。测试命令均追加 `-m:1 --logger trx --results-directory "$out"`。
- `dotnet restore framework/test/Nexus.BackgroundWorkers.Tests -m:1` 成功（`ZP1qGY7O`）。运行 `dotnet test framework/test/Nexus.BackgroundWorkers.Tests --no-restore`，新增日志测试依赖的 `BN42CHve` 轮省略 `--no-restore`。按通过/失败/跳过记录，启动及每日作用域从 `3hhQYrLs` 0/1/0 到 `o19WopU2` 1/0/0，失败恢复与取消从 `BN42CHve` 1/1/0 到 `23wlxPTv` 2/0/0，周期覆盖与独立事务从 `CngTW4bl` 2/1/0 到 `HJIG8WNO` 3/0/0，非法周期的启动校验从 `TEH6y7ju` 3/3/0 到 `hhC4mXes` 6/0/0。
- 执行 `dotnet restore Nexus.slnx -m:1` 和 `dotnet build Nexus.slnx --no-restore -m:1`，33 个项目，0 警告、0 错误。`dotnet test test/Nexus.Architecture.Tests --no-build` 121/0/0，以上产物在 `6PGCfigF`。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture&FullyQualifiedName!~Api_description_exposes'` 3/0/0（`u4LBCQG9`）。改动文档 137 条相对链接和 `git diff HEAD --check` 通过。
- Docker 曾因负载过高暂缓，恢复后执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture'` 4/0/0（`ty1GTrQX`），同命令筛选 `FullyQualifiedName~Auditing` 4/0/1（`uE60PStq`）。默认跳过 BrowserFact 个人历史浏览器用例。真实 PostgreSQL 验证默认 90 天与自定义 7 天留存，新增用例从实际宿主精确推进至截止时刻、下一日模拟事务提交失败，再推进一日由不同事务提交，审计 HTTP 查询确认保留及清除。
- 实施提交 `3abf98c`，同步 12 集成版 `90d76d3` 的合并提交为 `450c143`。保留 NexusAspNetCoreModule、专用管道及 NexusBackgroundWorkersModule，解决方案、项目及文档入口均保留双方增量。合并后重复上述还原与构建，41 个项目，0 警告、0 错误。运行 `dotnet test test/Nexus.Architecture.Tests --no-build` 121/0/0（含还原与构建日志，`T7mzo6Df`），`dotnet test framework/test/Nexus.BackgroundWorkers.Tests --no-build` 6/0/0（`mFxuGw57`），`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture|FullyQualifiedName~Auditing'` 8/0/1（`BX2s13gN`）。合计 135 通过、0 失败、1 默认跳过的浏览器用例，未运行浏览器或全量回归。复核相对文档链接 158 条及 `git diff --check 90d76d3`。
- 本单集成提交 `0ad5535` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
