# SSO 登录与 IAM 认证 需求说明

- 功能标识：`frontend/sso-login`
- 状态：当前有效（随 ARCH-CHG-0009 同步为真实 IAM 登录；历史 mock 闭环记录保留在 `changes/` 目录，不改写）
- 关联变更：ARCH-CHG-0009（[变更记录](../../../../architecture/changes/0009-iam-sso-login-and-management.md)）
- 关联设计：[design.md](design.md)
- 关联 API 契约：[api-contract.yaml](api-contract.yaml)
- 关联测试计划：[test-plan.md](test-plan.md)

## 1. 背景与目标

Nexus 的两个管理后台（`apps/iam-admin` 5666、`apps/file-admin` 5667）不做本地登录，统一由通用 SSO 登录页（`apps/sso` 5668）完成认证。ARCH-CHG-0009 引入真实 IAM 后端（`aspnet-core/`，OAuth2/OIDC 授权码 + PKCE S256 + 服务端 SSO 会话 + HS256 JWT），替代早期开发期 mock 闭环。目标是：

- 未登录访问任一后台 → 经授权端点跳转 SSO 登录页 → 登录成功后回到原深链页面；
- 登录 SSO 后，在 SSO 会话有效期内打开 `iam-admin` 与 `file-admin` 无需重复输入账号密码；
- `iam-admin` 提供用户管理与应用管理页面（`/iam/users`、`/iam/apps`），对接 IAM 后端真实管理 API；
- 登出、令牌失效（401）、令牌过期均有明确处理，无白屏、无跳转循环；
- 令牌与密钥不进入 URL、不进前端产物、不写入日志。

## 2. 用户角色

- 已登录平台用户：使用 `iam-admin` 的用户管理、应用管理功能。
- 管理员用户：登录 IAM / 文件管理后台（本期无角色/权限模型，任意已登录用户均可调用管理 API）。
- 开发者：本地启动 IAM 后端与三个前端应用联调。

## 3. 用户故事

1. 作为未登录用户，我访问后台任意页面（含深链），应被带到 SSO 登录页，而不是看到本地登录页或空白页。
2. 作为用户，我在 SSO 登录页输入正确账号密码后，应回到我最初访问的页面。
3. 作为用户，我已经登录 SSO 后打开另一个后台（`iam-admin`/`file-admin`），应免重复输入账号密码即可进入。
4. 作为用户，我登出或令牌失效后，应回到 SSO 登录页可重新登录（SSO 会话仍有效时无需再次输入密码）。
5. 作为已登录用户，我可以在 `iam-admin` 对用户与应用做增删查改、重置密码。
6. 作为开发者，我可以按 README 启动 IAM 后端（`http://localhost:5000`）与三个前端完成真实登录联调。

## 4. 功能需求

### FR-1 未登录跳转（授权端点）

- admin 路由守卫检测到无 access token 时，生成 `state`、`nonce` 与 PKCE `code_verifier` / `code_challenge`（`S256`），将深链 `returnTo` 保存在本应用 `sessionStorage`，整页跳转 `GET http://localhost:5000/api/oauth/authorize`（携带 `response_type=code`、`client_id`、`redirect_uri`、`state`、`nonce`、`code_challenge`、`code_challenge_method=S256`、`scope`）。
- 覆盖本地 `/auth/*` 路由：即使访问本地登录地址，也转到 SSO 或授权端点。
- 深链（hash 路由路径）必须保留并在授权成功后恢复。

### FR-2 SSO 登录页

- SSO 登录页（5668）读取 `return_to`（后端生成的 authorize URL）与可选错误标记（如 `error=oauth_failed`）；缺少 `return_to` 时展示可读提示并禁用提交（不自行构造授权地址）。
- 表单提交 `POST /api/auth/login`，请求体 `{ username, password, returnTo }`；提交中显示 loading 并禁用重复提交；失败时展示可读错误（优先后端 `message`），不自动重试。
- 登录成功后只执行服务端返回的 `redirectUrl`（`window.location.replace`），不在前端拼接 token。

