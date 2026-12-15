# SSO 登录跳转 设计说明

- 功能标识：`frontend/sso-login`
- 关联需求：`requirements.md`
- 关联 API 契约：`api-contract.yaml`
- 关联变更：FUNC-CHG-0001

## 1. 总体流程

```text
用户 ──► admin (5666/5667) 路由守卫
           │ 无 token
           ▼
   window.location.replace(
     VITE_SSO_LOGIN_URL?redirect_uri=<当前绝对地址>)
           │
           ▼
   SSO 登录页 (5668/login)
           │ 提交账号密码
           ▼
   POST /api/sso/login {username, password, redirect_uri}
           │ 服务端：校验账号 → 校验 redirect_uri origin 白名单 → 签发 JWT
           ▼
   返回 {accessToken, userInfo, redirectUrl}
           │ 前端 location.replace(redirectUrl)
           ▼
   admin/?sso_token=JWT#/原路径
           │ bootstrap：resetAllStores → 读取并立即清除 token
           │           → setAccessToken → /user/info + /auth/codes
           ▼
   目标页面（已登录）
```

失败路径：

- SSO 登录失败（账号密码错误 / `redirect_uri` 非法）→ 登录页内错误提示，停留原页面。
- 回跳 token 无效或 mock 不可用 → admin 清除状态，`location.replace` 回 SSO 并携带 `sso_error`。

## 2. SSO 应用设计

### 2.1 工程

- Vite + Vue3 + TypeScript，无 UI 库；端口 5668，`strictPort: true`。
- `dev/sso-mock.ts` 以 Vite 插件形式注册 `apply: 'serve'` 中间件，仅开发期生效。
- 依赖：`jsonwebtoken`（签名）置于 `devDependencies`；`.env.development` 提供非 `VITE_` 前缀的 `SSO_JWT_SECRET` 与 `SSO_REDIRECT_WHITELIST`，避免泄漏到客户端产物。

### 2.2 登录页

- 读取 URL 的 `redirect_uri`、`sso_error`；缺失 `redirect_uri` 或已被 admin 标记错误时展示提示，不自动重试。
- 表单字段：username、password；提交中 loading、禁用按钮；错误信息区分"账号密码错误""redirect_uri 非法""服务不可用"。
- 登录成功后只执行 `window.location.replace(redirectUrl)`，不自行拼接 token。

### 2.3 mock 登录接口

`POST /api/sso/login`：

1. 解析并校验 JSON 体（字段缺失返回 400）。
2. 账号校验：沿用 Vben mock 账号（`vben/123456`、`admin/123456`、`jack/123456`）。失败返回 401。
3. `redirect_uri` 校验：`new URL()` 解析；协议限 http/https；拒绝含 username/password 的 URL；`url.origin` 必须精确等于白名单项之一。失败返回 400。
4. 签发 HS256 JWT：`{username, iat, exp}`，有效期 2 小时，secret 与 admin 的 `@vben/backend-mock` 一致（开发期 `access_token_secret`）。
5. 构造跳转地址：`const u = new URL(redirect_uri); u.searchParams.set('sso_token', token); return u.href`——兼容 hash 路由（token 位于 hash 之前，hash 内容原样保留）。
6. 响应 `Cache-Control: no-store`；不打印请求体或 token。

## 3. Admin 接入设计

### 3.1 新增 `src/utils/sso.ts`

- `createSsoLoginUrl(redirectUri, { error })`：`new URL(import.meta.env.VITE_SSO_LOGIN_URL)` + `searchParams.set('redirect_uri', ...)`；`error: true` 时附加 `sso_error=1`。
- `consumeSsoToken()`：用 `new URL(window.location.href)` 读取 `sso_token`；存在时通过 `history.replaceState` 删除该参数（保留 pathname/search/hash 与其他参数），返回 token。
- 回跳地址使用 `router.resolve(to.fullPath).href` 转绝对地址（`window.location.origin` + href），保留深链与 hash。

### 3.2 `src/bootstrap.ts`

