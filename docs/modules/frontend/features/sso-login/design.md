# SSO 登录 设计说明

- 功能标识：`frontend/sso-login`
- 状态：当前有效（随 ARCH-CHG-0009 同步为真实 IAM 登录）
- 关联需求：[requirements.md](requirements.md)
- 关联 API 契约：[api-contract.yaml](api-contract.yaml)
- 关联测试计划：[test-plan.md](test-plan.md)
- 关联架构变更：ARCH-CHG-0009（[变更记录](../../../../architecture/changes/0009-iam-sso-login-and-management.md)）
- 关联 ADR：[ADR-0002](../../../../architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md)

## 1. 总体流程

```text
用户 ──► admin (5666/5667) 路由守卫
           │ 无 access token
           ▼
   utils/oauth.ts beginAuthorization(returnTo)
   ├─ 生成 state、nonce、PKCE code_verifier 与 code_challenge=S256
   ├─ sessionStorage 保存 pending（nexus:iam-admin:oauth-pending / nexus:file-admin:oauth-pending）
   └─ 整页跳转：GET http://localhost:5000/api/oauth/authorize?...（response_type=code&client_id&redirect_uri&state&nonce&code_challenge&code_challenge_method=S256&scope）
           │
           ▼
   IAM 后端：无 SSO 会话 → 302 http://localhost:5668/login?return_to=<authorize URL>
           │
           ▼
   SSO 登录页 (5668)：提交账号密码 → POST /api/auth/login {username, password, returnTo}
           │ 后端：校验 returnTo → 校验凭据 → 创建 SSO 会话（HttpOnly Cookie nexus_iam_session）
           │ 返回 { code: 0, data: { redirectUrl: returnTo } }
           ▼
   location.replace(redirectUrl) → GET /api/oauth/authorize
           │ 有 SSO 会话：校验 client_id、redirect_uri 白名单、state、PKCE → 签发一次性授权码（60s）
           ▼
   302 回 redirect_uri?code=...&state=...（URL 不携带令牌）
           │
           ▼
   admin bootstrap：handleAuthorizationCallback()
   ├─ history.replaceState 立即清除 code/state
   ├─ 校验 state 与 pending 一致
   ├─ POST /api/oauth/token（form：grant_type=authorization_code、code、redirect_uri、client_id、code_verifier）
   ├─ 得到 { access_token, id_token, token_type, expires_in, scope }
   ├─ 校验 id_token（structure、iss、aud、exp/iat、token_use=id、nonce、at_hash）
   └─ 写入 store（access token、UserInfo、空 accessCodes），恢复 returnTo 深链
           ▼
   目标页面（已登录）
```

失败路径：

- SSO 登录失败（账号密码错误 401、returnTo 非法 400、网络不可用）→ 登录页内可读错误提示，停留原页面。
- 回调失败（state 不匹配、授权码过期/重放、令牌交换失败、id_token 校验失败）→ admin 清理 pending 与本地状态，重新生成授权地址并以 `error=oauth_failed` 跳转 SSO 登录页。
- 请求 401 → `handleUnauthorized()` 清理本地状态并按同一流程重新授权（SSO 会话有效时不需重新登录）；10 秒内重复 401 直接跳 SSO 登录页。
- 登出 → `POST /api/auth/logout`（撤销当前令牌与 SSO 会话）→ 清理状态 → 跳 SSO 登录页。

## 2. 前端 OAuth 辅助（`src/utils/oauth.ts`）

`apps/iam-admin` 与 `apps/file-admin` 各自维护同构的 `src/utils/oauth.ts`（互不共享代码）：

