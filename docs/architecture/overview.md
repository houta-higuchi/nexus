# 系统架构概览

Nexus 是面向企业应用场景的模块化技术平台，采用 Monorepo 组织 .NET 后端、Python AI 服务与 Vue 前端，按业务能力划分模块（IAM、File、AI Knowledge）。

## 1. 总体架构

```text
┌──────────────────────────── 浏览器 ────────────────────────────┐
│  apps/iam-admin (5666)   apps/file-admin (5667)   apps/sso (5668) │
│  Vue 3 + Vben Admin v5     Vue 3 + Vben Admin v5   Vue 3 + Vite   │
└───────────────┬──────────────────┬──────────────────┬────────────┘
                │  /api 代理（Vite dev proxy → IAM_BACKEND_URL，默认 http://localhost:5000）
                ▼
        aspnet-core/services/Nexus.Iam.HttpApi.Host (5000)
        ├── Nexus.Iam.HttpApi          # 控制器 + IamBearer 认证处理器
        ├── Nexus.Iam.Application      # OAuth2/OIDC、令牌、会话、用户/应用管理、种子
        ├── Nexus.Iam.Domain           # 实体与仓储接口
        └── Nexus.Iam.EntityFrameworkCore → SQLite data/nexus-iam.db
```

- `aspnet-core/`：.NET 8 / ABP 8.3.x 后端，当前包含 IAM 模块与宿主 `Nexus.Iam.HttpApi.Host`（监听 `http://localhost:5000`）。
- `apps/`：三个相互独立的前端应用（`iam-admin` 5666、`file-admin` 5667、`sso` 5668），只通过浏览器跳转与 IAM 公开 HTTP API 契约协作。
- `fast-api/`：Python FastAPI AI 知识服务（`knowledgebase`，建设中）。
- `docs/`：架构、模块设计、变更记录与架构决策。

## 2. 组件与运行关系

| 组件 | 目录 | 端口 / 地址 | 职责 |
| --- | --- | --- | --- |
| IAM 后端宿主 | `aspnet-core/services/Nexus.Iam.HttpApi.Host` | `http://localhost:5000` | 认证、OAuth2/OIDC、用户管理、应用管理；SQLite 持久化 |
| IAM 管理后台 | `apps/iam-admin` | `5666` | 登录后提供用户管理（`/iam/users`）与应用管理（`/iam/apps`）页面 |
| 文件管理后台 | `apps/file-admin` | `5667` | 文件平台管理界面；接入真实 IAM 认证 |
| 通用 SSO 登录页 | `apps/sso` | `5668` | 统一登录入口；读取 `return_to` 并提交账号密码 |
| IAM 数据库 | `data/nexus-iam.db` | 本地文件 | 用户、应用、SSO 会话、授权码、撤销令牌（SQLite） |

- 启动顺序：先启动 IAM 后端（`dotnet run --project aspnet-core/services/Nexus.Iam.HttpApi.Host`，`http://localhost:5000`），再启动三个前端应用。
- 开发环境每个前端 Vite 将 `/api` 前缀请求代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，不重写路径）；生产环境由网关同源转发 `/api`。
- 后端不启用 CORS；开发期同源代理、生产网关转发。

## 3. 认证与授权链路（OAuth2/OIDC 授权码 + PKCE）

