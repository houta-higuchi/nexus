# Nexus.WebGateway

ABP 模块入口为 [NexusWebGatewayModule](NexusWebGatewayModule.cs)。

IAM 和 File 共用同一网关程序，每个站点独立运行一个实例。[Program.cs](Program.cs) 校验站点，通过 [GatewayRequestMiddleware](Middleware/GatewayRequestMiddleware.cs) 检查请求来源，提供静态页面，并装配 [Nexus.Bff](../../../framework/src/Nexus.Bff/README.md)。IAM 用户管理还需要启动 [IAM API 宿主](../../../services/src/Nexus.Iam.HttpApi.Host/README.md) 并设置 `IAM__Api`。启用 IAM 管理代理时，网关需注入 `IAM__GatewayCredential`，IAM API 需注入 `Authorization__Gateway__Sha256`，详见[管理入口授权](../../../../docs/iam/authorization/api-permission.md#iam-管理入口接入)。

隔离的 [AI 个人会话](../../../../docs/ai/assistant/sso.md)使用独立的 `Assistant` 站点。启用 `Assistant` 或 `AiAdmin` 的用户 API 代理时，必须按站点配置 `Authorization__Authority`、`Authorization__Revision` 和独立 `GatewayCredential`。仅代理与目录相符、经用户预判的操作，目标仍独立复核。生产未切换。

[私有附件](../../../../docs/ai/assistant/remaining-review.md)仅限隔离验证。核对 Assistant 和 File 的契约、清单修订、用户与机器授权后，在 Assistant 用户网关设置 `Assistant__Authorization__PrivateAttachments=true`。该开关默认关闭，仅控制上传入口展示。GET /bff/user 重新预判 Attachment.Upload，不能从应用准入推断上传权。上传仍按实际路由和操作鉴权。撤销能力时同步停用对应授权、站点与任务入口，保留到期清理。

File 用户站点可按[批量任务授权](../../../../docs/iam/authorization/task-identity.md#file-批量任务)为批量提交单独配置 `File__Authorization__Authority` 和 `File__GatewayCredential`。此地址指向 IAM API，业务请求仍发往 `File__Api`。不要把用户站点配置成机器站点。[接管后](../../../../docs/iam/authorization/file-migration.md#分批启动)按当前受信会话核对部署版本并预判工作台和业务操作。

两站共用本工程。启用 [Nacos](../../../framework/src/Nexus.Configuration.Nacos/README.md) 时，部署端按 Site 分别设置 Nacos__DataId 为 iam-gateway.json 或 file-gateway.json，并分配各自的只读身份。快照在解析 Site 前读取，远端不得设置 Site、Home、Api 或密钥。宿主依赖部署端正确配对站点与文档。

## 构建与启动

在 `aspnet-core/` 下执行。专项测试需要 Docker。

```sh
dotnet build gateways/src/Nexus.WebGateway/Nexus.WebGateway.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~GatewayTests
```

在 [IAM Admin](../../../../apps/iam-admin/README.MD)、[File Admin](../../../../apps/file-admin/README.MD) 与 [SSO](../../../../apps/sso/README.MD) 各自根目录执行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm typecheck`、`corepack pnpm build`。在 aspnet-core 目录按 [初始化说明](../../../README.md) 准备数据库，按 [AuthServer 说明](../../../services/src/Nexus.AuthServer/README.md) 准备颁发者和证书。Issuer 是带尾斜线的 HTTPS 根地址，站点需使用独立域名。为各宿主分别注入 HTTPS 监听与 TLS 证书，浏览器和网关需信任颁发者证书。

每个站点各启动一个 WebGateway 实例，只接受对应 Home 的主机名和端口。Site 缺省为 IAM，使用与种子相同的 IAM__Home 和 IAM__Secret，File 实例指定 Site=File 并使用 File__Home 和 File__Secret。两者另需 Issuer、ConnectionStrings__Redis、KeyDirectory、KeyCertificate 与 KeyCertificatePassword。各自的可选配置 IAM__Api 或 File__Api 是唯一允许转发 /api/* 的 HTTPS 源，未配置时不注册代理。网关实例共享加密密钥目录，与 AuthServer 分离。Redis 存放有时限的登录上下文标识、加密票据和按客户端与 sid 隔离的票据索引。按[部署指南](../../../../docs/iam/login/deployment.md)分别注入配置，在独立终端运行以下常驻进程。

[Data Protection](../../../framework/src/Nexus.DataProtection/README.md) 使用应用名 `Nexus.WebGateway.<Site>`。同站点副本使用一致的 Site（含大小写），更改应用名会使原票据失效。

```sh
dotnet run --project services/src/Nexus.AuthServer -- --webroot="$PWD/../apps/sso/dist"
Site=IAM dotnet run --project gateways/src/Nexus.WebGateway -- --webroot="$PWD/../apps/iam-admin/dist"
Site=File dotnet run --project gateways/src/Nexus.WebGateway -- --webroot="$PWD/../apps/file-admin/dist"
```

登录入口为 /bff/login?returnUrl=，参数应整体编码，缺省为 /。回调固定 /bff/callback。GET /bff/user 返回用户摘要和当前应用 permissions 数组。File 的 GET /bff/user/workbench 要求 File.Workbench。GET /bff/portal 跳转到配置的 Issuer 根地址。本站写操作包括 POST /bff/logout 须带本站 Origin 和 X-Nexus-CSRF 请求头，值为 1。退出任一应用时，网关请求认证中心撤销当前浏览器的统一会话，成功后清除本站 Cookie。其他浏览器不受影响。应用优先使用登记图标，缺省从 SSO 的 /icons/{Code}.svg 加载。

## 跨服务关联

网关替换外部 X-Correlation-Id，只向当前站点配置的 HTTPS API 源传播本次请求的关联值。IAM 默认独立生成自己的值。需要用网关响应 ID 查询 IAM 审计时，可启用以下配置。

1. 为网关准备独立的 TLS 客户端证书，网关配置 `IAM__ApiClientCertificate` 指向含私钥的 PFX，密码通过 `IAM__ApiClientCertificatePassword` 注入。其他站点按站点名替换前缀。网关需信任 API 的服务端证书。
2. IAM 服务直接在 Kestrel 终止 TLS，配置信任客户端证书链，设置 `Kestrel__EndpointDefaults__ClientCertificateMode=AllowCertificate`。只为该服务设置 `Nexus__Web__TrustedClientCertificateSha256`，值为网关客户端叶证书的 SHA-256 指纹，不加分隔符。
3. 保持网关未配置入站信任。未提供证书时仍生成新值，证书链不受信任时 TLS 可拒绝连接。仅凭 X-Correlation-Id 或转发头无法取得信任。详见[来源策略](../../../framework/src/Nexus.AspNetCore/README.md#关联与日志)。

[入口中间件](Middleware/GatewayRequestMiddleware.cs)捕获缓存或会话依赖异常时，保留空的 503 响应和 `Cache-Control: no-store`。异常交给 [Web 宿主](../../../framework/src/Nexus.AspNetCore/README.md#关联与日志)按当前追踪记录一次。可用同一响应关联 ID 区分异常与普通 403 拒绝。

## 新站点

[Desk 接入指南与自动化复现](../../../../docs/iam/login/third-client.md)

例如在 IAM 登记 Desk 和 desk-one 客户端，分别设置首页、登录回调 https://desk.example.org/bff/callback 和登出回调 https://desk.example.org/。通过角色授予用户 Desk.Access。另起一个网关实例，配置 Site=Desk、Desk__Home=https://desk.example.org/、Desk__ClientId=desk-one、Desk__Secret 和可选的 Desk__Api，其余证书、密钥环、Redis、Issuer 与上文相同。缺省 ClientId 为小写应用标识加 -web。每个客户端配置独立站点与密钥。网关仅从部署配置读取目标源。应用使用同源 /bff/login、/bff/user、/bff/logout，无需修改 SSO 或重新编译 AuthServer。

## 集成测试

需要 Docker、可用的 ASP.NET Core 开发 HTTPS 证书、Chrome 和前述三个 dist。测试使用隔离容器及随机端口。在 aspnet-core 目录执行以下命令。

```sh
dotnet dev-certs https --check
NEXUS_BROWSER=1 dotnet test Nexus.slnx
```

[BrowserFixture](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/BrowserFixture.cs) 启动真实 HTTPS 宿主并创建具有 IAM 访问权的 reader。调用 NewContextAsync 可隔离浏览器设备。未启用 NEXUS_BROWSER 时，浏览器测试显示跳过。

## 续期与活动

浏览器 Cookie 不跨浏览器会话持久化。服务器端票据最长保留 8 小时。访问令牌剩余不超过 30 秒时，网关按票据协调多个实例刷新，替换加密票据前再次检查版本和租约。受保护请求仍逐次向 AuthServer 验证会话。

POST /bff/activity 需同源 Origin 和 X-Nexus-CSRF 值为 1。IAM 与 File 页面收到可信按键或指针按下事件时发送，限每分钟一次。轮询、用户信息读取、令牌刷新都不会更新活动时间。

## 登出和故障

保留 POST /bff/backchannel-logout 供认证中心从服务器访问。此入口只接受已验证的 OIDC 登出令牌，不以浏览器 Cookie 授权。网关从认证中心获取签名公钥，检查签名、令牌类型、颁发者、本站客户端受众、时效、事件和 sid。延迟或重复请求仅清理原会话票据。已撤销的会话即使保留旧 Cookie，也无法访问业务 API、刷新令牌或通过 SSO 免登。

401 表示缺少有效登录，403 表示无权或 CSRF 校验失败。[Redis 模块](../../../framework/src/Nexus.Redis/README.md) 在启动时校验连接串。网关无法访问 Redis 或确认认证中心的会话状态时返回 503 和 no-store，请稍后重试。

顶部切换菜单每次展开时逐页请求 GET /bff/user/apps?page=1（页码从 1 开始，每页最多 50 项），返回当前可用应用数组（code、name、home、enabled、icon）。GET /bff/profile 从配置的 Issuer 转到 /profile，GET /bff/portal 返回全部应用。

## 跨服务追踪

各进程独立[配置 OTLP](../../../framework/src/Nexus.Observability/README.md#启动配置)。将 `Nexus__Observability__ServiceName` 按进程设置为 `nexus-iam-gateway`、`nexus-file-gateway`、`nexus-iam-api`、`nexus-auth-server`。同一站点的副本沿用相同名称。

- 浏览器进入网关、认证中心时重新建链。网关到 IAM API 使用上文的[双向 TLS](#跨服务关联)，在 IAM API 校验客户端指纹之后继承网关代理 Span。
- 网关和 IAM API 分别向认证中心验证会话。每个调用方使用独立的客户端证书，通过部署环境注入 `Nexus__HttpClients__Issuer__ClientCertificate`（PFX 文件路径）及 `Nexus__HttpClients__Issuer__ClientCertificatePassword`。客户端只向配置的 HTTPS Issuer 的 `/auth/session` 出示此证书。授权码兑换仍使用原有 OIDC 客户端凭据。
- AuthServer 直接终止 TLS，信任客户端证书链，设置 `Kestrel__EndpointDefaults__ClientCertificateMode=AllowCertificate` 以兼容无证书的浏览器。在 AuthServer 的 `Nexus__Web__TrustedTraceClientCertificates__0`、`__1`、`__2` 分别注入各调用方的 SHA-256 叶证书指纹（64 位十六进制，无分隔符）。这组配置只允许继承追踪。轮换时先增加新指纹，完成客户端证书切换后移除旧指纹。各项修改后重启相关进程。
- 未配置证书或指纹时，认证中心独立建链。只向配置的 HTTPS API 和 Issuer 传播 `traceparent`。服务端不根据外部自报的头或路径建立信任。不得把转发头映射为可信客户端证书。

## 机器身份

专用机密客户端、目标受众、角色适用主体及服务端接入见[机器身份独立调用](../../../../docs/iam/authorization/machine-identities.md)。