| 能力 | 说明 |
| --- | --- |
| `beginAuthorization(returnTo)` | 用 Web Crypto `crypto.getRandomValues` 生成 32 字节 `state`、`nonce`，生成 43～128 位 base64url `code_verifier` 并计算 `code_challenge=BASE64URL(SHA256(verifier))`；将 `{state, nonce, codeVerifier, redirectUri, returnTo, createdAt}` 写入本应用命名空间 `sessionStorage` 单条 pending；返回 `${VITE_IAM_ISSUER}/api/oauth/authorize?...` 授权地址并整页跳转 |
| `handleAuthorizationCallback()` | bootstrap（安装路由前）调用：URL 含 `code`/`state` 时立即 `history.replaceState` 去除；校验 pending 存在、`state` 完全一致、未超过 10 分钟、`redirect_uri` 与 `VITE_IAM_REDIRECT_URI` 一致；用原生 `fetch('/api/oauth/token', {method:'POST', headers:{'Content-Type':'application/x-www-form-urlencoded'}, credentials:'include'})` 换取令牌；校验 id_token 结构、`iss==VITE_IAM_ISSUER`、`aud==VITE_IAM_CLIENT_ID`、`exp`/`iat`、`token_use="id"`、`nonce` 一致，并用 Web Crypto 校验 `at_hash`；映射 UserInfo（`userId: sub`、`username`、`realName: name`、`roles: []`）；保存 access token 与内部 `returnTo`；删除 pending；id_token 解码后丢弃、不持久化 |
| `handleUnauthorized()` | 401 处理：清理本地 token/用户信息（不删除 SSO 会话 Cookie）；若 SSO 会话仍有效则重新 `beginAuthorization(当前站内路径)`；记录最近一次 401 重授权时间戳（`sessionStorage`），同一应用 10 秒内再次 401 则直接跳 SSO 登录页并带错误标记 |
| `redirectToSsoLogin(returnTo, error)` | 跳转 `${VITE_SSO_LOGIN_URL}?return_to=<encoded authorize URL>&error=...` |
| `clearAuthorizationState()` | 清理本应用 pending、重授权时间戳与本地登录态 |
| `getCurrentInternalPath()` / `sanitizeReturnTo()` | 仅接受以 `/` 开头且不以 `//` 开头、不含 scheme/`\\` 的站内路径，防止开放重定向 |
| `fetchOAuthUserInfo()` | 页面刷新等缺少用户信息时调用 `GET /api/oauth/userinfo`（Bearer access token）重建 UserInfo |

- 回调失败（state 不匹配、令牌交换失败、id_token 校验失败、userinfo 回退失败）统一清理状态并跳转 SSO 登录页（`error=oauth_failed`），不出现白屏或跳转循环；bootstrap 阶段以标记抑制并发 401 触发重复跳转。

## 3. SSO 应用设计（`apps/sso`）

- Vite + Vue 3 + TypeScript，无 UI 库；端口 5668，`strictPort: true`；Vite 将 `/api` 代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，保留 `/api` 前缀不重写）。
- `.env.development`：`IAM_BACKEND_URL=http://localhost:5000`（非 `VITE_` 前缀，仅 dev server 读取，不进入浏览器产物）、`VITE_IAM_API_BASE=/api`。
- 登录页：
  - 读取 URL 的 `return_to` 与 `error`；缺失 `return_to` 时展示提示并禁用提交；展示 `oauth_failed` 等可读错误并在展示后用 `history.replaceState` 清理错误参数，避免刷新重复提示。
  - 表单字段：username、password；提交中 loading、禁用提交；错误信息优先取后端 `message`，网络错误展示通用提示。
  - 提交 `POST /api/auth/login`（`Content-Type: application/json`，`credentials: 'include'`，body `{username, password, returnTo}`）；HTTP 200 且 `code===0` 时校验 `data.redirectUrl` 为字符串后执行 `window.location.replace(redirectUrl)`，不自行拼接 token。
  - 页面无写死测试账号提示、无 mock 接口调用；保持 `Referrer-Policy: no-referrer`。

## 4. Admin 接入设计（`apps/iam-admin`、`apps/file-admin`）

### 4.1 `src/bootstrap.ts`

安装路由前：`resetAllStores()` → `handleAuthorizationCallback()` 处理授权回调（成功则写入 access token/UserInfo 并暂存 returnTo；失败则跳转 SSO 登录页）→ 安装路由后恢复 `returnTo`（`router.replace`，无效时回退默认首页）。无 `code`/`state` 参数时跳过回调处理。

### 4.2 `src/router/guard.ts`

