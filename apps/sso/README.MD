# 通用 SSO 登录页面

`apps/sso` 是 Nexus 的统一 SSO 登录入口，接入 IAM 后端的真实认证接口（`POST /api/auth/login`），登录成功后回到目标应用（`iam-admin` 5666 / `file-admin` 5667）。

## 技术栈

- Vue 3 + TypeScript
- Vite（无 UI 组件库）
- Node 24 + pnpm 10.33.4（corepack）

## 功能

- 读取 URL 中的 `return_to`（IAM 后端授权端点生成的 `/api/oauth/authorize` 地址）与可选错误标记（如 `error=oauth_failed`）；缺少 `return_to` 时展示提示并禁用提交，不自行构造授权地址。
- 表单提交用户名与密码到 `POST /api/auth/login`（经同源 `/api` 代理转发到 IAM 后端），请求体 `{ username, password, returnTo }`；提交中显示 loading 并禁用重复提交。
- 登录成功后仅执行服务端返回的 `data.redirectUrl`（`window.location.replace`），不在前端拼接令牌，令牌与授权码不经过 URL。
- 账号或密码错误、`returnTo` 非法、网络不可用时在页面内展示可读错误（优先后端 `message`），停留当前页。
- 页面无写死测试账号提示、无 mock 接口调用；保持 `Referrer-Policy: no-referrer`。

## 目录结构

```text
apps/sso/
├── src/                # 登录页（Vue 3 + TS）
├── vite.config.ts      # 端口 5668（strictPort）、/api 代理到 IAM_BACKEND_URL（不重写）
├── .env.development    # IAM_BACKEND_URL=http://localhost:5000、VITE_IAM_API_BASE=/api
└── .env.production
```

- `IAM_BACKEND_URL` 为非 `VITE_` 变量，仅 Vite dev server 读取，不进入浏览器产物；
- Vite 将 `/api` 原样代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，保留 `/api` 前缀）。

## 开发

先启动 IAM 后端（仓库根目录执行，详见 [后端 README](../../aspnet-core/README.md)）：

```bash
dotnet build aspnet-core/Nexus.Iam.sln
dotnet run --project aspnet-core/services/Nexus.Iam.HttpApi.Host
```

开发默认账号 `admin / Admin@123456`（仅开发环境使用，配置位于 `appsettings.Development.json`；生产环境必须通过环境变量覆盖签名密钥与密码）。

再启动 SSO 登录页：

```bash
nvm use            # Node 24（见 .nvmrc）
cd apps/sso
corepack pnpm install
corepack pnpm dev  # http://localhost:5668
```

正常情况下无需直接访问登录页：打开 `http://localhost:5666`（iam-admin）或 `http://localhost:5667`（file-admin）时，未登录会经授权端点自动跳转到 `http://localhost:5668/login?return_to=...`。手动访问时需携带后端生成的 `return_to` 参数。

## 登录流程

```text
未登录访问 admin（iam-admin 5666 / file-admin 5667）
        │ admin 生成 state/nonce/PKCE(S256)
        ▼
GET http://localhost:5000/api/oauth/authorize
        │ 无 SSO 会话 → 302
        ▼
http://localhost:5668/login?return_to=<authorize URL>
        │ 提交账号密码 → POST /api/auth/login（同源 /api 代理）
        ▼
后端校验凭据 → 创建 SSO 会话（HttpOnly Cookie nexus_iam_session）→ 返回 redirectUrl
        │ location.replace(redirectUrl) → 回到 authorize
        ▼
authorize 校验白名单与 PKCE → 签发一次性授权码 → 302 回 admin（URL 不含令牌）
        │ admin 以授权码调用 POST /api/oauth/token 换取 access_token / id_token
        ▼
已登录，恢复原深链
```

- SSO 会话 Cookie 为 `HttpOnly; SameSite=Lax; Path=/`，`Secure` 可配置（开发默认关闭），绝对有效期默认 480 分钟；数据库只存会话令牌的 SHA-256 哈希；
- 授权码默认 60 秒有效、一次性原子消费；
- 明确不提供：刷新令牌（refresh token / `refresh_token`）、跨应用单点登出广播（SLO）、发现文档（Discovery / JWKS）、同意页（consent）。

## 接口

本应用仅调用：

- `POST /api/auth/login`：SSO 登录；
- 跳转 `GET /api/oauth/authorize`（由 `return_to` 指向，后端签发授权码后回跳 admin）。

相关后端接口（admin 调用）：`POST /api/oauth/token`、`GET /api/oauth/userinfo`、`POST /api/auth/logout`、`/api/users`、`/api/apps`。完整契约见 [SSO 登录 API 契约](../../docs/modules/frontend/features/sso-login/api-contract.yaml) 与 [SSO 登录设计](../../docs/modules/frontend/features/sso-login/design.md)。

## 构建与检查

```bash
corepack pnpm typecheck
corepack pnpm build     # 产物在 dist/
corepack pnpm preview   # 生产预览
```

## 安全说明

- 前端不持有签名密钥（`Iam:Jwt:SigningKey`）或 OAuth client secret；签名密钥仅由 IAM 后端持有；
- `return_to` 仅接受后端生成、`Iam:OAuth:Issuer` 下的 `/api/oauth/authorize` 地址；`redirect_uri` 白名单由后端精确匹配校验；
- 登录页不返回令牌，只返回 `redirectUrl`；含令牌/授权码/密码的响应设置 `Cache-Control: no-store`；页面保持 `Referrer-Policy: no-referrer`；
- 密码使用 `pbkdf2-sha256` 存储；令牌为 `HS256` JWT，`TokenVersion` 与 `jti` 撤销即时失效。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [前端应用说明](../README.md) | 三应用总览与常见问题 |
| [后端 README](../../aspnet-core/README.md) | IAM 后端构建、运行与配置 |
| [IAM 模块设计](../../docs/modules/iam/design.md) | 后端端点、数据模型与配置 |
| [SSO 登录设计](../../docs/modules/frontend/features/sso-login/design.md) | 前端与后端交互设计 |
| [系统架构概览](../../docs/architecture/overview.md) | 组件与认证链路 |
| [变更记录 ARCH-CHG-0009](../../docs/architecture/changes/0009-iam-sso-login-and-management.md) | 实施与决策记录 |
