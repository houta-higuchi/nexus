# 前端模块设计

## 1. 模块概述

前端模块包含三个独立应用，统一接入 IAM 后端的真实 OAuth2/OIDC 授权码 + PKCE 认证：

| 应用 | 目录 | 定位 | 技术栈 | 开发端口 |
| --- | --- | --- | --- | --- |
| IAM 管理后台 | `apps/iam-admin` | IAM 平台管理界面（含用户管理、应用管理） | Vue 3 + TypeScript + Vben Admin v5 + Ant Design Vue | 5666 |
| 文件管理后台 | `apps/file-admin` | 文件平台管理界面 | 同上 | 5667 |
| 通用 SSO 登录页 | `apps/sso` | 统一登录入口，登录后回跳目标应用 | Vue 3 + TypeScript + Vite（无 UI 库） | 5668 |

三个应用互不共享代码与依赖，各自独立安装、启动、构建。协作方式仅通过浏览器 URL 跳转与 IAM 后端公开 HTTP API 契约（开发环境经 Vite `/api` 代理转发到 `IAM_BACKEND_URL`，默认 `http://localhost:5000`）。

## 2. 目录结构

```text
apps/
├── README.md                 # 三应用总览与命令
├── iam-admin/
│   ├── src/
│   │   ├── api/core/         # 菜单/用户信息封装（不再调用 mock 接口）
│   │   ├── api/iam/          # 用户管理、应用管理 API 封装
│   │   ├── router/routes/modules/iam.ts  # /iam/users、/iam/apps 路由
│   │   ├── utils/oauth.ts    # PKCE/state/nonce、授权回调、401 处理
│   │   └── views/iam/        # 用户管理、应用管理页面
│   ├── vendor/vben/          # Vben v5.7.0 私有拷贝（见第 4 节）
│   ├── pnpm-workspace.yaml
│   └── ...
├── file-admin/               # 结构同 iam-admin，独立端口/命名空间
│   ├── src/
│   │   └── utils/oauth.ts
│   ├── vendor/vben/
│   └── ...
└── sso/
    ├── src/                  # 登录页（return_to 读取、POST /api/auth/login）
    ├── vite.config.ts        # 端口 5668、/api 代理到 IAM_BACKEND_URL
    └── ...
```

## 3. 技术栈与版本约束

- Node `^24.0.0`（推荐 24.19.0），pnpm 固定 `10.33.4`，通过 corepack 启用。
- Vben Admin v5.7.0（MIT），两个 admin 各自私有 vendor。
- Ant Design Vue 为两个后台唯一的 UI 组件库。
- 后端接口统一走 `/api` 前缀：开发期由各应用 Vite 代理转发到 IAM 后端 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，保留 `/api` 前缀不重写）；生产环境由网关同源转发。
- 已停用 Vben Nitro mock（`VITE_NITRO_MOCK=false`），开发期不再启动 Nitro mock 服务。

## 4. Vben 私有 vendor

两个 admin 各在自己的 `vendor/vben/` 中保存一份框架源码，保持上游原样：

```text
vendor/vben/
├── packages/                 # @vben/*、@vben-core/* 全部框架包
├── internal/
│   ├── node-utils/
│   ├── vite-config/
│   ├── tsconfig/
│   └── tailwind-config/
├── apps/backend-mock/        # 上游自带开发 mock（本仓库已停用，不再启动）
├── LICENSE
└── VENDOR.md                 # 来源、清单、补丁记录、升级步骤
```

决策与备选方案见 [ADR-0001](../../architecture/decisions/0001-per-app-vben-vendoring.md)。

开发期特殊约定：

- `@vben/vite-config` 等包从 `dist` 加载，依赖根 `postinstall` 脚本执行 `pnpm -r run stub --if-present` 生成构建产物；安装后应确认 `vendor/vben/internal/vite-config/dist/index.mjs` 存在。
- Vben 的 `findMonorepoRoot()` 向上查找 `pnpm-lock.yaml`，因此**所有前端命令必须以各自 app 根目录为 CWD 执行**，且不得在 Nexus 根目录创建 pnpm workspace/lockfile。
- 上游的 app 级全局 SCSS 自动注入依赖 `apps/` 前缀路径，在"应用即 workspace 根"的布局下不会触发；当前应用未使用应用级 SCSS，如后续需要请手动 import 并记录。
- 通过 `application.injectMetadata: false` + `vite.define` 注入精简的 `__VBEN_ADMIN_METADATA__`，避免把 vendor 内 workspace 依赖信息写入构建产物。

## 5. 真实 IAM 登录与 OAuth2/OIDC 授权码 + PKCE 流程

详细契约与实现见 [SSO 登录功能文档](features/sso-login/requirements.md) 与 [设计说明](features/sso-login/design.md)。

```text
浏览器(未登录) ──► admin 路由守卫
                    │ 无 access token：生成 state/nonce/PKCE(S256)，保存深链 returnTo
                    ▼
        GET http://localhost:5000/api/oauth/authorize?response_type=code&client_id=...&redirect_uri=...&state=...&code_challenge=...&code_challenge_method=S256
                    │ 无 SSO 会话
                    ▼
        SSO 登录页 http://localhost:5668/login?return_to=<authorize URL>
                    │ 账号密码提交 → POST /api/auth/login
                    ▼
        服务端创建 SSO 会话（HttpOnly Cookie nexus_iam_session）并返回 redirectUrl
                    │ 回到 authorize → 校验白名单与 PKCE → 签发一次性授权码
                    ▼
        admin/?code=...&state=...（URL 不携带令牌）
                    │ bootstrap 清除 code/state 并校验 state → POST /api/oauth/token（code_verifier）
                    ▼
        access_token + id_token（HS256 JWT）→ 校验 id_token claims → 恢复 returnTo 深链
```