- 核心路由分支：无 token 访问 `/auth/*` 等本地登录路径 → 以当前 `to.fullPath` 作为 `returnTo` 调用 `beginAuthorization` 整页跳转授权端点；有 token 访问 `/auth/*` → 跳默认首页。
- 非核心路由：无 token → 以 `to.fullPath` 调用 `beginAuthorization` 并 `return false`；有 token 进入既有权限逻辑（`generateAccess`，`roles: []` 与空 accessCodes 下无角色限制的既有路由与新增 IAM 管理路由均可访问）。
- `ignoreAccess` 路由保持原行为；不再调用 `/api/menu/all`、`/api/auth/codes`。

### 4.3 `src/api/request.ts`

- 移除刷新令牌逻辑（`enableRefreshToken: false`，后端不提供刷新端点）。
- 错误信息提取：`responseData?.message ?? responseData?.error?.message ?? responseData?.error ?? fallback`。
- 401 处理调用 `handleUnauthorized()`（不调用 `authStore.logout()`，不删除 SSO 会话 Cookie）。

### 4.4 `src/store/auth.ts` 与登出

- 登出：`POST /api/auth/logout`（`fetch`，带当前 `Authorization: Bearer <access_token>` 与 `credentials: 'include'`；失败不阻塞）→ 清除本地 store、token、pending/重授权标记 → 跳转 SSO 登录页（SSO 会话已撤销，需重新输入账号密码）。
- 401 触发的重新认证走 `handleUnauthorized()`。

### 4.5 `src/api/core/*` 与登录页

- `api/core/auth.ts` 不再调用 mock 登录/刷新/登出接口（登出由 `store/auth.ts` 调用 `/api/auth/logout`）。
- `api/core/user.ts` 通过 `oauth.ts` 的 `fetchOAuthUserInfo()` 调用 `GET /api/oauth/userinfo`，不再调用 `/user/info`。
- `api/core/menu.ts` 返回空菜单（不再调用 `/menu/all`）。
- `views/_core/authentication/login.vue` 移除写死测试账号与密码展示（本地登录路由仍由守卫跳转授权端点）。

### 4.6 环境变量与代理

| 变量 | iam-admin | file-admin | 说明 |
| --- | --- | --- | --- |
| `VITE_SSO_LOGIN_URL` | `http://localhost:5668/login` | 同左 | SSO 登录页地址 |
| `VITE_IAM_ISSUER` | `http://localhost:5000` | 同左 | 授权端点与 `iss` 校验基准 |
| `VITE_IAM_CLIENT_ID` | `iam-admin` | `file-admin` | 公开客户端标识 |
| `VITE_IAM_REDIRECT_URI` | `http://localhost:5666/` | `http://localhost:5667/` | 固定回调地址（与后端白名单精确匹配） |
| `VITE_GLOB_API_URL` | `/api` | `/api` | 同源 API 前缀 |
| `VITE_ROUTER_HISTORY` | `hash` | `hash` | hash 路由，便于深链验证 |
| `VITE_NITRO_MOCK` | `false` | `false` | 停用 Vben Nitro mock |
| `IAM_BACKEND_URL` | `http://localhost:5000` | 同左 | 仅 Vite dev 代理读取（非 `VITE_`，不进入产物） |

```ts
// vite.config.ts（iam-admin 示例，核心片段）
server: {
  port: 5666,
  strictPort: true,
  proxy: {
    '/api': {
      changeOrigin: true,
      target: iamBackendUrl, // IAM_BACKEND_URL 或默认 http://localhost:5000
      ws: true,
    },
  },
},
```

代理保留 `/api` 前缀不重写：`/api/oauth/token` → `http://localhost:5000/api/oauth/token`；后端不启用 CORS。`application.injectMetadata: false` + 精简 `__VBEN_ADMIN_METADATA__`，避免 vendor 依赖信息进入产物。

## 5. 令牌与账号

