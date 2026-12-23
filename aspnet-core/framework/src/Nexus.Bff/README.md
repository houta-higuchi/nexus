# Nexus.Bff

ABP 模块入口为 [NexusBffModule](NexusBffModule.cs)。

这个类库为 [WebGateway](../../../gateways/src/Nexus.WebGateway/README.md) 提供浏览器登录、服务端票据管理和 API 转发能力。浏览器只保存当前站点的会话 Cookie，令牌由网关保管。要启动站点，请运行 WebGateway。

[LoginEvents](Authentication/LoginEvents.cs) 校验登录上下文，[TicketOptions](Authentication/TicketOptions.cs) 为会话 Cookie 配置票据存储。[SessionMiddleware](Middleware/SessionMiddleware.cs) 在受保护的请求上复核统一会话。

## 接入流程

1. 在 [网关入口](../../../gateways/src/Nexus.WebGateway/Program.cs) 中按站点调用 `AddBff` 注册认证服务。由宿主提供 Data Protection、YARP 转发器、可信 Host 和写操作防伪校验。
2. [BffAuthentication.cs](Authentication/BffAuthentication.cs) 配置 OIDC 授权码与 PKCE。浏览器访问 `/bff/login`，认证中心将授权结果送回本站 `/bff/callback`。
3. [TicketCache.cs](Authentication/TicketCache.cs) 用 Redis 保存加密票据并协调续期。[BffEndpoints.cs](Endpoints/BffEndpoints.cs) 处理当前用户、应用列表、活动上报、退出和已配置的 API 转发。受保护请求向 [AuthServer](../../../services/src/Nexus.AuthServer/README.md) 复核会话。
4. [BackchannelEndpoint.cs](Endpoints/BackchannelEndpoint.cs) 验证认证中心发来的登出令牌，按客户端和统一会话清理关联票据。

## 配置边界

宿主注入 `Issuer`、`ConnectionStrings__Redis` 和站点配置。以 IAM 为例，`IAM__Home` 是本站 HTTPS 根地址，`IAM__ClientId` 默认为 `iam-web`，`IAM__Secret` 仅在服务端提供。配置 `IAM__Api` 后才启用业务转发。新应用的注册与路由配置见[第三应用接入指南](../../../../docs/iam/login/third-client.md)。

## 验证

在 `aspnet-core/` 下执行。测试依赖和跨站浏览器回归见[集成测试说明](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。

```sh
dotnet build framework/src/Nexus.Bff/Nexus.Bff.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~GatewayTests
```