### FR-3 授权码回跳与令牌交换

- 授权端点校验 `code_challenge_method=S256`、`state` 等参数；有有效 SSO 会话时签发一次性随机授权码（60 秒有效），302 回登记且精确匹配的 `redirect_uri` 并附 `code` 与 `state`；URL 不携带 access token / id_token。
- admin 在应用初始化阶段读取并立即用 `history.replaceState` 清除 URL 中的 `code`/`state`；校验 `state` 与 `sessionStorage` pending 完全一致后，以同源 `POST /api/oauth/token`（`application/x-www-form-urlencoded`，含 `grant_type=authorization_code`、`code`、`redirect_uri`、`client_id`、`code_verifier`）换取 `{ access_token, id_token, token_type, expires_in, scope }`。

### FR-4 登录态与深链恢复

- 令牌为 HS256 JWT；前端 base64url 解码并校验 id_token 结构、`iss`、`aud`、`exp`/`iat`、`token_use="id"`、`nonce`，可用 Web Crypto 校验 `at_hash` 与 access token 匹配。
- 从 id_token claims 映射用户信息（`userId`、`username`、`realName`，`roles: []`）；页面刷新缺少用户信息时调用 `GET /api/oauth/userinfo`（Bearer access token）重建。
- 授权成功恢复 `returnTo`（仅接受站内相对路径），无有效值时回退默认首页。
- 初始化失败（state 不匹配、授权码过期/重放、令牌交换失败、id_token 校验失败）时清理 pending 与本地状态，跳转 SSO 登录页并带 `error=oauth_failed`，不出现白屏或自动循环。

### FR-5 登出与失效处理

- 用户主动登出：调用 `POST /api/auth/logout`（带当前 `Authorization: Bearer <access_token>` 与 `credentials: 'include'`），后端撤销当前令牌（`jti` 哈希）与当前 SSO 会话，前端清理本地 store/token 后回到 SSO 登录页。
- 请求返回 401：清理本地登录态并重新走授权流程；SSO 会话仍有效时无需重新输入密码；同一应用 10 秒内再次 401 时不再自动跳转，直接跳 SSO 登录页让用户手动重试（循环保护）。
- 不做跨应用单点登出广播（无 SLO）：其他应用已签发令牌在过期前不受影响。

### FR-6 客户端注册与回跳白名单

- OAuth 客户端注册（`Iam:OAuth:Clients`，默认 `iam-admin`、`file-admin`）与回跳白名单（`Iam:OAuth:RedirectWhitelist`，默认 `http://localhost:5666/`、`http://localhost:5667/`）由后端配置独立维护，按完整字符串精确匹配，与应用管理清单解耦。
- `returnTo` 仅接受 `Iam:OAuth:Issuer`（默认 `http://localhost:5000`）下的 `/api/oauth/authorize` 绝对 URL；非法 client/redirect_uri/returnTo 返回 400，不跳转。

### FR-7 开发环境与安全

- 前端不持有签名密钥或 client secret；JWT 签名密钥仅在后端配置（`Iam:Jwt:SigningKey`，开发默认值仅存于 `appsettings.Development.json`）。
- 开发环境前端 Vite 将 `/api` 代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，保留 `/api` 前缀）；生产环境由网关同源转发。
- 后端开发默认账号 `admin / Admin@123456`（仅开发环境使用，位于 `appsettings.Development.json`），生产必须通过环境变量覆盖签名密钥与密码。
- 含令牌/授权码/密码的响应与授权端点响应设置 `Cache-Control: no-store`；SSO 登录页保持 `Referrer-Policy: no-referrer`；日志不输出密码、令牌或授权码。
- 明确不提供：刷新令牌（refresh token / `refresh_token`）、发现文档（Discovery）、同意页（consent）、跨应用 SLO、动态客户端注册。

### FR-8 IAM 管理页面（`apps/iam-admin`）

