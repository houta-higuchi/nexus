# 前端应用

`apps/` 下包含三个相互独立的前端应用，统一接入 IAM 后端（`http://localhost:5000`）的真实 OAuth2/OIDC 授权码 + PKCE 认证：

| 应用 | 目录 | 定位 | 技术栈 | 开发端口 |
| --- | --- | --- | --- | --- |
| IAM 管理后台 | `iam-admin/` | IAM 平台管理界面（含用户管理、应用管理） | Vue 3 + TypeScript + Vben Admin v5 + Ant Design Vue | 5666 |
| 文件管理后台 | `file-admin/` | 文件平台管理界面 | 同上 | 5667 |
| 通用 SSO 登录页 | `sso/` | 统一登录入口，登录后回跳目标应用 | Vue 3 + TypeScript + Vite（无 UI 库） | 5668 |

三个应用各自拥有独立的依赖、构建配置与启动命令，互不共享代码或 pnpm workspace。协作方式仅通过浏览器 URL 跳转与 IAM 后端公开 HTTP API 契约（开发期经 Vite `/api` 代理转发到 IAM 后端）。

## 1. 环境要求

- Node `^24.0.0`（开发验证版本 24.19.0，见各应用 `.nvmrc`）；
- pnpm `10.33.4`，建议通过 corepack 启用；
- .NET SDK 8（用于启动 IAM 后端）；
- 本机需保持 5000（IAM 后端）、5666、5667、5668 端口空闲。

```bash
export PATH="$HOME/.nvm/versions/node/v24.19.0/bin:$PATH"
export COREPACK_ENABLE_DOWNLOAD_PROMPT=0
corepack enable
```

## 2. 后端与配置

先启动 IAM 后端，再启动前端应用（详见 [后端 README](../aspnet-core/README.md)）：

```bash
# 仓库根目录
dotnet build aspnet-core/Nexus.Iam.sln
dotnet run --project aspnet-core/services/Nexus.Iam.HttpApi.Host
```

- 后端默认监听 `http://localhost:5000`，首次启动自动迁移 SQLite 数据库 `data/nexus-iam.db` 并写入种子数据（预置应用 `iam-admin`、`file-admin` 与初始用户）；删除该文件后可重新初始化；
- **仅开发环境默认账号**：`admin / Admin@123456`（仅开发环境使用，位于 `appsettings.Development.json`，其中同时包含开发用 HS256 签名密钥）；生产环境必须通过环境变量覆盖 `Iam__Jwt__SigningKey` 与 `Iam__Seed__InitialUser__Password`。

## 3. 安装与启动

两个 admin 应用是 Vben Monorepo 的私有裁剪工程，依赖 `vendor/vben/` 与 stub 构建，安装后必须确认 `vendor/vben/internal/vite-config/dist/index.mjs` 存在。

```bash
# 三个应用分别安装（均在各自目录执行）
cd apps/iam-admin && corepack pnpm install
cd apps/file-admin && corepack pnpm install
cd apps/sso && corepack pnpm install
```

分别启动（三个终端）：

```bash
cd apps/iam-admin && corepack pnpm dev    # http://localhost:5666
cd apps/file-admin && corepack pnpm dev   # http://localhost:5667
cd apps/sso && corepack pnpm dev          # http://localhost:5668
```

- 开发期各应用 Vite 将 `/api` 代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，非 `VITE_` 变量，仅 dev server 读取，不进入浏览器产物），保留 `/api` 前缀不重写；后端不启用 CORS；
- `VITE_NITRO_MOCK=false`，开发期不再启动 Nitro mock 服务；
- 所有前端命令都必须以**应用根目录**为 CWD。Vben 的 `findMonorepoRoot()` 向上查找 `pnpm-lock.yaml`，在 Nexus 根目录执行会定位错误；仓库根目录不提供 pnpm workspace。

## 4. 环境变量

管理后台（`apps/iam-admin`、`apps/file-admin` 的 `.env.development` / `.env.production`）：

| 变量 | iam-admin | file-admin | 说明 |
| --- | --- | --- | --- |
| `VITE_PORT` | `5666` | `5667` | 开发端口（`strictPort`） |
| `VITE_GLOB_API_URL` | `/api` | `/api` | 业务/管理 API 同源前缀 |
| `VITE_ROUTER_HISTORY` | `hash` | `hash` | hash 路由，保留深链 |
| `VITE_NITRO_MOCK` | `false` | `false` | 停用 Vben Nitro mock |
| `VITE_SSO_LOGIN_URL` | `http://localhost:5668/login` | 同左 | SSO 登录页地址 |
| `VITE_IAM_ISSUER` | `http://localhost:5000` | 同左 | 授权端点与令牌 `iss` 校验基准 |
| `VITE_IAM_CLIENT_ID` | `iam-admin` | `file-admin` | 公开客户端标识 |
| `VITE_IAM_REDIRECT_URI` | `http://localhost:5666/` | `http://localhost:5667/` | 固定回调地址（与后端白名单精确匹配） |
| `IAM_BACKEND_URL` | `http://localhost:5000` | 同左 | 仅 `.env.development`，Vite dev 代理目标（不进入产物） |

SSO 登录页（`apps/sso/.env.development`）：

| 变量 | 值 | 说明 |
| --- | --- | --- |
| `IAM_BACKEND_URL` | `http://localhost:5000` | Vite dev 代理目标（非 `VITE_`，不进入产物） |
| `VITE_IAM_API_BASE` | `/api` | 登录请求的同源 API 前缀 |

