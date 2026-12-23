# 快速入门目标

[返回入口](README.md) · [示例验收工单](../../../.scratch/dotnet-framework/issues/18-sample.md)

下表用于验收新模块的开发体验。[DbContext 与仓储](../../framework/src/Nexus.EntityFrameworkCore/README.md) 已有[可运行示例](../../framework/test/Nexus.EntityFrameworkCore.Tests/README.md)。普通启动器已提供[接入说明](../../framework/src/Nexus.AspNetCore/README.md)和[运行测试](../../framework/test/Nexus.AspNetCore.Tests/Hosting/HostTests.cs)。当前工程按[现行目录规范](../project-structure.md)和[编码约定](../coding-conventions.md)接入。

| 步骤 | 开发者编写 | 从测试观察的结果 |
|---|---|---|
| 1 | 定义 Product 聚合和只读 Category | 普通实体不引入 HTTP 或 EF |
| 2 | 继承 AbpDbContext，声明 DbSet，模块调用 AddNexusDbContext | 可解析通用仓储，专用配置被发现一次 |
| 3 | 声明 DTO、映射、输入和权限 | 默认分页 20，非法页码和越权请求被拒绝 |
| 4 | 选择 CRUD 或只读契约，显式选择远程发布 | 无手写转发控制器，Category 没有写端点 |
| 5 | 引入 Web 模块并调用普通启动器 | 无手写请求管道，响应带单一关联 ID |
| 6 | 生成并检查示例迁移，在测试库执行 | 创建、查询、分页、审计和软删除结果正确 |

代码草案见[详细设计](../../../.scratch/dotnet-framework/design.md)。示例落地后以真实可编译文件和运行命令替换步骤中的草案引用。所有示例仅用于隔离验证。
