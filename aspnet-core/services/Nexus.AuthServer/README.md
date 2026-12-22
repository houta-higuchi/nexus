# Nexus.AuthServer

在 aspnet-core 目录执行 `dotnet run --project services/Nexus.AuthServer`，使用独立 HTTPS 入口。先用 DbMigrator 初始化同一 PostgreSQL 数据库，设置 ConnectionStrings__Default 和外部 HTTPS 根地址 Issuer。登录页与 AuthServer 同源。

生产环境通过配置注入 SigningCertificate、EncryptionCertificate、KeyCertificate 的 PFX 路径及同名追加 Password 的密码。KeyDirectory 指向 AuthServer 实例间共享的受限目录，与网关隔离。Testing 环境仅供自动化测试，会使用临时密钥。

BFF 请求 GET /connect/authorize，使用 code、S256、openid offline_access、state 和 nonce。未登录时转至 /login，页面将 returnUrl 原样传给 GET /auth/context，从响应取得 name、icon 与 csrfToken。POST /auth/login 发送 JSON 字段 userName、password、returnUrl 和请求头 X-CSRF-TOKEN，成功后导航至返回的 redirectUri。门户访问省略 returnUrl。401 统一提示认证失败，403 表示无应用访问权，409 表示还需其他认证步骤。

网关通过 GET /auth/session?application=IAM 发起 OpenIddict 用户信息请求，使用 Bearer 访问令牌。按受众和当前角色授权复核后返回 sub、userName、realName 和仅包含当前应用授权的 permissions 字符串数组。启动及测试见 [WebGateway](../../gateways/Nexus.WebGateway/README.md)。

统一会话保存在 PostgreSQL，发布前执行 DbMigrator，旧会话需重新登录。登录成功时创建 sid。授权、兑换授权码、刷新、查询用户信息都在事务内校验同一会话，撤销和刷新通过数据库行锁串行执行。空闲满 30 分钟或累计满 8 小时即失效，首次检测到过期时写入 SessionExpired。业务 API 调用用户信息接口时不要转发浏览器的 X-Nexus-Activity。只有 BFF 主动活动入口在用户有权访问时发起带 X-Nexus-Activity 值为 1 的检查，其他调用均不更新活动时间。

### 管理员验证

首次登录或密码重置后，409 响应的 step 为 password。保留原凭据，再次提交并附带 newPassword（15～128 个字符，不可沿用原密码或使用常见弱密码）。changed 为 true 表示已改密，后续提交用新密码。不要把凭据保存在浏览器存储或网址中。

系统管理员首次绑定收到 enroll 与手动录入验证器的 key，绑定后登录收到 verify。附带 otp 提交六位验证码。绑定成功时仅显示一次 recoveryCode，请离线妥善保存。遗失验证器时在 verify 步骤用恢复码替代验证码，原会话和恢复码立即失效，必须用新密钥重新绑定。服务端只保存随机恢复码的 SHA-256 摘要。普通用户无需绑定。

## 统一登出

网关以当前访问令牌调用 POST /auth/session?application=IAM（或 File），表单提交 `action=logout`。仅使用认证后的受众、身份与 sid。撤销和审计提交后再通知各关联客户端。授权阶段在 OpenIddict 临时授权属性记录 sid，无需数据库迁移。升级前签发的授权没有该关联，服务端撤销仍生效，旧票据由超时回收。

认证中心须能访问并信任已登记的 HTTPS 网关。按客户端登记的 /bff/callback 同源构造 /bff/backchannel-logout。POST 表单字段 logout_token 使用 OpenIddict 签名凭据签发，有效期两分钟。禁用重定向，单次请求超时四秒，失败记录警告。客户端清理属于尽力通知，未收到通知时仍以 PostgreSQL 状态为准。

GET /auth/apps 使用统一登录 Cookie 和当前会话，未登录或账号不可用时返回 401。列表支持 page 参数，从 1 开始，默认 1，每页最多 50 条。只列出当前角色拥有对应 Access 授权且启用的业务应用，按名称和标识排序。网关可在 GET /auth/session 中指定 listApps=true 和 page，当前应用通过授权检查后取得同样的列表。

## 个人中心

通过同源页面 /profile 维护本人资料。GET /auth/profile 校验登录 Cookie 和统一会话，返回 userName、name、email、phoneNumber 与 csrfToken。客户端使用 X-CSRF-TOKEN 请求头提交 JSON。POST /auth/profile 仅接收 name（必填，最多 64 字符）、email、phoneNumber。邮箱和手机号留空时清除，填写时各自唯一。保存成功返回 200，资料重复返回 409，字段或令牌无效返回 400，会话失效返回 401，并发修改返回 412。成功操作记录 ProfileUpdated。

门户使用 POST /auth/logout 退出当前浏览器。请求携带登录 Cookie 和 GET /auth/profile 返回的 X-CSRF-TOKEN 防伪令牌。成功后返回 204，清除登录 Cookie，撤销当前统一会话并通知关联客户端。其他浏览器保持登录。未登录返回 401，防伪校验失败返回 400。

POST /auth/profile/password 使用相同的 Cookie 与防伪请求头，接收当前 password 和 newPassword。新密码不能沿用当前密码，适用统一密码策略。密码错误或不符合要求返回 400。成功后返回 204，保留当前 sid，在同一事务内撤销该用户其他统一会话并记录 PasswordChanged。

GET /auth/profile/devices?page=1 仅查询本人未撤销、未超时的统一会话，每页 20 条，返回 total 和 items。每项包含 id、userName、device、createdAt、lastActivityAt 和 current。设备名称仅从登录请求的浏览器和平台标记推断，不参与授权。部署前运行 DbMigrator 迁移 SessionDevice，旧会话显示未知设备。

POST /auth/profile/devices/{id}/logout 需要登录 Cookie 和 X-CSRF-TOKEN。当前设备、他人设备和已撤销会话均返回 404。成功后返回 204，记录 DeviceLogout，事务提交后通知关联客户端。撤销立即阻止再次访问和刷新。

## 登录保护

登录目标无访问权限时，密码校验后拒绝该目标，不消耗恢复码或完成绑定。登录与后续访问被拒均记录 AccessDenied 及应用和请求标识。验证码失败按尝试登录的账号记录。

连续输错密码或验证码 5 次后锁定账号 15 分钟。认证通过后清除失败次数。各实例按规范化用户名在 PostgreSQL 事务中串行计数。忘记密码请联系具备 IAM.Users 权限的管理员。解锁和重置操作见[用户管理接口](../../README.md)。

每个认证实例对通过 CSRF 校验的登录请求按一分钟固定窗口限流，每个账号 15 次，每个来源地址 30 次，多步登录的每次提交分别计入。来源取连接的远端 IP，代理部署需在可信入口保留真实客户端 IP，避免所有用户共用一个配额。限流、账号不存在、密码错误、禁用和锁定均返回空正文 401。具体原因记录在 Identity 安全日志。

### 近期登录

`GET /auth/profile/logins` 使用当前有效的个人中心会话，按账号 ID 返回最近 20 条登录结果，含 UTC 时间、应用、IP、设备及成功或失败。不会按用户输入切换账号或公开失败原因。旧记录未绑定账号 ID 时仅在管理端可查。
