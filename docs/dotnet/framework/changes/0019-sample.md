# 0019 隔离的商品与分类接入样例

## 背景与行为基线

[工单 18](../../../../.scratch/dotnet-framework/issues/18-sample.md) 从 13 集成 `e5dde5a` 建树。已核对结构收口 `b067117` 与 main `ac45f34`。现有仓储、应用服务、HTTP 约定发布分别通过独立测试，尚无从空库迁移到 HTTP 读写的完整示例。

## 内容与范围

按 Q3、6、17、21、31、36–37、77 在 framework/test 验证 Product 标准 CRUD 与 Category 只读服务。公开 HTTP 验证输入、权限、写入、筛选与稳定分页、路由及删除后的可见性。用公开服务契约验证直接调用，用独立迁移及仓储验证软删除、审计与专用查询。静态检查标准路径的声明成本、生成迁移和工程边界。更新快速入门。

## 不涉及范围

不增加正式商品业务、部署单元、生产种子和迁移，不修改已有 HTTP 契约、持久化模型、IAM 或框架生产组件。

## 影响分析

新增 Nexus.Sample.IntegrationTests 并加入 Nexus.slnx。测试模块使用 Nexus.Application、Nexus.EntityFrameworkCore.PostgreSql、Nexus.AspNetCore、Nexus.HttpApi 和 Nexus.TestBase，引用纯测试夹具 Nexus.Integration.TestBase。复用现有 xUnit、测试 SDK、TestHost、EF Design、Mapperly 和 Roslyn 包版本。仅在测试目录创建独立数据库模型和迁移，架构检查按生成结构识别测试迁移。

## 最终实施结果

[样例项目](../../../../aspnet-core/framework/test/Nexus.Sample.IntegrationTests/README.md) 将模型、两次迁移和测试宿主隔离在 framework/test。[快速入门](../../../../aspnet-core/docs/framework/getting-started.md) 给出与编译源码一致的注册、DbSet、注入和启动片段。标准服务通过显式选择发布，读者不可写，分类无写路由。商品按前缀过滤，名称相同时按 Id 稳定翻页。专用查询只暴露 PostgreSQL ILIKE 模式接口，默认仓储独立可用。

首次运行显示迁移夹具需要 NexusTestBaseModule 提供拦截器，带时区的审计列要求 ABP 使用 UTC。已补齐两处声明。软删除可能刷新修改时间，修改审计在删除前独立检查。集成项目中的 EF 迁移没有统一的生成标记，在原规则外增加路径、时间戳、命名空间、同名分部类、基类与 Up、Down 声明联合检查，保留全部生成文件原貌。

[验证记录](../../../../.scratch/dotnet-framework/issues/18-sample.md#comments) 包括 44 项目构建零警告、零错误，无待迁移差异。样例 13、通用架构 127、IAM 架构 5，共 145 项通过，0 失败、0 跳过。未运行解决方案全量与浏览器回归。回退时撤回本单测试项目、规则增量与文档入口，无生产数据库操作。
