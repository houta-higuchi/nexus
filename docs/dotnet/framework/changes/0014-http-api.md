# 0014 HTTP 发布、错误与契约边界

[工单 13](../../../../.scratch/dotnet-framework/issues/13-http-api.md) · [设计 Q12、27、33、36–37](../../../../.scratch/dotnet-framework/design.md)

## 背景与基线

结构收口 b067117，实施基线 ac45f34。从 39e9e0f 建树，已核对 08（5ae3eaf）、10（39e9e0f）、12（90d76d3）的集成历史。IAM 用显式控制器与 AdminFilter 维护路由、权限和错误。个人资料冲突保留 412。通用架构检查识别 RemoteService 声明，普通宿主已有 MVC 端点管道，标准应用服务尚无按声明发布的入口。

## 内容、范围与影响

新增 Nexus.HttpApi 与独立测试，复用 Volo.Abp.AspNetCore.Mvc 与 Nexus.Application.Contracts，注册显式控制器或按选择发布只读及 CRUD 服务。测试宿主复用 Nexus.AspNetCore、TestHost 与集成测试基座。IAM HttpApi 依赖 NexusHttpApiModule，保留现有控制器。核对架构检查、真实 API 描述、端点清单、参数绑定、权限和协议错误。更新解决方案、组件说明和现行文档。

不涉及范围包括 IAM 自动发布、成功响应包装、已发布契约变化、OAuth、数据模型及迁移、生产示例业务和依赖版本调整。

## 实施结果

[Nexus.HttpApi](../../../../aspnet-core/framework/src/Nexus.HttpApi/README.md) 通过 ABP MVC 将具名标准契约的接口方法映射为端点，具体服务必须直接声明发布。真实宿主验证只读和 CRUD 分别为两条和五条路由，未声明、仅继承标记、缺具名契约和额外公开方法均不发布。模块按错误码配置冲突状态，框架处理校验及依赖异常，在认证方案未写正文时补充 ABP 错误结构。IAM 只改显式装配，保留 AdminFilter、ProfileFilter 的权限与协议处理。

普通宿主需要在 ConfigureServices 时加入应用程序集，单独配置 ABP 约定未生成预期路由，故由注册扩展同时完成。认证方案由测试宿主显式提供。没有新增依赖版本、公开契约或数据库变更。

解决方案 43 个项目构建零警告、零错误。通用架构 122、独立 HTTP 12、IAM 应用 20、IAM 架构 5、IAM 协议和权限回归 7 项通过，均无失败或跳过。IAM 使用默认 Testcontainers。全量和浏览器回归由收口工单执行。命令和分轮证据见工单 13。
