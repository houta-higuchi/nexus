# 技术栈

Nexus 按技术栈隔离组织代码：.NET 后端（`aspnet-core/`）、Python AI 服务（`fast-api/`）与 Vue 前端（`apps/`）各自独立演进，通过 API 契约协作。

## 1. 技术栈总览

| 层 / 单元 | 技术 | 版本 / 说明 |
| --- | --- | --- |
| IAM 后端 | .NET | 8（`net8.0`） |
| IAM 后端框架 | ABP | 8.3.x：`Volo.Abp.Core`、`Volo.Abp.AspNetCore.Mvc`、`Volo.Abp.EntityFrameworkCore`、`Volo.Abp.Ddd.Application` 8.3.1；`Volo.Abp.Autofac` 8.3.0 |
| ORM / 数据库 | EF Core + SQLite | EF Core 8.0.8、`Microsoft.EntityFrameworkCore.Sqlite` 8.0.8、`Microsoft.EntityFrameworkCore.Design` 8.0.8；数据库文件 `data/nexus-iam.db` |
| 认证 / 令牌 | JWT Bearer | `Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.7、`Microsoft.IdentityModel.Tokens` 7.5.1、`System.IdentityModel.Tokens.Jwt` 7.5.1；固定 `HS256` |
| 后端测试 | xUnit | xUnit 2.9.3、`xunit.runner.visualstudio` 2.8.2、`Microsoft.NET.Test.Sdk` 17.11.1、`Microsoft.AspNetCore.Mvc.Testing` 8.0.7 |
| 前端（管理后台） | Vue 3 + TypeScript + Vben Admin v5 | `apps/iam-admin`、`apps/file-admin`；Vben v5.7.0 私有 vendor（ADR-0001）；Ant Design Vue |
| 前端（SSO 登录页） | Vue 3 + TypeScript + Vite | `apps/sso`；无 UI 组件库 |
| 前端工具链 | Node / pnpm | Node `^24.0.0`（验证版本 24.19.0）、pnpm 10.33.4（经 corepack 启用）、Vite |
| AI 服务 | Python + FastAPI | `fast-api/knowledgebase/`（建设中）：LLM、Embedding、向量检索 |
| 工作流工具 | Python 3 | `.claude/workflow/tools/test-evidence/`（runner / reducer / manifest） |

## 2. 安全与令牌原语

- **密码存储**：`pbkdf2-sha256`（PBKDF2-HMAC-SHA256，随机 16 字节盐、100,000 次迭代、32 字节哈希），格式 `pbkdf2-sha256$<iterations>$<base64-salt>$<base64-hash>`，恒定时间比较。
- **OAuth2/OIDC**：授权码 + `PKCE`（`code_challenge_method=S256`）+ 必填 `state` + 可选 `nonce`；授权码 60 秒有效、一次性原子消费；SSO 会话令牌与授权码均为 256-bit 随机值，数据库只存 SHA-256 哈希。
- **JWT**：access token 与 id_token 固定 `HS256`（HMAC-SHA256）；access token header `typ=at+jwt`、`token_use=access`；id_token header `typ=JWT`、`token_use=id`；签名密钥来自 `Iam:Jwt:SigningKey`（至少 32 字节），仅后端持有。
- **即时撤销**：用户 `TokenVersion` 在禁用/重置密码时递增；登出将 access token 的 `jti` 哈希写入 `iam_revoked_tokens`；仅撤销当前应用令牌（无 SLO）。
- **SSO 会话 Cookie**：`nexus_iam_session`，`HttpOnly; SameSite=Lax; Path=/`，`Secure` 可配置（开发默认关闭），绝对有效期 480 分钟。
- **Web Crypto**：前端 `apps/iam-admin` 与 `apps/file-admin` 使用 `crypto.getRandomValues` 与 `crypto.subtle.digest('SHA-256')` 生成 `state`、`nonce`、PKCE `code_verifier` / `code_challenge`（要求 localhost 或 HTTPS 安全上下文）。

## 3. 端口、代理与运行关系

| 服务 | 地址 / 端口 | 说明 |
| --- | --- | --- |
| IAM 后端 | `http://localhost:5000` | `ASPNETCORE_URLS` 或 `Urls` 可覆盖 |
| `apps/iam-admin` | `5666` | 开发端口，`strictPort: true` |
| `apps/file-admin` | `5667` | 开发端口，`strictPort: true` |
| `apps/sso` | `5668` | 开发端口，`strictPort: true` |
| SQLite | `data/nexus-iam.db` | 相对宿主内容根，启动自动迁移与种子 |

- 前端 Vite 将 `/api` 代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，非 `VITE_` 变量，不进入前端产物），保留 `/api` 前缀不重写。
- 启动顺序：先启动 IAM 后端，再启动三个前端。

## 4. 命令

```bash
# 后端（仓库根目录）
dotnet build aspnet-core/Nexus.Iam.sln
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj
dotnet run --project aspnet-core/services/Nexus.Iam.HttpApi.Host

# 前端（在各应用根目录执行）
cd apps/iam-admin && corepack pnpm install && corepack pnpm typecheck && corepack pnpm build
```

- 前端无单元测试框架/E2E；验证方式为后端 Unit Test / Integration Test、前端 Static Analysis（文档/残留静态检查）与 Build Verification（`corepack pnpm typecheck`、`corepack pnpm build`、`dotnet build`）。

## 5. 配置与开发默认值

- 后端配置：`appsettings.json` + `appsettings.Development.json` + 环境变量（`Iam__Jwt__SigningKey`、`Iam__Seed__InitialUser__Password`、`ASPNETCORE_URLS` 等）。
- **仅开发环境默认值**：`appsettings.Development.json` 提供初始用户 `admin / Admin@123456` 与开发用 HS256 签名密钥，文件内明确标注仅开发使用；生产环境必须通过环境变量覆盖，非 Development 环境使用开发默认密钥或密钥不足 32 字节时启动失败。
- 前端公开配置（`VITE_IAM_ISSUER`、`VITE_IAM_CLIENT_ID`、`VITE_IAM_REDIRECT_URI`、`VITE_SSO_LOGIN_URL`）不含任何密钥或 client secret。

## 6. 明确不引入

- 不实现角色/权限模型（RBAC）、刷新令牌（refresh token）、跨应用单点登出广播（SLO）、发现文档（Discovery / `/.well-known` / JWKS）、同意页（consent）、动态客户端注册。
- 不引入 Redis/缓存、消息队列（RabbitMQ 暂未使用）、后台任务、CORS 中间件；不新增前端测试框架；不改写 `vendor/vben`。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [系统架构概览](overview.md) | 组件与运行关系 |
| [模块边界](module-boundaries.md) | 依赖方向与约束 |
| [IAM 模块设计](../modules/iam/design.md) | IAM 工程、配置与流程 |
| [前端模块设计](../modules/frontend/design.md) | 前端技术栈与认证接入 |
| [后端 README](../../aspnet-core/README.md) | 后端运行与配置说明 |
| [ADR-0001](decisions/0001-per-app-vben-vendoring.md) | 前端 vendor 决策 |
| [ADR-0002](decisions/0002-iam-oauth-pkce-jwt-tokens.md) | IAM 认证与令牌决策 |
| [测试策略](../development/testing-strategy.md) | 四类测试与证据规则 |
