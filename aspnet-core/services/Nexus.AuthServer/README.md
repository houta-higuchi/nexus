# Nexus.AuthServer

在 aspnet-core 目录执行 `dotnet run --project services/Nexus.AuthServer`，使用独立 HTTPS 入口。先用 DbMigrator 初始化同一 PostgreSQL 数据库，设置 ConnectionStrings__Default 和外部 HTTPS 根地址 Issuer。登录页与 AuthServer 同源。

生产环境通过配置注入 SigningCertificate、EncryptionCertificate、KeyCertificate 的 PFX 路径及同名追加 Password 的密码。KeyDirectory 指向 AuthServer 实例间共享的受限目录，与网关隔离。Testing 环境仅供自动化测试，会使用临时密钥。

BFF 请求 GET /connect/authorize，使用 code、S256、openid offline_access、state 和 nonce。未登录时转至 /login，页面将 returnUrl 原样传给 GET /auth/context，从响应取得 name、icon 与 csrfToken。POST /auth/login 发送 JSON 字段 userName、password、returnUrl 和请求头 X-CSRF-TOKEN，成功后导航至返回的 redirectUri。门户访问省略 returnUrl。401 统一提示认证失败，403 表示无应用访问权，409 表示还需其他认证步骤。

网关通过 GET /auth/session?application=IAM 发起 OpenIddict 用户信息请求，使用 Bearer 访问令牌。按受众和当前角色授权复核后返回 sub、userName、realName 和仅包含当前应用授权的 permissions 字符串数组。启动及测试见 [WebGateway](../../gateways/Nexus.WebGateway/README.md)。

统一会话保存在 PostgreSQL，发布前执行 DbMigrator，旧会话需重新登录。登录成功时创建 sid。授权、兑换授权码、刷新、查询用户信息都在事务内校验同一会话，撤销和刷新通过数据库行锁串行执行。空闲满 30 分钟或累计满 8 小时即失效，首次检测到过期时写入 SessionExpired。业务 API 调用用户信息接口时不要转发浏览器的 X-Nexus-Activity。只有 BFF 主动活动入口在用户有权访问时发起带 X-Nexus-Activity 值为 1 的检查，其他调用均不更新活动时间。
