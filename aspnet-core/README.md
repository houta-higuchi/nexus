# aspnet-core 后端（.NET / ABP）

`aspnet-core/` 是 Nexus 的 .NET 后端目录，当前包含 IAM 模块与宿主工程（`Nexus.Iam.sln`）。`framework/`、`gateways/` 与 `modules/file/` 暂未创建工程。

## 1. 工程结构

```text
aspnet-core/
├── Nexus.Iam.sln                              # IAM 解决方案（含模块与测试工程）
├── modules/iam/
│   ├── src/
│   │   ├── Nexus.Iam.Domain/                  # 实体、领域常量、仓储接口
│   │   ├── Nexus.Iam.Application.Contracts/   # DTO、应用服务接口、配置选项
│   │   ├── Nexus.Iam.Application/             # 业务实现（OAuth、令牌、校验、种子）
│   │   ├── Nexus.Iam.EntityFrameworkCore/     # IamDbContext、仓储实现、Migrations/
│   │   └── Nexus.Iam.HttpApi/                 # 控制器、IamBearer 认证处理器、响应映射
│   └── test/
│       ├── Nexus.Iam.Tests/                   # Unit Test（xUnit）
│       └── Nexus.Iam.IntegrationTests/        # Integration Test（WebApplicationFactory + 临时 SQLite）
└── services/Nexus.Iam.HttpApi.Host/           # 宿主：Program.cs、appsettings.json、appsettings.Development.json
```

## 2. 环境要求

- .NET SDK 8.0（`net8.0`）；ABP 8.3.x、EF Core 8.0.8 与 SQLite provider、JwtBearer 8.0.7、xUnit 2.9.3 等依赖由 NuGet 还原。
- 与前端联调时另需 Node `^24` 与 pnpm `10.33.4`（见 [前端应用说明](../apps/README.md)）。

## 3. 构建、测试与启动

所有命令在仓库根目录执行：

```bash
# 构建解决方案
dotnet build aspnet-core/Nexus.Iam.sln

# 后端测试（Unit Test + Integration Test）
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj
# 或整体运行
dotnet test aspnet-core/Nexus.Iam.sln

# 启动宿主（默认监听 http://localhost:5000）
dotnet run --project aspnet-core/services/Nexus.Iam.HttpApi.Host
```

- 启动顺序：**先启动 IAM 后端（`http://localhost:5000`），再启动前端**（`apps/sso` 5668、`apps/iam-admin` 5666、`apps/file-admin` 5667）。
- 宿主启动时自动执行 EF Core 迁移（初始迁移 `20261215141134_InitialCreate`）与幂等种子，然后开始监听；监听地址可用 `ASPNETCORE_URLS` 或配置 `Urls` 覆盖。
- 配置校验失败时宿主启动失败（fail-fast）并输出非敏感错误；详见第 5 节。

## 4. 数据库（SQLite）

- 数据文件默认位于 `data/nexus-iam.db`（相对宿主内容根解析，目录不存在时自动创建，配置键 `Iam:Database:Path`）。
- 迁移签入 `modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/`；启动时 `Database.Migrate()` 自动应用。
- 种子（幂等）：初始用户来自 `Iam:Seed:InitialUser`（默认 `admin`，不存在时才创建）；默认应用来自 `Iam:Seed:DefaultApps`（`iam-admin` → `http://localhost:5666/`、`file-admin` → `http://localhost:5667/`，按 `Code` 去重）。重复启动不会产生重复数据，也不会重置已有用户密码或状态。
- **重置数据**：停止宿主，删除 `data/nexus-iam.db`，重新启动即可重新迁移并执行种子。

## 5. 配置项与开发默认值

配置来源：`appsettings.json` + `appsettings.Development.json` + 环境变量（.NET 约定 `Iam__Section__Key`，如 `Iam__Jwt__SigningKey`、`Iam__Seed__InitialUser__Password`）。

| 配置键 | 默认值 | 说明 |
| --- | --- | --- |
| `Urls` | `http://localhost:5000` | 监听地址（可由 `ASPNETCORE_URLS` 覆盖） |
| `Iam:Database:Path` | `data/nexus-iam.db` | SQLite 文件路径 |
| `Iam:Auth:SessionLifetimeMinutes` | `480` | SSO 会话有效期（分钟） |
| `Iam:Auth:AccessTokenLifetimeMinutes` | `60` | access token / id_token 有效期（分钟） |
| `Iam:Auth:AuthorizationCodeLifetimeSeconds` | `60` | 授权码有效期（秒） |
| `Iam:Auth:CookieName` | `nexus_iam_session` | SSO 会话 Cookie 名 |
| `Iam:Auth:CookieSecure` | `false` | Cookie `Secure` 属性，生产 HTTPS 应设为 `true` |
| `Iam:Jwt:SigningKey` | 仅开发默认值（见下） | HS256 签名密钥，UTF-8 至少 32 字节 |
| `Iam:Jwt:ClockSkewSeconds` | `0` | 时钟偏移容忍秒数 |
| `Iam:OAuth:Issuer` | `http://localhost:5000` | 令牌 `iss` 与 `returnTo` 校验基准 |
| `Iam:OAuth:SsoLoginUrl` | `http://localhost:5668/login` | 无会话时授权端点跳转的 SSO 登录页 |
| `Iam:OAuth:Clients` | `iam-admin`、`file-admin` | 已注册的公开客户端 |
| `Iam:OAuth:RedirectWhitelist` | `iam-admin` → `http://localhost:5666/`；`file-admin` → `http://localhost:5667/` | 回跳白名单（完整字符串精确匹配） |
| `Iam:Seed:InitialUser` | `admin` / 「平台管理员」/ 开发密码 | 初始用户种子 |
| `Iam:Seed:DefaultApps` | `iam-admin`、`file-admin` | 默认应用种子 |

