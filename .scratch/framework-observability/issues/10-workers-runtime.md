Status: ready-for-agent
Blocked by: 02

# 10 后台任务与 .NET Runtime 监测

## 交付内容

在独立 Worker 和现有 IAM 周期任务中查询每次执行的结果、耗时和最近执行时间，并在相同窗口对照各进程的 CPU、内存、GC 和线程池指标。

[规格](../spec.md)用户故事 12、13、19、20、35。对应[验收标准](../../../docs/framework/observability/acceptance.md) A02、A04、A05。

## 验收条件

- [ ] Integration Test　用可控时间触发启动执行、周期执行、异常和停机取消。每轮独立追踪包含事务提交及作用域释放，失败和取消分开统计。
- [ ] Integration Test　任务异常后下轮可继续，正常停止不误记故障。任务串行、事务回滚和重试语义保持原状。
- [ ] Integration Test　独立 Worker 和控制台可选注册，无 Web 管道依赖。观测到带服务和实例属性的运行时指标，任务标签使用稳定名称。

## Comments
