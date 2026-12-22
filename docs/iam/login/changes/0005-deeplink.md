# IAM 深链登录

## 变更背景
工单 03 要求从 IAM 收藏页真实登录并恢复工作位置。

## 变更内容与变更范围
增加 Nexus.Bff、WebGateway，接入 AuthServer、SSO 和 IAM Admin，使用公开 HTTP 和浏览器集成测试覆盖 P3。

## 不涉及范围
File、门户、全局撤销和续期、MFA、用户管理。

## 影响分析
引入 OIDC 客户端、YARP 和 Playwright，部署需配置可信 HTTPS 地址、客户端凭据、独立密钥环与服务端存储。移除 IAM 和 SSO 的模拟登录。

## 最终实施结果
IAM Admin 在路由挂载前读取同源用户摘要，未登录时提交含查询和 hash 的应用内地址。SSO 通过认证中心上下文展示名称和按登记标识加载的同源图标。图标采用静态文件约定，尚无可编辑图标字段。Playwright 首次回归发现 Vben 布局和应用加载了不同的 Vue Router 实例，导致成功回跳后页面空白，已通过 Vite dedupe 修复。

[WebGateway](../../../../aspnet-core/gateways/Nexus.WebGateway/README.md) 使用 OIDC 授权码、S256、加密 state、nonce、一次性 Redis 标识和服务端加密票据。受保护入口向 AuthServer 复核受众、用户状态和当前应用访问权。网关只接受部署配置的 API 源。当前本地会话 15 分钟，统一会话管理按后续工单实施。

验证在 apps/sso、apps/iam-admin 分别执行 `pnpm typecheck` 和 `pnpm build`。在 aspnet-core 执行 `dotnet build --no-restore` 和 `NEXUS_BROWSER=1 dotnet test --no-build`。浏览器测试使用 Chrome、开发证书、随机端口、隔离的 PostgreSQL 和 Redis 以及具有 IAM 访问权的普通测试用户。未验证生产环境证书部署和真实业务 API 上游。

两个前端的类型检查和构建通过，.NET 构建零警告零错误。4 项集成测试通过，覆盖匿名网关请求、可信域、回跳限制、登录恢复、桌面及移动布局、密码输入、服务故障、重复提交、Cookie、CSRF 和回调重放。一次 Chrome 退出后 Playwright driver 未及时结束，终止该测试驱动后报告 4/4。再次独立执行 `NEXUS_BROWSER=1 dotnet test --no-build --logger "console;verbosity=normal" --blame-hang-timeout 3m`，39 秒内正常退出，4/4 通过。文档相对链接检查和 `git diff --cached --check` 通过。