前端公开配置不含任何签名密钥或 client secret。

## 5. 常用命令

以 iam-admin 为例（file-admin、sso 相同）：

```bash
corepack pnpm dev        # 开发服务器
corepack pnpm typecheck  # vue-tsc 类型检查
corepack pnpm build      # 生产构建（vite --mode production）
corepack pnpm preview    # 预览构建产物
```

后端测试（仓库根目录）：`dotnet test aspnet-core/Nexus.Iam.sln`（Unit Test 与 Integration Test）。

## 6. 真实登录流程

```text
未登录访问 admin（可带深链）
        │ 路由守卫生成 state/nonce/PKCE(S256)，保存 returnTo 到 sessionStorage
        ▼
GET http://localhost:5000/api/oauth/authorize?response_type=code&client_id=...&redirect_uri=...&state=...&code_challenge=...&code_challenge_method=S256
        │ 无 SSO 会话 → 302
        ▼
SSO 登录页：http://localhost:5668/login?return_to=<authorize URL>
        │ 提交账号密码 → POST /api/auth/login
        ▼
后端创建 SSO 会话（HttpOnly Cookie nexus_iam_session）并返回 redirectUrl
        │ 回到 authorize → 校验白名单与 PKCE → 签发一次性授权码（60s）
        ▼
admin/?code=...&state=...（URL 不携带令牌）
        │ bootstrap 立即清除 code/state，校验 state → POST /api/oauth/token（code_verifier）
        ▼
access_token + id_token（HS256 JWT）→ 校验 id_token claims → 恢复 returnTo 深链
```

- 令牌不出现在 URL 中；`id_token` 仅用于界面身份展示（前端只校验结构/claims/nonce/at_hash，不做密码学验签），API 认证只认后端校验的 `access_token`；页面刷新缺少用户信息时调用 `GET /api/oauth/userinfo`；
- 登出调用 `POST /api/auth/logout`（撤销当前令牌与 SSO 会话）后回到 SSO 登录页；
- 请求 401 时清理本地登录态并经授权端点重新认证（SSO 会话有效时无需再次输入密码）；同一应用 10 秒内重复 401 直接跳 SSO 登录页以避免循环；
- SSO 会话有效期内打开另一个后台（`iam-admin` / `file-admin`）无需重复输入账号密码；
- 明确不提供：刷新令牌（refresh token / `refresh_token`）、跨应用单点登出广播（SLO）、发现文档（Discovery / JWKS）、同意页（consent）。

## 7. IAM 管理页面（`apps/iam-admin`）

- `/iam/users`：用户管理（关键词检索、分页、新建、编辑显示名/启用状态、重置密码、删除确认），调用 `/api/users`、`/api/users/{id}`、`/api/users/{id}/password`；
- `/iam/apps`：应用管理（关键词检索、分页、新建、编辑、删除确认），调用 `/api/apps`、`/api/apps/{id}`；
- `iam_apps` 仅维护平台接入应用清单，其增删查改不影响 OAuth 客户端注册、回跳白名单与登录授权；
- 本期无角色/权限模型，任意已登录用户均可访问管理页面与调用管理 API。

## 8. 常见问题

- **端口被占用**：三个应用的 Vite 均启用 `strictPort`，会直接报错退出。请先释放 5666/5667/5668（以及后端 5000）。
- **登录后仍回 SSO / 登录请求失败**：确认 IAM 后端已在 `http://localhost:5000` 启动，且各应用 `IAM_BACKEND_URL` 指向正确；SSO 登录页 `/api/auth/login` 经同源代理转发到后端。
- **修改用户状态或重置密码后被登出（401）**：这是预期行为——禁用、重置密码会递增 `TokenVersion` 并撤销会话与未使用授权码，旧令牌立即失效，前端将重新走授权流程。
- **登录后数据库异常或需重新初始化**：停止后端后删除仓库根相对路径 `data/nexus-iam.db`，重新启动即重新迁移并写入种子数据。
- **安装后类型检查报 Vben 源码错误**：检查 `pnpm-workspace.yaml` 中的 Vue / vue-tsc / vue-router 版本 overrides 是否被改动，需与 Vben v5.7.0 上游 lockfile 对齐。
- **修改 `vendor/vben/` 源码需重新 stub**：本仓库约定 vendor 保持上游原样，如需修改必须在 `vendor/vben/VENDOR.md` 记录原因并重新执行 `pnpm -r run stub --if-present`。

## 9. 相关文档

- [前端模块设计](../docs/modules/frontend/design.md)
- [SSO 登录设计](../docs/modules/frontend/features/sso-login/design.md)
- [SSO 登录需求](../docs/modules/frontend/features/sso-login/requirements.md)
- [SSO 登录 API 契约](../docs/modules/frontend/features/sso-login/api-contract.yaml)
- [SSO 登录测试计划](../docs/modules/frontend/features/sso-login/test-plan.md)
- [IAM 模块设计](../docs/modules/iam/design.md)
- [系统架构概览](../docs/architecture/overview.md)
- [后端 README](../aspnet-core/README.md)
- [SSO 应用说明](sso/README.MD)
- [ADR-0001：前端 vendor](../docs/architecture/decisions/0001-per-app-vben-vendoring.md)
- [ADR-0002：IAM 认证与令牌](../docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md)
- [变更记录 ARCH-CHG-0009](../docs/architecture/changes/0009-iam-sso-login-and-management.md)
- [变更记录 ARCH-CHG-0001](../docs/architecture/changes/0001-frontend-apps-scaffold.md)