- 未登录访问任一 admin（含深链）→ 跳转授权端点 → SSO 登录页；登录成功后回到原深链。
- 回调交换令牌后 access token 通过同源请求头发送（`Authorization: Bearer`），不通过 URL 传递。
- 登出调用 `POST /api/auth/logout` 后回到 SSO 登录页；401 时清理本地登录态并以 `handleUnauthorized` 重新授权（同一应用 10 秒内重复 401 不再自动跳转，避免循环）。
- 令牌过期后通过重新授权继续使用（SSO 会话有效时无需重新输入密码）；不提供刷新令牌（refresh token）、发现文档（Discovery）、同意页（consent）、跨应用单点登出广播（SLO）。
- 前端不持有任何签名密钥或 client secret；id_token 仅用于界面身份展示（前端无法验签，只校验 claims）。

## 6. 环境变量与代理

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

- 开发代理：非 `VITE_` 变量 `IAM_BACKEND_URL`（默认 `http://localhost:5000`），仅 Vite dev server 读取，不进入前端产物；将 `/api` 原样转发到 IAM 后端（`/api/oauth/token`、`/api/oauth/userinfo`、`/api/auth/logout`、`/api/users`、`/api/apps` 等）。
- `apps/sso/.env.development`：`IAM_BACKEND_URL=http://localhost:5000`、`VITE_IAM_API_BASE=/api`；Vite 端口 5668，`/api` 代理到 `IAM_BACKEND_URL` 不重写。

## 7. IAM 管理页面（`apps/iam-admin`）

- 路由：`src/router/routes/modules/iam.ts` 注册 `/iam/users`（用户管理）与 `/iam/apps`（应用管理），所有已登录用户可见（无角色/权限元数据）；不删除既有 dashboard/demos 路由。
- API：`src/api/iam/users.ts`（`/users`、`/users/{id}`、`/users/{id}/password`）、`src/api/iam/apps.ts`（`/apps`、`/apps/{id}`），基于现有 `requestClient`（`baseURL=/api`，响应拦截器解包 `data`）。
- 页面：`src/views/iam/users/index.vue`（关键词搜索、分页、新建/编辑/重置密码/删除确认，字段级错误展示）与 `src/views/iam/apps/index.vue`（关键词搜索、分页、新建/编辑/删除确认）；使用 Ant Design Vue 组件，不新增 UI 依赖。
- 国际化：`src/locales/langs/zh-CN/page.json`、`en-US/page.json` 新增 `iam` 相关文案。
- `apps/file-admin` 不新增管理页面，仅认证方式变化，既有功能/路由保持。

## 8. 开发命令

每个应用独立执行（示例为 iam-admin）：

```bash
cd apps/iam-admin
corepack pnpm install
corepack pnpm dev        # http://localhost:5666
corepack pnpm typecheck
corepack pnpm build
corepack pnpm preview
```

- 三个应用同时开发时需分别安装依赖、分别执行命令；启动前端前先启动 IAM 后端（`http://localhost:5000`，见 [后端 README](../../../aspnet-core/README.md)）。
- 后端默认开发账号 `admin / Admin@123456` 仅开发环境使用（见 `appsettings.Development.json`）。

## 9. 已知限制

- 开发服务器与后端仅监听本机，未做 HTTPS 与生产部署加固。
- 两个 admin 的 vendor 重复，升级需分别执行；上游 Vben 的本地登录页保留在代码中，由路由守卫拦截跳转 SSO，未删除。
- 前端无单元测试框架/E2E；验证依赖后端 Unit/Integration Test、前端 Static Analysis 与 Build Verification（`corepack pnpm typecheck`、`corepack pnpm build`）。
- 前端无法对 id_token 做密码学签名验证（无 JWKS/发现文档，签名密钥不进前端），只校验结构/claims/nonce/at_hash；id_token 仅用于展示，API 认证只认后端校验的 access token。
- 明确不提供：刷新令牌、SLO、发现文档（Discovery）、同意页（consent）。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [SSO 登录需求](features/sso-login/requirements.md) | 真实 IAM 登录需求 |
| [SSO 登录设计](features/sso-login/design.md) | 授权码 + PKCE 前端设计 |
| [SSO 登录测试计划](features/sso-login/test-plan.md) | 自动化测试与验收边界 |
| [SSO 登录 API 契约](features/sso-login/api-contract.yaml) | 前端使用的接口摘要 |
| [IAM 模块设计](../iam/design.md) | IAM 后端设计与配置 |
| [系统架构概览](../../architecture/overview.md) | 组件与认证链路 |
| [应用说明](../../../apps/README.md) | 安装、启动与常见问题 |
| [ADR-0001](../../architecture/decisions/0001-per-app-vben-vendoring.md) | 前端 vendor 决策 |
| [ADR-0002](../../architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md) | IAM 认证与令牌决策 |
