# 架构与边界

[返回入口](README.md) · [设计规格](../../../.scratch/dotnet-framework/spec.md)

Framework 收纳可独立使用、可验证且不依赖具体业务规则的技术能力。一个实际消费者也可以作为提取起点。先检查 .NET、ABP 和已接入库的现有能力，优先减少重复装配。

| 决策点 | 技术组件负责 | 使用方负责 |
|---|---|---|
| Web | 请求关联、日志、异常和默认执行顺序 | 协议、认证方案、外部信任与事务例外 |
| Application | 查询组合、校验、映射注册和授权执行 | 权限声明、用例和领域调用 |
| Domain | 可选基础能力、时间、错误与资源机制 | 不变量、业务结果、审计语义 |
| EF Core | 标准仓储、配置发现、异常分类 | DbSet、索引、并发规则、迁移及锁 |
| Infrastructure | 连接、调度、作用域和选项验证 | 失效策略、数据归属和失败语义 |

## 选择接入路径

- **普通 API** 用 [NexusApplication](../../framework/src/Nexus.AspNetCore/README.md) 启动并加载根模块。默认公开 `/health`，仅开发环境映射 OpenAPI。宿主声明认证方案，业务服务按操作授权。[示例](getting-started.md)通过 TestServer 验证约定发布、聚合行为和仓储读写。
- **已有 Web 宿主** 在 [IAM API](../../services/src/Nexus.Iam.HttpApi.Host/README.md)、[认证中心](../../services/src/Nexus.AuthServer/README.md) 和[网关](../../gateways/src/Nexus.WebGateway/README.md) 关闭普通 API 管道，复用关联、日志与外层异常处理。IAM 保留管理端拒绝审计，认证中心控制登录事务和 Cookie 签发时机，网关在读取静态文件前校验来源。
- **数据库初始化** 由 [DbMigrator](../../services/src/Nexus.DbMigrator/README.md) 串行执行迁移和种子。业务实例独立启动。示例在隔离数据库使用自己的迁移，不接入 IAM。
- **领域类型** 直接复用 [ABP 领域约定](../../framework/test/Nexus.Domain.Tests/README.md)，没有额外的 Nexus.Domain 生产项目。错误资源查找由 [Nexus.Domain.Shared](../../framework/src/Nexus.Domain.Shared/README.md) 提供，错误码和本地化文案归业务模块。
