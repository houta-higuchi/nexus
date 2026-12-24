# Nexus Framework

在 `aspnet-core/` 使用 .NET 10 SDK 和 Docker，执行 `dotnet test framework/test/Nexus.Sample.IntegrationTests`，从[快速入门](getting-started.md)跟踪一次创建商品的请求。已有 IAM 宿主按[兼容基线](baseline.md#框架接入后的差异)保留原协议和事务。

组件按需引用，包版本由 [Directory.Packages.props](../../Directory.Packages.props) 管理。了解实际装配见[项目依赖图](dependency-graph.md)，执行回归见[测试说明](../testing.md)。

| 我要了解 | 阅读入口 |
|---|---|
| 如何独立运行架构检查 | [Nexus.Architecture.Tests](../../test/Nexus.Architecture.Tests/README.md) |
| 如何启动测试模块和隔离环境 | [模块与测试时钟](../../framework/test/Nexus.TestBase/README.md) · [容器与宿主](../../framework/test/Nexus.Integration.TestBase/README.md) |
| 如何在宿主启动时读取 Nacos 配置 | [Nexus.Configuration.Nacos](../../framework/src/Nexus.Configuration.Nacos/README.md) |
| 如何按周期运行独立事务并处理失败 | [Nexus.BackgroundWorkers](../../framework/src/Nexus.BackgroundWorkers/README.md) |
| 如何识别浏览器并保留调用方的回退文字 | [Nexus.Core](../../framework/src/Nexus.Core/README.md) |
| 如何跨副本读取票据并保持站点隔离 | [Nexus.DataProtection](../../framework/src/Nexus.DataProtection/README.md) |
| 如何本地化错误和选用领域类型 | [共享错误资源](../../framework/src/Nexus.Domain.Shared/README.md) · [领域约定](../../framework/test/Nexus.Domain.Tests/README.md) |
| 如何校验分页、限制排序并保留 IAM 参数 | [分页契约](../../framework/src/Nexus.Application.Contracts/README.md) |
| 如何实现只读与 CRUD 服务、投影和输出映射 | [Nexus.Application](../../framework/src/Nexus.Application/README.md) · [调用示例与测试](../../framework/test/Nexus.Application.Tests/README.md) |
| 如何接入聚合仓储与上下文映射 | [EF Core](../../framework/src/Nexus.EntityFrameworkCore/README.md) · [PostgreSQL](../../framework/src/Nexus.EntityFrameworkCore.PostgreSql/README.md) |
| 如何发布只读与 CRUD API 并保留特殊协议 | [Nexus.HttpApi](../../framework/src/Nexus.HttpApi/README.md) · [端点与错误验证](../../framework/test/Nexus.HttpApi.Tests/README.md) |
| 如何配置出站 HTTP 与受信目标 | [Nexus.HttpClients](../../framework/src/Nexus.HttpClients/README.md) |
| 如何注册 Redis 和使用可选健康检查 | [Nexus.Redis](../../framework/src/Nexus.Redis/README.md) · [BFF 票据与租约](../../framework/src/Nexus.Bff/README.md) |
| 如何接入监测中心并排查导出故障 | [宿主和平台配置](../../../docs/framework/observability/deployment.md) · [原生埋点与诊断](../../framework/src/Nexus.Observability/README.md) |
| 如何启动普通 API 和控制关联来源 | [Nexus.AspNetCore](../../framework/src/Nexus.AspNetCore/README.md) · [宿主测试](../../framework/test/Nexus.AspNetCore.Tests/README.md) |
| 如何复验 IAM 与现有宿主 | [兼容基线](baseline.md) |
| 什么能力可以上移 | [架构与边界](architecture.md) |
| 项目能引用哪些层 | [依赖方向](dependency-graph.md) |
| 如何运行 Product 与 Category 隔离样例 | [快速入门](getting-started.md) |
| 何时保留专用实现 | [扩展指南](extension-guide.md) |
| 用户故事、验收场景与首期范围 | [正式规格](../../../.scratch/dotnet-framework/spec.md) |
| 全部决策、实施顺序、验收命令 | [详细设计与工单索引](../../../.scratch/dotnet-framework/design.md) |

[首期验收](../../../.scratch/dotnet-framework/issues/19-acceptance.md)记录实测版本、命令、结果与回退依据。[后续建设条件](../../../.scratch/dotnet-framework/design.md#后续建设条件)列出 P1 和 P2 的范围。

当前开发遵循[后端规范](../../AGENTS.md)。每项能力接入后更新所属组件 README、实际路径、默认值和可运行示例，注明测试方式及扩展限制。