在 `initStores` / `resetAllStores` 之后、`app.use(router)` 之前：

1. `resetAllStores()`；
2. `consumeSsoToken()` 读取并立即清理 URL；
3. 存在 token 时 `setAccessToken(token)`；
4. 并行调用 `getUserInfoApi()`、`getAccessCodesApi()`，写入 `userStore` 与 access codes；
5. 任一步失败：清除 token 与用户状态，`window.location.replace(createSsoLoginUrl(当前页, { error: true }))`；
6. 不在 bootstrap 中调用 `useAuthStore()`（此时 router 尚未安装）。

无 token 时跳过初始化，由路由守卫跳转 SSO。

### 3.3 `src/router/guard.ts`

- 核心路由分支：无 token 访问 `/auth/login` → 跳 SSO；有 token 访问登录页 → 回默认首页。
- 非核心路由：无 token → 跳 SSO 并 `return false`；有 token 进入原有权限逻辑。
- 跳 SSO 时附带 `redirect_uri = 当前页绝对地址`。

### 3.4 `src/store/auth.ts`

- `logout`：调用后端登出（mock 无操作）→ 清理 store → `window.location.replace(SSO 登录地址)`；使用应用基础地址作为回跳地址，不再跳本地 `/auth/login`。
- 401 触发的 `doReAuthenticate → logout` 自然回到 SSO。

### 3.5 环境变量

| 变量 | 说明 |
| --- | --- |
| `VITE_SSO_LOGIN_URL` | SSO 登录页地址，如 `http://localhost:5668/login` |
| `VITE_ROUTER_HISTORY` | `hash`（开发与生产一致，便于深链验证） |
| `VITE_GLOB_API_URL` | `/api`（经 Vite 代理到 Nitro mock） |
| `VITE_BASE` | `/` |

### 3.6 代理与 mock 端口

```ts
// vite.config.ts（iam-admin 示例）
application: {
  nitroMockOptions: {
    port: 5321,
  },
},
vite: {
  server: {
    strictPort: true, // 端口由 .env.development 的 VITE_PORT 提供（5666）
    proxy: {
      '/api': {
        target: 'http://localhost:5321/api', // 与 mock 端口一致
        changeOrigin: true,
        rewrite: (path) => path.replace(/^\/api/, ''), // /api/user/info -> /user/info
        ws: true,
      },
    },
  },
},
```

file-admin 对应 5667 / 5322；SSO 为 5668。代理 target 与 mock 端口必须一致，否则开发期接口全部失效且不易察觉。

## 4. Token 与账号

- 算法 HS256；claims：`username`、`iat`、`exp`（2h）；不携带角色/权限，权限仍由 `/auth/codes` 与用户信息决定。
- mock 账号（两个 admin 与 SSO 一致）：

| 账号 | 密码 | 角色 | 登录后首页 |
| --- | --- | --- | --- |
| vben | 123456 | super | `/analytics` |
| admin | 123456 | admin | `/workspace` |
| jack | 123456 | user | `/analytics` |

## 5. 错误处理

| 场景 | 表现 |
| --- | --- |
| 账号或密码错误 | 登录页提示，停留在登录页 |
| `redirect_uri` 非法/缺失 | 登录页提示，不发起跳转 |
| mock 服务不可用 | 登录页提示"服务暂不可用" |
| 回跳 token 无效 | admin 清理状态并回 SSO，登录页提示重新登录 |
| mock 停止时 admin 初始化失败 | 回 SSO，无白屏、无循环 |

## 6. 安全考虑

- `redirect_uri` 白名单在**服务端**校验 origin，前端只执行服务端返回的 `redirectUrl`，避免前端拼接目标。
- 跳转 URL 仅允许 http/https，拒绝 userinfo，防开放重定向与 URL 混淆。
- token 仅用于本地开发，登录后立即从地址栏移除；页面 `Referrer-Policy: no-referrer`。
- mock secret 只存在于开发期服务端与 vendor mock 的 `.env`，不进入前端构建产物。
- 生产迁移见模块设计第 7 节。
