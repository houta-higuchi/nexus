# 通用SSO登录页面

## 技术栈
- Vue 3 + TypeScript
- Vite（无 UI 组件库）
- Node 24 + pnpm 10.33.4

## 功能模块
- 待定。
- 当前已实现：使用开发 mock 账号登录成功后，携带 token 跳转回目标应用（本地闭环）。

## 目录结构

```text
apps/sso/
├── dev/sso-mock.ts     # 开发期 mock 登录接口（仅 serve 模式注册）
├── src/                # 登录页（Vue 3 + TS）
├── vite.config.ts      # 端口 5668、白名单与签名密钥读取
└── .env.development    # 仅开发期：SSO_JWT_SECRET / SSO_REDIRECT_WHITELIST
```

## 开发

```bash
nvm use            # Node 24（见 .nvmrc）
cd apps/sso
corepack pnpm install
corepack pnpm dev  # http://localhost:5668/login?redirect_uri=...
```

登录页需要携带 `redirect_uri` 才能提交；正常从业务系统（iam-admin / file-admin）自动跳转进入，也可手动访问：

```text
http://localhost:5668/login?redirect_uri=http://localhost:5666/
```

## 开发测试账号

| 账号 | 密码 | 角色 |
| --- | --- | --- |
| vben | 123456 | super |
| admin | 123456 | admin |
| jack | 123456 | user |

## mock 登录接口

- `POST /api/sso/login`，请求 `{ username, password, redirect_uri }`；
- 校验账号（与 Vben backend-mock 一致）、校验 `redirect_uri` origin 白名单；
- 签发 HS256 JWT（claims 仅 `username/iat/exp`，有效期 2 小时）；
- 返回 `{ accessToken, userInfo, redirectUrl }`，`redirectUrl` 已追加 `sso_token`；
- 响应带 `Cache-Control: no-store`，服务端不打印 token。

接口仅在 `vite dev` 下存在（`apply: 'serve'`），生产构建不包含。完整契约见
`docs/modules/frontend/features/sso-login/api-contract.yaml`。

## 配置（仅开发期）

`.env.development` 中：

- `SSO_JWT_SECRET`：JWT 签名密钥，必须与 admin 的 Vben backend-mock 一致（默认 `access_token_secret`）；
- `SSO_REDIRECT_WHITELIST`：允许回跳的 origin，逗号分隔，按 origin 精确匹配（默认 localhost/127.0.0.1 的 5666、5667）。

两者均无 `VITE_` 前缀，仅由 `vite.config.ts` 读取，不会进入浏览器产物。

## 登录流程

1. 业务系统未登录时跳转 `登录页?redirect_uri=<当前地址>`；
2. 用户提交账号密码 → 浏览器请求 `/api/sso/login`；
3. 服务端校验后返回回跳地址，页面执行 `location.replace`；
4. 业务系统读取 `sso_token` 并初始化登录态，随后立即从地址栏清除。

## 构建与检查

```bash
corepack pnpm typecheck
corepack pnpm build     # 产物在 dist/
corepack pnpm preview   # 生产预览，/api/sso/login 应返回 404
```

## 安全说明

- 本期为本地 mock，token 经 URL 传递，仅用于开发联调；
- `redirect_uri` 白名单在服务端校验，拒绝非 http/https、带 userinfo 的 URL；
- 页面设置 `Referrer-Policy: no-referrer`，业务系统收到 token 后立即从地址栏移除；
- 接入真实 IAM 时替换为授权码 / OIDC 流程，详见 `docs/modules/frontend/features/sso-login/design.md`。