- 新增 `/iam/users` 用户管理页面：关键词（用户名）检索、分页列表、新建用户、编辑（显示名/启用状态，用户名只读）、重置密码、删除（二次确认）；错误（400 字段校验、409 冲突）可读展示。
- 新增 `/iam/apps` 应用管理页面：关键词（名称/编码）检索、分页列表、新建/编辑/删除（二次确认）；不提供 OAuth 客户端、白名单或登录开关配置入口。
- 管理 API（`/api/users`、`/api/apps`）要求有效 Bearer access token；未认证/令牌无效返回 401。
- 禁用、删除用户或重置密码后，该用户已有会话与令牌立即失效；`iam_apps` 的增删查改不影响 OAuth 客户端注册、白名单与登录授权。

## 5. 非功能需求

- 安全：PKCE `S256` + `state` + `nonce`；授权码一次性原子消费；HS256 JWT 由后端校验；`TokenVersion` 与 `jti` 撤销即时失效；令牌不出现在 URL；`redirect_uri` 白名单服务端精确匹配。
- 兼容：Chrome / Edge 最新版；hash 路由；深链往返一致；Web Crypto 要求 localhost 或 HTTPS。
- 可维护：API 契约独立文档化（[api-contract.yaml](api-contract.yaml) 与变更级契约）。
- 环境：Node `^24` + pnpm `10.33.4`（corepack）；.NET SDK 8；三个前端端口固定 5666/5667/5668，IAM 后端 `http://localhost:5000`，SQLite `data/nexus-iam.db`。

## 6. 验收标准

1. 无 token 访问 `iam-admin` / `file-admin` 任意路由 → 浏览器进入授权端点并 302 到 SSO 登录页（`http://localhost:5668/login`），`return_to` 指向原授权请求。
2. 使用开发默认账号 `admin / Admin@123456`（仅开发环境）登录 → 回到目标应用并渲染页面，URL 不含 access token / id_token / 授权码。
3. 深链（如 `/#/workspace`）登录后仍停留在该路径。
4. 登录 SSO 后再打开另一个后台（`iam-admin` / `file-admin`）无需重新输入账号密码。
5. 登出后回到 SSO 登录页，原令牌立即 401；禁用/重置密码后旧令牌立即失效。
6. 非法 `redirect_uri`、错误密码、PKCE 校验失败、授权码重放返回明确错误；回调失败回到 SSO 且不循环。
7. `iam-admin` 可完成 `/iam/users` 与 `/iam/apps` 的增删查改与重置密码；`iam_apps` 变更不影响登录。
8. 三个应用均可 `corepack pnpm typecheck`、`corepack pnpm build`；后端 `dotnet build aspnet-core/Nexus.Iam.sln`、`dotnet test` 通过；前端产物不含签名密钥或旧 mock 接口。

## 7. 非目标

- 角色/权限模型（RBAC）、管理员权限区分与 403 拒绝（后续需求再做）
- 刷新令牌（refresh token）、跨应用单点登出广播（SLO）
- 发现文档（Discovery / `/.well-known` / JWKS）、同意页（consent）、动态客户端注册
- 用户注册、找回密码、验证码、MFA、多租户
- 生产部署与安全加固（HTTPS、网关、CSP 等）
- 前端单元测试框架 / E2E

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [SSO 登录设计](design.md) | 前端与后端交互设计 |
| [SSO 登录 API 契约](api-contract.yaml) | 接口摘要 |
| [SSO 登录测试计划](test-plan.md) | 测试策略与验收边界 |
| [变更记录 ARCH-CHG-0009](../../../../architecture/changes/0009-iam-sso-login-and-management.md) | 需求、设计与实施记录 |
| [Spec ARCH-CHG-0009](../../../../architecture/changes/0009-iam-sso-login-and-management.spec.md) | 行为规格与验收标准 |
| [IAM 模块设计](../../../iam/design.md) | IAM 后端设计与配置 |
| [前端模块设计](../../design.md) | 前端模块总览 |
| [ADR-0002](../../../../architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md) | 认证与令牌架构决策 |
