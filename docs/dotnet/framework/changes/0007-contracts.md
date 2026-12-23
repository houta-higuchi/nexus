# 0007 通用分页契约与参数校验

## 背景与行为基线

[工单 06](../../../../.scratch/dotnet-framework/issues/06-contracts.md) 基于 `f9c0de6` 建树，已核对结构收口 `b067117`、main `ac45f34` 和 05 集成 `e1ab50f`。IAM 管理查询重复校验页码和乘积。用户默认每页 20、最多 100，会话与审计固定 20，角色、权限、应用和客户端固定 50，其中应用与客户端至多 40,000,000 页。用户和会话返回原有 total/items，其他列表返回数组。非法分页仍须返回 HTTP 400 和原应用服务错误。

## 内容与范围

按 Q27、29–30、32、47 提供新列表输入、具名结果、排序白名单和安全分页校验。IAM 应用层适配原有管理接口。先通过真实 HTTP 及应用接口固化行为，再用纯单元测试验证新契约、接入后复验消费者。为 09 与 18 提供接入示例。

## 影响分析

新增纯 .NET 项目 Nexus.Application.Contracts 与单测 Nexus.Application.Contracts.Tests，加入 Nexus.slnx。Nexus.Iam.Application 引用新纯库。测试复用已集中管理的测试 SDK、xUnit 与运行器。无新增包版本、生产包、ABP Module 或 DependsOn。框架不依赖 IAM、EF Core 或 HTTP。

## 不涉及范围

不修改现有 HTTP 路由、参数、公开 IAM DTO、页大小、权限、持久化和迁移。不在契约层组合数据库查询或发布新服务。

## 实施结果

[分页组件](../../../../aspnet-core/framework/src/Nexus.Application.Contracts/README.md) 提供 PageInput、PageResultDto 和 Data Annotations 校验。排序按查询声明完整允许值，默认拒绝显式排序。直接调用 GetOffset 同样执行校验。新查询结果使用 long 总数。IAM 的七个管理列表通过 [PageLimits](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application/Pagination/PageLimits.cs) 复用数值校验，保留原 DTO、参数、固定页大小和业务上限。

接入前旧版宿主和直接调用基线 2 项通过。解决方案构建成功，0 警告、0 错误。按最后有效结果共 165 项通过、0 失败、0 跳过。命令和各轮结果见[工单记录](../../../../.scratch/dotnet-framework/issues/06-contracts.md#comments)。

Docker 创建和释放隔离容器时曾超时或返回 500。停用 Ryuk 的对照轮已核对并回收两个临时容器。临时调整释放顺序的实验未能启动容器，夹具源码已恢复。最终在独立副本用本机 PostgreSQL 16.16 启动隔离数据库，重新编译测试，保留原迁移、应用程序集和断言。HTTP 分页和 API 描述两项均通过。该轮未验证容器和镜像网络，按[工单 19](../../../../.scratch/dotnet-framework/issues/19-acceptance.md) 继续用标准环境复验。临时运行器未纳入仓库。
