Status: ready-for-agent
Blocked by: 02

# 07 ABP 应用服务追踪

## 交付内容

开发者能在请求时间线上区分应用服务、嵌套服务和手动标记的业务步骤。提供使用原生 ActivitySource 的扩展示例，支持按配置关闭自动拦截。

[规格](../spec.md)用户故事 5、9、18、20。对应[验收标准](../../../docs/framework/observability/acceptance.md) A03、A04。

## 验收条件

- [ ] Integration Test　通过 HTTP 和本地依赖注入分别调用应用服务，覆盖直接继承 ABP 基类的实现。每次实际执行只有一个对应服务 Span。
- [ ] Integration Test　嵌套调用、异步等待和手动步骤的父子关系、耗时及结果正确，异常后上下文不泄漏到下一次调用。
- [ ] Integration Test　关闭自动拦截后仍可观察 HTTP 和手动步骤。授权拒绝、返回结果、异常及工作单元回滚行为保持不变。

## Comments
