# 0010 通用应用服务、查询与输出映射

## 背景与行为基线

[工单 09](../../../../.scratch/dotnet-framework/issues/09-application.md) 从 06 集成 `8a09e36` 建树，含 07 集成 `89fc3cd`。已核对结构收口 `b067117` 与 main `ac45f34`。现有 PageInput 负责页码与排序校验，AddNexusDbContext 注册聚合根仓储。IAM 在模块中启用 Mapperly，业务应用按 Code 排序，每页 50 项，更新保留 Name、Home、Enabled 和 Icon 并发检查。

## 内容与范围

按 Q4、21、27、28、31、37 增加独立的只读与 CRUD 契约、应用服务、数据库投影、稳定分页与模块映射。通过公开查询组合验证白名单、同名翻页与空页。通过 ABP 服务接口和 PostgreSQL 验证授权、领域写入、查询列和只读边界。复验 IAM 模块映射、真实管理接口和过期更新拒绝。

## 不涉及范围

不改已发布的 IAM 契约、权限、HTTP 路由、持久化、数据库迁移或部署。不向 Application 引入 EF Core 或数据库驱动，不用映射器写聚合。约定发布、操作审计与完整示例归后续工单。

## 影响分析

新增 Nexus.Application 和 Nexus.Application.Tests，更新 Nexus.slnx。Nexus.Application.Contracts 保持纯 .NET。应用组件引用契约及既有 Volo.Abp.Ddd.Application、Volo.Abp.Mapperly，加载对应 ABP 模块。测试使用原有项目夹具、PostgreSQL 适配、xUnit 与 Riok.Mapperly。IAM 应用层引入应用组件及模块，继续在本项目启用源生成器。无新包版本或跨业务模块引用。

## 最终实施结果

[通用应用组件](../../../../aspnet-core/framework/src/Nexus.Application/README.md) 已实现只读、CRUD、按操作授权、资源范围、强类型分页与模块输出映射。创建与更新由派生服务实现领域钩子。IAM 复用只读映射，继续按模块一次启用 Mapperly。业务应用没有 ABP 实体主键，列表按 Code 固定分页且无需总数，更新依赖跟踪原值。保留专用仓储，其他查询和锁的核对结果见 [IAM 应用层](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application/README.md)。

[验证记录](../../../../.scratch/dotnet-framework/issues/09-application.md#comments) 中，37 个项目构建成功，0 警告、0 错误。按最后一次有效结果统计，架构 121、契约 18、应用组件 5、IAM 应用 20、IAM 集成 7，共 171 通过，0 失败、0 跳过。Docker 响应不稳定，数据库相关验证在独立副本使用本机 PostgreSQL 16.16，覆盖 SQL 列、工作单元、HTTP 与并发行为，未覆盖容器生命周期。未运行全量与浏览器回归。回退时须先撤回依赖这些基类的后续用例，再一起撤回 IAM 映射接入与本单组件，保留 06、07 及既有迁移。
