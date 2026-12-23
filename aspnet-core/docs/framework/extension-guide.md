# 扩展指南

[返回入口](README.md) · [组件边界](architecture.md)

## 从默认行为开始

| 需求 | 扩展位置 | 需要验证 |
|---|---|---|
| 增加目录查询或 CRUD | [应用服务](../../framework/src/Nexus.Application/README.md) 的 AuthorizeAsync、Scope、Filter、Sort 和领域写入方法 | 直接调用和 HTTP 都检查操作权限与数据范围，排序以唯一键收尾 |
| 使用 PostgreSQL 特有条件 | [示例的专用查询](../../framework/test/Nexus.Sample.IntegrationTests/SpecialQueries/EfCoreProductSearchRepository.cs) 仅暴露专用接口 | 同时解析默认仓储，覆盖命中和未命中 |
| 保留已有 API | [显式控制器](../../framework/src/Nexus.HttpApi/README.md) 实现并注入原契约 | 对照实际路由与 API 描述，每个操作只出现一次 |
| 调整超时与关联 | [命名客户端](../../framework/src/Nexus.HttpClients/README.md) 分别配置超时和受信目标，接收端另行配置[证书信任](../../framework/src/Nexus.AspNetCore/README.md#关联与日志) | 外部关联值被替换，受信调用的日志与审计可关联 |
| 增加周期任务 | [后台任务](../../framework/src/Nexus.BackgroundWorkers/README.md) 声明周期、首次执行与事务要求 | 失败回滚后下一轮能独立提交，取消时释放作用域 |

## 何时保留专用逻辑

1. 先用现有机制解决问题。只有参数不同，按组件 Options 覆盖。有特殊调用时机，优先使用现有生命周期。不要为复用几行代码引入全量依赖。
2. 需要数据库行锁、条件批量更新或特定查询计划时，在业务 Domain 定义所需接口，EF Core 实现。普通过滤和投影在 Application 的工作单元内执行。
3. 涉及特定路由、绑定、下载、OAuth 或额外事务要求时，保留显式控制器或专用端点。验证发布清单和直接调用权限，避免二次发布。
4. 如需 Redis 原子操作，复用 [Nexus.Redis](../../framework/src/Nexus.Redis/README.md) 提供的连接，业务组件仍负责原子条件及失败行为。票据刷新必须保留旧值和持有者校验。
5. 新组件记录当前重复点、使用方、依赖图、默认值、覆盖方式与兼容性。补充独立测试和真实调用方回归后再删除原实现。

详细验证方式见[测试规范](../testing.md)。[后续计划](../../../.scratch/dotnet-framework/design.md#后续建设条件)中，P1 模板、脚手架和 Analyzer 等待装配接口或正反例稳定，普通缓存、锁和远程代理按实际用例引入。P2 在跨服务可靠投递或文件处理需求明确后再评估消息、存储与文档组件。
