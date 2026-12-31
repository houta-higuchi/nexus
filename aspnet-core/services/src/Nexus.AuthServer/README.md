# Nexus.AuthServer

ABP 模块入口为 [NexusAuthServerModule](NexusAuthServerModule.cs)。

统一登录、应用门户和个人中心共用这个 HTTPS 入口。[Program.cs](Program.cs) 装配 ABP 和 OpenIddict，[LoginEndpoints.cs](Authentication/LoginEndpoints.cs) 注册路由，由 [LoginHandler](Authentication/LoginHandler.cs)、[AuthorizationHandler](Authentication/AuthorizationHandler.cs) 和 [SessionHandler](Authentication/SessionHandler.cs) 分别处理登录、授权和会话请求，[ProfileEndpoints.cs](Profile/ProfileEndpoints.cs) 处理个人资料和设备操作。[ProfileFilter](Profile/ProfileFilter.cs) 校验当前会话与防伪令牌。[BackchannelLogout](Logout/BackchannelLogout.cs) 负责登出通知。

[通用外层管道](../../../framework/src/Nexus.AspNetCore/README.md)在认证和事务之前建立关联并记录请求。登录失败计数随用例提交，登录成功提交后才写 Cookie。其余端点认证仍在 AuthTransactionMiddleware 的事务内，未处理异常先退出事务再返回空 500。

可按 [Nacos 启动约定](../../../framework/src/Nexus.Configuration.Nacos/README.md) 单独指定 auth-server.json，在装配 ABP 前读取。部署端提供 Issuer、密钥环与签名和加密证书。远端不可覆盖这些引导项。

## 构建与启动

先用 [DbMigrator](../Nexus.DbMigrator/README.md) 初始化 PostgreSQL，再按[部署指南](../../../../docs/iam/login/deployment.md)构建 SSO 并配置 HTTPS。注入 `ConnectionStrings__Default` 和带尾斜线的 `Issuer`。认证中心与 SSO 页面同源，启动后可通过 `/.well-known/openid-configuration` 检查颁发者及协议端点。

在 `aspnet-core/` 下执行，最后一条命令启动常驻服务。

```sh
dotnet build services/src/Nexus.AuthServer/Nexus.AuthServer.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~AuthorizationTests
dotnet run --project services/src/Nexus.AuthServer -- --webroot="$PWD/../apps/sso/dist"
```