```text
未登录访问 admin（含深链）
  └─► 路由守卫生成 state、nonce、PKCE code_verifier / code_challenge(S256)
       整页跳转 GET http://localhost:5000/api/oauth/authorize?response_type=code&client_id=...&redirect_uri=...&state=...&nonce=...&code_challenge=...&code_challenge_method=S256
  └─► 无 SSO 会话 → 302 http://localhost:5668/login?return_to=<authorize URL>
       用户提交账号密码 → POST /api/auth/login {username, password, returnTo}
       → 校验通过：创建服务端 SSO 会话，设置 HttpOnly Cookie nexus_iam_session，返回 redirectUrl(returnTo)
       → 浏览器回到 /api/oauth/authorize
  └─► 有 SSO 会话 → 校验 client_id / redirect_uri 白名单（精确匹配）/ state / PKCE，签发一次性随机授权码（存哈希）
       → 302 回 redirect_uri?code=...&state=...（URL 不携带令牌）
  └─► admin bootstrap 校验 state，POST /api/oauth/token（application/x-www-form-urlencoded，含 code_verifier）
       → 返回 HS256 JWT access_token + id_token（默认 60 分钟）
       → 前端解码校验 id_token claims（iss/aud/exp/token_use/nonce/at_hash），映射用户信息，恢复深链
```

- 管理 API（`/api/users`、`/api/apps`）与 `/api/oauth/userinfo` 要求 `Authorization: Bearer <access_token>`；后端校验 HS256 签名、`iss`/`aud`/`exp`/`nbf`、`token_use=access`、用户存在且启用、`TokenVersion == ver`、`jti` 未被撤销。
- 登出调用 `POST /api/auth/logout`：撤销当前 access token（`jti` 哈希）与当前 SSO 会话，前端清理本地状态并回到 SSO 登录页。
- 401 处理：清理本地登录态后重新走授权端点（SSO 会话仍有效时免重新输入密码），带 10 秒循环保护。
- 明确不提供：刷新令牌（refresh token）、跨应用单点登出广播（SLO）、发现文档（Discovery / JWKS）、同意页（consent）。

详细设计见 [IAM 模块设计](../modules/iam/design.md) 与 [SSO 登录设计](../modules/frontend/features/sso-login/design.md)；契约见 [API 契约](../modules/frontend/features/sso-login/api-contract.yaml) 与 `docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`。

## 4. 模块与边界

Nexus 按业务能力划分模块：IAM、File、AI Knowledge；前端应用作为独立的交付单元位于 `apps/`。模块边界、允许的依赖方向（仅公开 API 契约）与禁止事项见 [模块边界](module-boundaries.md)。

## 5. 技术栈

.NET 8 / ABP 8.3.x / EF Core + SQLite / xUnit 后端，Vue 3 + TypeScript + Vben Admin v5 前端，详见 [技术栈](technology-stack.md)。

## 6. 数据与持久化

IAM 使用 SQLite（默认 `data/nexus-iam.db`），启动时自动迁移（`20261215141134_InitialCreate`）并执行幂等种子（初始用户 `admin` 与默认应用 `iam-admin`、`file-admin`，开发默认账号 `admin / Admin@123456` 仅开发环境使用，位于 `appsettings.Development.json`）。重置数据可删除该文件后重启。

## 7. 历史文档

历史变更记录保留在 `docs/architecture/changes/`，架构决策见 `docs/architecture/decisions/`（ADR-0001 前端 vendor、ADR-0002 IAM 认证与令牌）：
[ADR-0001](decisions/0001-per-app-vben-vendoring.md)、[ADR-0002](decisions/0002-iam-oauth-pkce-jwt-tokens.md)、[ARCH-CHG-0009](changes/0009-iam-sso-login-and-management.md)。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [模块边界](module-boundaries.md) | 模块职责与依赖约束 |
| [技术栈](technology-stack.md) | 技术选型与版本 |
| [IAM 模块设计](../modules/iam/design.md) | IAM 后端工程、数据模型与流程 |
| [前端模块设计](../modules/frontend/design.md) | 三个前端应用与认证接入 |
| [SSO 登录设计](../modules/frontend/features/sso-login/design.md) | 授权码 + PKCE + 令牌校验 |
| [File 模块设计](../modules/file/design.md) | 文件模块（建设中） |
| [后端 README](../../aspnet-core/README.md) | 后端构建、启动与配置 |
| [仓库 README](../../README.md) | 快速开始 |
| [开发流程](../development/workflow.md) | 编码工作流与门禁 |