**仅开发环境默认值**（位于 `appsettings.Development.json`，文件内明确标注仅开发使用）：

- 初始用户：用户名 `admin`，密码 `Admin@123456`（`admin / Admin@123456`）。
- JWT 签名密钥：开发默认 HS256 密钥（仅本地开发，禁止用于生产）。

`appsettings.json` 不包含初始用户密码与签名密钥。**生产环境必须通过环境变量覆盖** `Iam__Jwt__SigningKey`（至少 32 字节）与 `Iam__Seed__InitialUser__Password`；非 Development 环境继续使用开发默认签名密钥、密钥缺失或长度不足时宿主启动失败。

启动校验规则（`IamOptionsValidator`）：数据库路径非空；有效期为正；Cookie 名非空；`SigningKey` 非空且 ≥32 字节；`ClockSkewSeconds >= 0`；`ClientId` 非空且唯一；白名单键必须对应已注册客户端；白名单 URI 必须为绝对 http/https、无 userinfo、无 fragment、无重复。客户端注册与回跳白名单独立于应用管理清单（`iam_apps`）。

## 6. 接口概览

| 端点 | 说明 |
| --- | --- |
| `POST /api/auth/login` | 校验用户名、密码与 `returnTo`（必须是 Issuer 下的 `/api/oauth/authorize`），创建 SSO 会话 Cookie 并返回 `redirectUrl` |
| `GET /api/oauth/authorize` | OAuth2/OIDC 授权端点（授权码 + PKCE S256 + state + 可选 nonce）；无会话 302 到 SSO 登录页（`http://localhost:5668/login`） |
| `POST /api/oauth/token` | 授权码换取 HS256 JWT `access_token` 与 `id_token`（`application/x-www-form-urlencoded`，校验 PKCE `code_verifier`） |
| `GET /api/oauth/userinfo` | Bearer access token 获取 `{ sub, username, displayName, enabled }` |
| `POST /api/auth/logout` | 撤销当前 access token（`jti` 哈希）与当前 SSO 会话；不广播其他应用令牌（无 SLO） |
| `GET/POST /api/users`、`GET/PUT/DELETE /api/users/{id}`、`POST /api/users/{id}/password` | 用户管理（需 Bearer access token） |
| `GET/POST /api/apps`、`GET/PUT/DELETE /api/apps/{id}` | 应用管理（需 Bearer access token） |

- 令牌：access token 与 id_token 均为 `HS256` 签名 JWT；签名密钥 `Iam:Jwt:SigningKey` 仅存于后端配置，不入库、不进前端或日志。密码使用 `pbkdf2-sha256` 存储；用户 `TokenVersion` 在禁用/重置密码时递增使旧令牌立即失效。
- 统一响应包装 `{ code, message, data, errors? }`（成功 `code=0`；错误码 40001/40101/40401/40901/50001）；OAuth 端点使用 `{ error, error_description }`。
- 明确不提供：刷新令牌（refresh token / `refresh_token`）、跨应用单点登出广播（SLO）、发现文档（Discovery / JWKS）、同意页（consent）。

详细设计、数据模型与配置语义见 [IAM 模块设计](../docs/modules/iam/design.md)；完整契约见 [变更级 API 契约](../docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml) 与 [SSO 登录 API 契约](../docs/modules/frontend/features/sso-login/api-contract.yaml)。

## 7. 测试与验证

- Unit Test：`Nexus.Iam.Tests`（`pbkdf2-sha256`、PKCE/S256、JWT 签发与校验、输入校验、配置校验）。
- Integration Test：`Nexus.Iam.IntegrationTests`（WebApplicationFactory + 临时 SQLite，覆盖登录、SSO 会话、授权与令牌、撤销、用户/应用管理、种子幂等、启动配置）。
- 构建验证：`dotnet build aspnet-core/Nexus.Iam.sln`。
- 测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification；变更级测试命令与证据以 `docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md` 为准。

## 8. 不涉及范围

- 不实现角色/权限模型（任意已登录用户均可调用管理接口）、刷新令牌、SLO、发现文档、同意页、动态客户端注册。
- 不包含生产部署、HTTPS、网关、容器化或数据库迁移至其他数据库引擎。
- 不改写历史变更记录与已批准 ADR。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [仓库 README](../README.md) | 项目总览与快速开始 |
| [前端应用说明](../apps/README.md) | 三个前端应用的启动与配置 |
| [IAM 模块设计](../docs/modules/iam/design.md) | IAM 模块职责、数据模型与流程 |
| [系统架构概览](../docs/architecture/overview.md) | 组件与运行关系 |
| [模块边界](../docs/architecture/module-boundaries.md) | 依赖方向与约束 |
| [技术栈](../docs/architecture/technology-stack.md) | 技术选型与版本 |
| [SSO 登录设计](../docs/modules/frontend/features/sso-login/design.md) | 前端接入与令牌校验 |
| [ADR-0002](../docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md) | 认证与令牌架构决策 |
| [变更记录 ARCH-CHG-0009](../docs/architecture/changes/0009-iam-sso-login-and-management.md) | 需求、设计与实施记录 |