- **access token**：HS256 JWT，header `alg=HS256`、`typ=at+jwt`；claims 含 `iss`、`sub`、`aud`、`client_id`、`sid`、`jti`、`iat`、`nbf`、`exp`（默认 60 分钟）、`scope`、`ver`（`TokenVersion`）、`token_use="access"`。
- **id_token**：HS256 JWT，header `alg=HS256`、`typ=JWT`；claims 含 `iss`、`sub`、`aud`、`azp`、`iat`、`exp`、`auth_time`、`nonce`、`at_hash`、`sid`、`preferred_username`、`name`、`token_use="id"`；仅用于前端展示身份，不可作为 Bearer 调用 API。
- **SSO 会话**：`nexus_iam_session` Cookie（`HttpOnly; SameSite=Lax; Path=/`，`Secure` 可配置，开发默认关闭），绝对有效期默认 480 分钟；数据库只存会话令牌 SHA-256 哈希。
- **授权码**：随机 256-bit（base64url），数据库只存 SHA-256 哈希；默认 60 秒有效、一次性原子消费。
- **即时撤销**：登出将 access token `jti` 哈希写入 `iam_revoked_tokens` 并撤销当前 SSO 会话；禁用/重置密码递增 `TokenVersion` 并撤销会话与未使用授权码；删除用户后旧令牌立即 401；仅影响当前用户/当前应用，无 SLO。
- **开发默认账号**：`admin / Admin@123456`（仅开发环境使用，来源 `appsettings.Development.json`；生产必须通过环境变量覆盖签名密钥与密码）。密码哈希使用 `pbkdf2-sha256`，无角色/管理员字段。
- **明确不提供**：刷新令牌（refresh token / `refresh_token`，令牌端点返回 `unsupported_grant_type`）、发现文档（Discovery / JWKS）、同意页（consent）、跨应用 SLO。

## 6. 错误处理

| 场景 | 表现 |
| --- | --- |
| 账号或密码错误 / 用户禁用 | `POST /api/auth/login` 返回 401 通用「用户名或密码错误」，登录页提示并停留 |
| `returnTo` 非法 / 缺失 | 登录页提示（后端 400），不跳转 |
| 非法 `client_id` / `redirect_uri` / `state` / PKCE 参数 | 授权端点 400 JSON OAuth 错误，不跳转、不签发授权码 |
| 授权码过期、重放、跨客户端、PKCE 校验失败 | 令牌端点 400 `invalid_grant`；前端跳 SSO 并提示重新登录 |
| 授权码换取使用了 `refresh_token` 等 | 令牌端点 400 `unsupported_grant_type` |
| 无效/过期/撤销/类型不符的 Bearer 令牌 | `/api/oauth/userinfo` 返回 401 `invalid_token`；管理 API 返回 401 包装错误 |
| 回调 state 不匹配 / 令牌交换失败 / id_token 校验失败 | admin 清理状态并以 `error=oauth_failed` 跳 SSO 登录页，无白屏、无循环 |
| 请求 401 | `handleUnauthorized()` 重新授权（SSO 会话有效时免密）；10 秒内循环 401 转 SSO 登录页 |
| 后端不可用 | 登录页/管理页显示可读错误，不白屏、不循环 |

## 7. 安全考虑

- `redirect_uri` 白名单由后端精确匹配校验（仅绝对 http/https、无 userinfo、无 fragment），前端只执行服务端返回的跳转地址；授权码与 `state` 校验均在后端或校验 pending 后完成。
- PKCE `S256` 防止授权码拦截；`state`/`nonce` 防 CSRF 与 id_token 重放；授权码一次性原子消费。
- 令牌与授权码不经过 URL 查询参数；登录后立即清除 URL 中的 `code`/`state`；页面 `Referrer-Policy: no-referrer`。
- 签名密钥仅由 IAM 后端持有（`Iam:Jwt:SigningKey`），不入库、不进前端环境变量或构建产物、不写入日志；含令牌响应设置 `Cache-Control: no-store`。
- id_token 前端仅做结构/claims/nonce/at_hash 校验，无密码学验签（无 JWKS/发现文档），仅用于展示；API 访问始终以后端校验的 access token 为准。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [SSO 登录需求](requirements.md) | 需求与验收标准 |
| [SSO 登录 API 契约](api-contract.yaml) | 接口摘要 |
| [SSO 登录测试计划](test-plan.md) | 测试策略 |
| [变更记录 ARCH-CHG-0009](../../../../architecture/changes/0009-iam-sso-login-and-management.md) | 设计、实施与决策记录 |
| [IAM 模块设计](../../../iam/design.md) | 后端端点、配置与数据模型 |
| [前端模块设计](../../design.md) | 前端模块与环境变量 |
| [系统架构概览](../../../../architecture/overview.md) | 认证链路总览 |
| [ADR-0002](../../../../architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md) | 认证与令牌架构决策 |
