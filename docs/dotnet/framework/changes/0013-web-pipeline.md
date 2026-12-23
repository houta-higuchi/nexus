# 0013 普通宿主启动与通用请求管道

[工单 12](../../../../.scratch/dotnet-framework/issues/12-web-pipeline.md) · [批准的 Q2、Q8–15](../../../../.scratch/dotnet-framework/design.md#web-宿主)

## 背景与行为基线

结构收口 b067117、本地 main ac45f34、05 e1ab50f 与 11 612b653 均已在集成 e882f48。IAM 与认证中心分别生成关联值，网关使用 YARP 代理。登录失败仍需保存计数及安全审计，IAM 拒绝记录独立提交，网关在静态文件前检查来源，依赖失败返回 503 禁止缓存。详见[兼容基线](../../../../aspnet-core/docs/framework/baseline.md)。

## 内容与范围

在 framework 分离普通启动与通用请求管道。通过公开 HTTP 验证默认健康检查、文档环境、唯一关联头、日志、拒绝与异常处理。三个宿主复用外层关联、请求日志与异常处理。网关仅向配置的 HTTPS API 源传递服务端关联值，接收端只允许显式受信的 TLS 客户端证书。通过真实网关和 IAM 验证关联与审计、既有宿主协议和事务。

## 影响分析

新增 Nexus.AspNetCore 和 Nexus.AspNetCore.Tests 项目。复用 ABP ASP.NET Core、Autofac、Nexus.HttpClients 和测试基座，开发文档使用 Microsoft.AspNetCore.OpenApi 10.0.11。三个 Web 宿主增加项目和模块依赖，WebGateway 装配 YARP 转发处理程序，复用 HttpClients 的可信目标校验。证书信任选配，默认外部请求重新生成关联值。

## 不涉及范围

不调整公开业务契约、数据结构、OAuth/OIDC、认证方案、登录或拒绝提交策略、网关站点边界及票据格式。不替代 13 的发布与业务错误映射。

## 最终实施结果

普通宿主声明 [NexusAspNetCoreModule](../../../../aspnet-core/framework/src/Nexus.AspNetCore/NexusAspNetCoreModule.cs) 依赖，调用 `NexusApplication.RunAsync<TModule>(args)`。测试可以用 `CreateAsync` 替换配置和服务器。模块在应用初始化期间挂载管道。普通 API 默认提供存活检查和仅限 Development 的 OpenAPI。普通请求使用 ABP 审计上下文与用例工作单元，未知异常返回脱敏 ABP 错误。特殊宿主关闭普通管道，继续自行装配认证、事务和端点。删除 IAM 与认证中心原先的关联中间件。

网关直接引用已有的 Yarp.ReverseProxy 和 Nexus.HttpClients，无需修改 BFF。只有[显式启用双向 TLS](../../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md#跨服务关联)并匹配客户端证书指纹的内部请求可沿用关联值。网关到 IAM 的验收使用测试登录端点为认证中心签发的真实令牌创建 Redis 票据，代理请求经 Kestrel 双向 TLS 到达 IAM，核对两端日志与数据库中的拒绝事件。

接入集成 `8a09e36` 后，保留网关和认证中心各自的 Data Protection 应用名、OpenIddict 签名与加密配置。登录事务的验收区分同一次请求中的普通写入和独立安全日志，前者随异常回滚，后者保留关联值。Docker 在夹具清理与启动时超时，采用临时本机 PostgreSQL 16.16 和 Redis 7.4.7，只替换夹具启动和 Redis 句柄。常规容器和浏览器复验由 19 执行。各轮命令与结果见[工单记录](../../../../.scratch/dotnet-framework/issues/12-web-pipeline.md#comments)。