授权测试使用 Docker 隔离容器。管理员首次改密和跨站登录的浏览器测试见[集成测试说明](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。

生产环境通过配置注入 SigningCertificate、EncryptionCertificate、KeyCertificate 的 PFX 路径及同名追加 Password 的密码。KeyDirectory 指向 AuthServer 实例间共享的受限目录，与网关隔离。Testing 环境仅供自动化测试，会使用临时密钥。

[Data Protection](../../../framework/src/Nexus.DataProtection/README.md) 维持应用名 `Nexus.AuthServer`。OpenIddict 的签名和加密证书仍由认证中心独立加载。

## 登录与会话接口

BFF 请求 GET /connect/authorize，使用 code、S256、openid offline_access、state 和 nonce。未登录时转至 /login，页面将 returnUrl 原样传给 GET /auth/context，从响应取得 name、icon 与 csrfToken。POST /auth/login 发送 JSON 字段 userName、password、returnUrl 和请求头 X-CSRF-TOKEN，成功后导航至返回的 redirectUri。门户访问省略 returnUrl。401 统一提示认证失败，403 表示无应用访问权，409 表示还需其他认证步骤。

网关通过 GET /auth/session?application=IAM 发起 OpenIddict 用户信息请求，使用 Bearer 访问令牌。按受众和当前角色授权复核后返回 sub、userName、realName 和仅包含当前应用授权的 permissions 字符串数组。启动及测试见 [WebGateway](../../../gateways/src/Nexus.WebGateway/README.md)。

统一会话保存在 PostgreSQL，发布前执行 DbMigrator，旧会话需重新登录。登录成功时创建 sid。授权、兑换授权码、刷新、查询用户信息都在事务内校验同一会话，撤销和刷新通过数据库行锁串行执行。空闲满 30 分钟或累计满 8 小时即失效，首次检测到过期时写入 SessionExpired。业务 API 调用用户信息接口时不要转发浏览器的 X-Nexus-Activity。只有 BFF 主动活动入口在用户有权访问时发起带 X-Nexus-Activity 值为 1 的检查，其他调用均不更新活动时间。

### 密码登录

首次登录或密码重置后，409 响应的 step 为 password。保留原凭据，再次提交并附带 newPassword（15～128 个字符，不可沿用原密码或使用常见弱密码）。不要把凭据保存在浏览器存储或网址中。

管理员和普通用户都只需用户名与密码。改密成功后直接返回 redirectUri。

## 统一登出

网关以当前访问令牌调用 POST /auth/session?application=IAM（或 File），表单提交 `action=logout`。仅使用认证后的受众、身份与 sid。撤销和审计提交后再通知各关联客户端。授权阶段在 OpenIddict 临时授权属性记录 sid，无需数据库迁移。升级前签发的授权没有该关联，服务端撤销仍生效，旧票据由超时回收。

认证中心须能访问并信任已登记的 HTTPS 网关。按客户端登记的 /bff/callback 同源构造 /bff/backchannel-logout。POST 表单字段 logout_token 使用 OpenIddict 签名凭据签发，有效期两分钟。使用 [Nexus.HttpClients](../../../framework/src/Nexus.HttpClients/README.md) 的 logout 客户端，禁用重定向、Cookie 和自动重试，单次请求默认超时四秒，可用 `Nexus__HttpClients__logout__Timeout` 覆盖。失败记录警告。客户端清理属于尽力通知，未收到通知时仍以 PostgreSQL 状态为准。

GET /auth/apps 使用统一登录 Cookie 和当前会话，未登录或账号不可用时返回 401。列表支持 page 参数，从 1 开始，默认 1，每页最多 50 条。只列出当前角色拥有对应 Access 授权且启用的业务应用，按名称和标识排序。网关可在 GET /auth/session 中指定 listApps=true 和 page，当前应用通过授权检查后取得同样的列表。

## 个人中心

通过同源页面 /profile 维护本人资料。GET /auth/profile 校验登录 Cookie 和统一会话，返回 userName、name、email、phoneNumber 与 csrfToken。客户端使用 X-CSRF-TOKEN 请求头提交 JSON。POST /auth/profile 仅接收 name（必填，最多 64 字符）、email、phoneNumber。邮箱和手机号留空时清除，填写时各自唯一。保存成功返回 200，资料重复返回 409，字段或令牌无效返回 400，会话失效返回 401，并发修改返回 412。成功操作记录 ProfileUpdated。

门户使用 POST /auth/logout 退出当前浏览器。请求携带登录 Cookie 和 GET /auth/profile 返回的 X-CSRF-TOKEN 防伪令牌。成功后返回 204，清除登录 Cookie，撤销当前统一会话并通知关联客户端。其他浏览器保持登录。未登录返回 401，防伪校验失败返回 400。

POST /auth/profile/password 使用相同的 Cookie 与防伪请求头，接收当前 password 和 newPassword。新密码不能沿用当前密码，适用统一密码策略。密码错误或不符合要求返回 400。成功后返回 204，保留当前 sid，在同一事务内撤销该用户其他统一会话并记录 PasswordChanged。

GET /auth/profile/devices?page=1 仅查询本人未撤销、未超时的统一会话，每页 20 条，返回 total 和 items。每项包含 id、userName、device、createdAt、lastActivityAt 和 current。设备名称由登录请求的平台标记和 [Nexus.Core](../../../framework/src/Nexus.Core/README.md) 识别的浏览器组成。未识别时分别显示“未知设备”和“浏览器”。设备名称不参与授权。部署前运行 DbMigrator 迁移 SessionDevice，旧会话显示未知设备。

POST /auth/profile/devices/{id}/logout 需要登录 Cookie 和 X-CSRF-TOKEN。当前设备、他人设备和已撤销会话均返回 404。成功后返回 204，记录 DeviceLogout，事务提交后通知关联客户端。撤销立即阻止再次访问和刷新。

## 登录保护

登录目标无访问权限时，密码校验后拒绝该目标。登录与后续访问被拒均记录 AccessDenied 及应用和请求标识。

连续输错密码 5 次后锁定账号 15 分钟。认证通过后清除失败次数。各实例按规范化用户名在 PostgreSQL 事务中串行计数。忘记密码请联系具备 IAM.Users 权限的管理员。解锁和重置操作见[用户管理接口](../../../README.md)。

每个认证实例对通过 CSRF 校验的登录请求按一分钟固定窗口限流，每个账号 15 次，每个来源地址 30 次，多步登录的每次提交分别计入。来源取连接的远端 IP，代理部署需在可信入口保留真实客户端 IP，避免所有用户共用一个配额。限流、账号不存在、密码错误、禁用和锁定均返回空正文 401。具体原因记录在 Identity 安全日志。

### 近期登录

`GET /auth/profile/logins` 使用当前有效的个人中心会话，按账号 ID 返回最近 20 条登录结果，含 UTC 时间、应用、IP、设备及成功或失败。不会按用户输入切换账号或公开失败原因。旧记录未绑定账号 ID 时仅在管理端可查。

## 机器身份

专用机密客户端、目标受众、角色适用主体及服务端接入见[机器身份独立调用](../../../../docs/iam/authorization/machine-identities.md)。
