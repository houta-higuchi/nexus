# 0011 试运行读取等待目标锁的集成测试

## 变更背景

[#314](https://github.com/houta-higuchi/nexus/issues/314) 的[总审回归](0009-integration-review.md)在 7e678626 复测时，读取试运行等锁的用例在轮询 20 秒后超时。隔离 PostgreSQL 16.16 复现了一个会漏报的时序。持锁事务首次访问 `pg_stat_activity` 后才建立读取连接，独立连接已能确认读取被阻塞，持锁事务的原查询仍连续返回假。清除该事务的统计快照后立即返回真。

## 变更内容与范围

File 功能测试修正。仅修改[方案版本集成测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/SchemeVersionTests.cs)中等待目标行锁的观察方式。通过实时锁信息核实本连接确实阻塞了读取，再把宿主时钟推进至原材料到期点，释放行锁并断言拒绝读取。保留 20 秒超时。

## 不涉及范围

不修改服务、试运行期限、授权与审计、数据库模型、其他测试或公共夹具。不操作共享库，不发布或部署。

## 影响分析

复用隔离 PostgreSQL 和本地 File 宿主，不增加依赖。无页面、HTTP 路由、任务、清单、网关、角色或执行器配置变化。沿用[读取试运行的授权规则](../authorization.md)，本地验证不涵盖生产授权。

## 最终实施结果

### 复现与修正

1. 用独立 PostgreSQL 容器建立三个会话。持锁会话 88 锁定一行并执行原查询，读取会话 95 随后连接并请求同一行锁。第三个会话确认 `88 = ANY(pg_blocking_pids(95))` 为真。会话 88 的原查询两次返回假，调用 `pg_stat_clear_snapshot()` 后返回真。提交后 95 才读到目标行。
2. 未修改的用例单跑通过。在同一 Testcontainers 用例里临时清理本测试数据库的空闲连接，让持锁事务先查询 `pg_stat_activity`，再调用 `GetTrialAsync`。第三个连接查到读取进程 141 正等待持锁进程 91 的事务 ID 锁，91 仍在轮询。原测试在 20 秒上限处抛出 `TaskCanceledException`。
3. 改查 `pg_locks` 中尚未授予的锁，用 `pg_blocking_pids` 确认阻塞者是本连接。若读取提前结束，直接报告异常或提前成功的断言失败。相同强制时序下，推进时钟并释放锁后得到 `Nexus.File:SchemeTrialRequired`。提交版本移除了临时的连接池和快照操作。原始总审日志仅记录轮询超时，未保留当时的会话状态。

### 自动化验证

在 `aspnet-core/` 下使用标准 Testcontainers 夹具和 `postgres:16-alpine` 隔离容器。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx --no-restore -m:1
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
file=modules/file/test/Nexus.File.IntegrationTests
for i in 1 2 3; do
  dotnet test "$file" --no-build -m:1 --filter 'FullyQualifiedName~Renewed_grant'
done
dotnet test "$file" --no-build -m:1 --filter 'FullyQualifiedName~Recognition.SchemeVersionTests'
```

- Build Verification · Debug 全解构建零警告、零错误。
- Static Analysis · 架构测试 183 项全部通过。变更记录目录、3 个本地链接和补丁空白检查通过。
- Integration Test · 目标用例连续独立运行三次均通过，每次均返回 `Nexus.File:SchemeTrialRequired`。随后方案版本组 8 项全部通过，含该用例，零跳过。未重复计数。
