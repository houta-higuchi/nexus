Status: ready-for-agent
Blocked by: 02

# 10 后台任务与 .NET Runtime 监测

## 交付内容

在独立 Worker 和现有 IAM 周期任务中查询每次执行的结果、耗时和最近执行时间，并在相同窗口对照各进程的 CPU、内存、GC 和线程池指标。

[规格](../spec.md)用户故事 12、13、19、20、35。对应[验收标准](../../../docs/framework/observability/acceptance.md) A02、A04、A05。

## 验收条件

- [x] Integration Test　用可控时间触发启动执行、周期执行、异常和停机取消。每轮独立追踪包含事务提交及作用域释放，失败和取消分开统计。
- [x] Integration Test　任务异常后下轮可继续，正常停止不误记故障。任务串行、事务回滚和重试语义保持原状。
- [x] Integration Test　独立 Worker 和控制台可选注册，无 Web 管道依赖。观测到带服务和实例属性的运行时指标，任务标签使用稳定名称。

## Comments

### 2026-12-24 任务和进程监测

依据[实施记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)，从 `5b6c38d` 开始，验证 IAM 前同步至 `6715035`。使用 .NET SDK 10.0.107，在 `aspnet-core/` 下限制 `DOTNET_PROCESSOR_COUNT=1` 和 `-m:1`。还原时通过 `-p:NuGetAudit=false` 跳过外部漏洞审计。

- Integration Test　`dotnet test framework/test/Nexus.BackgroundWorkers.Tests --no-restore` 通过 8/8。可控时间触发启动成功、执行异常和停机取消。三个独立根 Span 均包含释放作用域的子 Span，各结果分别计数一次，首轮耗时 2 秒，最近结束时间等于可控时钟。关闭任务追踪后不生成任务根，指标归属独立 Worker，原有串行与事务测试通过。参见[任务契约](../../../aspnet-core/framework/src/Nexus.BackgroundWorkers/README.md#任务监测)。
- Integration Test　`dotnet test framework/test/Nexus.Observability.Tests --no-restore --filter FullyQualifiedName~RuntimeTests` 通过 1/1。两个非 Web 宿主通过回环接收端核对独立资源标识、CPU 比例、驻留内存、托管堆、GC 次数和线程池线程数，指标周期 1 秒。参见[运行时指标](../../../aspnet-core/framework/src/Nexus.Observability/README.md#运行时和周期任务)。
- Integration Test　`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter FullyQualifiedName~AuditCleanupTests` 通过 1/1。真实 PostgreSQL 上验证首次截止保留、提交异常后回滚、次日新事务完成清理。三轮 `AuditCleanupJob` 的 OTLP 根 Span 依次成功、失败、成功。IAM 在监测模块注册后装配周期任务，确保首轮和停机都处在采集生命周期内。
- Build Verification、Static Analysis　三个测试项目及其引用随测试构建通过。脚本遍历 47 个项目的显式引用，检查无循环、Framework 生产项目不跨入业务项目，业务生产模块不直接引用采集组件。相对链接和 `git diff --check` 通过。未运行全量解决方案和平台回查，任务面板由工单 14 验收。
