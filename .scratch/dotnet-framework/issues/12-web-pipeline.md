Status: ready-for-agent
Blocked by: 05, 11

# 12 宿主启动与默认请求管道

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q2、8–15 · [前置 05](05-domain.md) · [前置 11](11-http-client.md)

## Nexus.AspNetCore

**现有入口**　IAM Host/Program.cs、IamCorrelationMiddleware，AuthServer/Program.cs、AuthCorrelationMiddleware、AuthTransactionMiddleware，GatewayRequestMiddleware。

实现普通启动器与独立管道模块，接入三个宿主，去除重复关联中间件。保留构建替换入口、宿主扩展点和协议例外。只向可信内部目标传播关联值，验证网关到下游往返。按规格启用基础健康检查与开发期文档。

**验收示例**　普通 Host 只调用 NexusApplication.RunAsync<TModule>(args)。

## 技术约束与不涉及范围

特殊宿主能够自行构建，保证中间件顺序及单次挂载。

**不涉及范围**　强制所有宿主统一认证方案、事务或异常响应体。

## 验收条件

- [ ] Integration Test 正常、拒绝及异常均返回唯一关联头，内部日志与审计可关联，伪造输入被替换，敏感内容不落日志。
- [ ] Integration Test 事务外捕获异常、登录失败提交、拒绝记录、静态资源入口校验、503 no-store、生产环境文档开关均符合预期。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
