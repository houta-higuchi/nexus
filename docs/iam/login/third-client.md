# 用 Desk 接入统一登录

先按[后端说明](../../../aspnet-core/README.md)和[网关说明](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)启动已初始化的 IAM、认证中心与网关。以下操作保留正在运行的 AuthServer 和 SSO。示例使用[静态页面](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/TestData/Desk/index.html)，实际部署时把示例域名换成自己的域名。

## 注册和授权

1. 为 Desk 准备独立 DNS 记录、匹配主机名的 HTTPS 证书和私钥。将 desk.example.org 指向独立 WebGateway，保留外部 Host 和端口，入口拒绝未知域名。浏览器和服务端须信任相应证书链。确保网关可访问 Issuer，认证中心可回访 Desk 的 /bff/backchannel-logout。
2. 有 IAM.Applications 的管理员在业务应用页新增并启用 Desk，名称填服务台，首页填 `https://desk.example.org/`，图标可选。
3. 有 IAM.Clients 的管理员新增并启用客户端 desk-one，所属应用选 Desk，名称填 Desk Web。登录回调填 `https://desk.example.org/bff/callback`，登出回调填 `https://desk.example.org/`，Scope 保持 `openid offline_access`。把仅显示一次的密钥直接保存到服务端密钥管理系统。
4. 在角色管理创建 DeskReader，仅授予 Desk.Access。在用户管理为测试账号追加此角色，保留用于跨域验证的 IAM 访问权。保留另一个只有 IAM 访问权的账号验证拒绝。业务用户无需管理权限。

## 启动网关

从 aspnet-core 目录执行。通过受限配置注入 Desk__Secret、ConnectionStrings__Redis、Issuer、KeyDirectory、KeyCertificate、KeyCertificatePassword 及 Kestrel 默认 TLS 证书路径和密码（ASPNETCORE_Kestrel__Certificates__Default__Path 与 ASPNETCORE_Kestrel__Certificates__Default__Password）。密钥环使用网关专用存储，和 AuthServer 隔离。以下假定外部 443 通过 TCP 转发到本站 8443。

```sh
Site=Desk Desk__Home=https://desk.example.org/ Desk__ClientId=desk-one \
  dotnet run --project gateways/src/Nexus.WebGateway --no-launch-profile -- \
  --urls=https://0.0.0.0:8443 \
  --webroot="$PWD/modules/iam/test/Nexus.Iam.IntegrationTests/TestData/Desk"
```

示例无需业务 API，留空 Desk__Api，已授权请求访问 /api/* 应返回 404。需要代理时只允许运维指定一个受信 HTTPS 源，业务服务仍须校验令牌及实时权限。不要把密钥或令牌写进页面、日志和前端存储。

## 接入验证

- 在 IAM 登录后访问 `https://desk.example.org/?queue=open#/tickets/42`。页面读取同源 GET /bff/user，401 时把站内路径、查询和片段整体编码传给 /bff/login 的 returnUrl。授权成功应免输密码返回原地址，并显示用户名及 Desk.Access。只有 IAM 访问权时应出现 403。403 和服务故障都应停止自动跳转。
- 通过客户端管理轮换 desk-one。旧密钥应无法换取新令牌，立即同步更新所有 Desk 实例并重启，重新发起登录。停用 desk-one 后已登录的 Desk 请求应返回 403。两项操作均应保留 IAM 访问。停用整个 Desk 会影响其全部客户端。
- 重新启用客户端，登录 Desk 并点击退出所有应用。同源 POST /bff/logout 必须携带浏览器 Origin 和 X-Nexus-CSRF 请求头，值为 1。同一浏览器中 Desk 和 IAM 的 /bff/user 均应返回 401。
- 如接入主动活动上报，按[网关说明](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)处理用户输入，禁止轮询续期。

## 自动化复现

按网关说明准备 Docker、开发证书、Chrome 和前端构建产物。在 aspnet-core 目录运行以下命令。测试以随机端口、浏览器本地 DNS 映射和开发证书模拟独立 HTTPS 入口，测试环境允许证书名称与测试域名不匹配。生产须使用受信证书。测试中同一账号兼任注册管理员，授予它的 IAM 权限不会出现在 Desk 用户摘要中。

```sh
NEXUS_BROWSER=1 dotnet test Nexus.slnx --filter 'FullyQualifiedName~ThirdClientTests|FullyQualifiedName~RegistrationTests'
```
