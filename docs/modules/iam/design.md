# IAM 模块设计

- 模块：IAM（身份与访问管理）
- 状态：当前有效（随 `ARCH-CHG-0009` 实施同步）
- 关联变更：`docs/architecture/changes/0009-iam-sso-login-and-management.md`
- 关联 ADR：ADR-0002 `docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`

## 1. 模块职责与边界

IAM 模块为 Nexus 提供统一身份认证与管理能力：

- **认证中心（SSO）**：基于 OAuth2/OIDC 授权码流程 + PKCE（S256）+ 服务端 SSO 会话，为 `apps/iam-admin`、`apps/file-admin` 等接入应用颁发令牌。
- **用户管理**：用户账号的创建、查询、编辑（显示名/启用状态）、重置密码与删除；禁用、删除或重置密码后已有会话与令牌立即失效（无角色/权限模型，本期不实现角色与管理员权限）。
- **应用管理**：维护平台接入应用清单（名称、编码、地址、描述）的增删查改；应用清单只作台账，**不**参与 OAuth 客户端注册、回跳白名单或登录授权判断。
- **不负责**：业务数据存储、前端页面渲染、角色权限（RBAC）、刷新令牌、跨应用单点登出广播（SLO）、发现文档（Discovery）、同意页（consent）。

模块间边界与依赖约束见 [模块边界](../../architecture/module-boundaries.md)；前端接入细节见 [前端模块设计](../frontend/design.md) 与 [SSO 登录设计](../frontend/features/sso-login/design.md)。

## 2. 后端工程、分层与启动

IAM 后端位于 `aspnet-core/`，使用 .NET 8（`net8.0`）+ ABP 8.3.x + EF Core 8.0.8 + SQLite，解决方案 `aspnet-core/Nexus.Iam.sln`：

```text
aspnet-core/
├── Nexus.Iam.sln
├── modules/iam/
│   ├── src/
│   │   ├── Nexus.Iam.Domain/                  # 实体、领域常量、仓储接口
│   │   ├── Nexus.Iam.Application.Contracts/   # DTO、应用服务接口、配置选项
│   │   ├── Nexus.Iam.Application/             # 业务实现、密码哈希、JWT、PKCE、校验器、种子
│   │   ├── Nexus.Iam.EntityFrameworkCore/     # IamDbContext、实体配置、仓储实现、Migrations/
│   │   └── Nexus.Iam.HttpApi/                 # 控制器、IamBearer 认证处理器、统一响应/错误映射
│   └── test/
│       ├── Nexus.Iam.Tests/                   # Unit Test（xUnit）
│       └── Nexus.Iam.IntegrationTests/        # Integration Test（WebApplicationFactory + 临时 SQLite）
└── services/Nexus.Iam.HttpApi.Host/           # 宿主：组合根、配置绑定与校验、迁移 + 种子、中间件
```

- 分层依赖方向：Domain（无依赖）← Application.Contracts ← Application ← HttpApi ← Host；`EntityFrameworkCore` 实现 Domain 仓储接口，不把 `DbContext` 泄漏到上层；控制器只暴露公开 HTTP 契约。
- 宿主 `Nexus.Iam.HttpApi.Host` 使用 Autofac，绑定 `Iam` 配置节并执行启动校验（失败即启动失败）；启动时依次执行 `Database.Migrate()` 与幂等种子 `IamDataSeeder.SeedAsync()`。
- 默认监听 `http://localhost:5000`（可由 `ASPNETCORE_URLS` 或配置 `Urls` 覆盖）；使用 `UseRouting` / `UseAuthentication` / `UseAuthorization` / `MapControllers` 管道。
- 不启用 CORS（开发经前端 Vite `/api` 代理同源访问，生产由网关同源转发）；不引入缓存、消息队列或后台任务。
- 统一响应包装 `{ code, message, data, errors? }`（成功 `code: 0`；错误码 40001/40101/40401/40901/50001）；OAuth 端点使用标准 `{ error, error_description }` 结构。

## 3. 数据模型、迁移与初始化

SQLite 数据文件路径来自 `Iam:Database:Path`，默认 `data/nexus-iam.db`（相对 Host 内容根解析，目录不存在时自动创建；测试使用临时绝对路径）。

| 表 | 关键字段 | 说明 |
| --- | --- | --- |
| `iam_users` | `Id`、`Username`（唯一）、`DisplayName`、`PasswordHash`、`Enabled`、`TokenVersion`、`CreatedAt`、`UpdatedAt` | 用户名创建后不可修改；`PasswordHash` 不进入任何响应；`TokenVersion` 默认 0，禁用/重置密码时递增使旧 JWT 失效 |
| `iam_apps` | `Id`、`Name`、`Code`（唯一）、`Url`、`Description`（可空）、`CreatedAt`、`UpdatedAt` | 仅平台接入应用台账，不被 OAuth 客户端注册或回跳白名单读取 |
| `iam_sessions` | `Id`、`UserId`（外键，级联删除）、`TokenHash`（唯一）、`ExpiresAt`、`RevokedAt`（可空）、`CreatedAt` | SSO 会话；只存会话令牌 SHA-256 哈希；绝对有效期默认 480 分钟 |
| `iam_authorization_codes` | `Id`、`CodeHash`（唯一）、`ClientId`、`UserId`、`SessionId`、`RedirectUri`、`CodeChallenge`、`CodeChallengeMethod`（`S256`）、`Scope`、`Nonce`（可空）、`ExpiresAt`、`ConsumedAt`（可空）、`CreatedAt` | 授权码只存哈希；默认 60 秒有效、一次性；`Nonce` 原样回传 id_token |
| `iam_revoked_tokens` | `Id`、`JtiHash`（唯一）、`UserId`、`ClientId`、`ExpiresAt`、`RevokedAt`、`CreatedAt` | 登出时写入当前 access token 的 `jti` 哈希，立即撤销该令牌（不存 JWT 原文） |

- 密码存储：`pbkdf2-sha256`（PBKDF2-HMAC-SHA256，随机 16 字节盐、100,000 次迭代、32 字节哈希，格式 `pbkdf2-sha256$<iterations>$<base64-salt>$<base64-hash>`），校验使用恒定时间比较；密码策略 8～128 位且至少包含一个字母和一个数字。
- 迁移：EF Core 迁移签入 `Nexus.Iam.EntityFrameworkCore/Migrations/`（初始迁移 `20261215141134_InitialCreate`）；宿主启动时自动迁移。
- 幂等种子：`Iam:Seed:InitialUser`（默认用户 `admin`，显示名「平台管理员」）仅在用户名非空且不存在时创建，已存在不重置；`Iam:Seed:DefaultApps`（默认两条）仅当 `Code` 不存在时插入。默认应用为 `iam-admin`（`http://localhost:5666/`）与 `file-admin`（`http://localhost:5667/`）。
- 重置数据：停止后端后删除 `data/nexus-iam.db` 并重启，将重新迁移并执行种子（重启不会破坏已有数据）。

## 4. 认证与 OAuth2/OIDC 流程

| 端点 | 认证 | 关键行为 |
| --- | --- | --- |
| `POST /api/auth/login` | 匿名 | 校验 `username` / `password` / `returnTo`；`returnTo` 必须为 `Iam:OAuth:Issuer` 下的 `/api/oauth/authorize` 绝对 URL。成功后创建随机 256-bit SSO 会话（只存哈希），设置 `HttpOnly; SameSite=Lax; Path=/` Cookie（默认名 `nexus_iam_session`，`Secure` 由 `Iam:Auth:CookieSecure` 控制，开发默认关闭），返回 `{ code: 0, data: { redirectUrl: returnTo } }`；凭据错误统一返回 401「用户名或密码错误」且不建会话 |
| `GET /api/oauth/authorize` | SSO 会话 Cookie（无会话则 302 登录页） | 校验 `response_type=code`、`client_id`、精确白名单 `redirect_uri`、必填 `state`、`code_challenge`、`code_challenge_method=S256`、可选 `nonce`、`scope`；参数非法返回 400 JSON OAuth 错误且不跳转。无有效会话时 302 到 `Iam:OAuth:SsoLoginUrl`（默认 `http://localhost:5668/login`）并携带 `return_to=<原始 authorize URL>`；有有效会话则签发一次性随机 256-bit 授权码（存哈希）并 302 到 `redirect_uri?code=...&state=...` |
| `POST /api/oauth/token` | 匿名（公开客户端，无 client secret） | `application/x-www-form-urlencoded`：`grant_type=authorization_code`、`code`、`redirect_uri`、`client_id`、`code_verifier`。校验授权码存在/未消费/未过期/绑定关系、SSO 会话有效、用户启用、PKCE `S256(verifier) == challenge`；成功原子消费授权码（`ConsumedAt IS NULL` 条件更新）并返回 `{ access_token, id_token, token_type: "Bearer", expires_in, scope }`；校验失败返回 400 `invalid_grant`；`refresh_token` 等其他 `grant_type` 返回 400 `unsupported_grant_type` |
| `GET /api/oauth/userinfo` | Bearer JWT access token | 校验 HS256 签名、`typ=at+jwt`、`iss`/`aud`/`exp`/`nbf`、必需 claims 与 `token_use=access`，并校验用户存在且启用、`TokenVersion == ver`、`jti` 未被撤销；返回 `{ sub, username, displayName, enabled }`；无效/过期/撤销/类型不符返回 401 `invalid_token` |
| `POST /api/auth/logout` | 可选 Bearer + Cookie | 幂等：携带有效 access token 时将其 `jti` 哈希写入 `iam_revoked_tokens`（该令牌立即失效）；携带会话 Cookie 时撤销当前会话并下发过期 Cookie；不广播撤销其他应用令牌（无 SLO）；无凭证也返回 200 成功包装 |

- **令牌**：access token 与 id_token 均为 `HS256`（HMAC-SHA256）签名 JWT，签名密钥来自 `Iam:Jwt:SigningKey`（UTF-8 至少 32 字节，环境变量 `Iam__Jwt__SigningKey`），仅由 IAM 后端持有，不写入数据库、不进入前端环境变量或构建产物、不写入日志。`Iam:Jwt:ClockSkewSeconds` 默认 0。
  - access token：header `alg=HS256`、`typ=at+jwt`；claims 含 `iss`、`sub`、`aud`、`client_id`、`sid`、`jti`、`iat`、`nbf`、`exp`、`scope`、`ver`（`TokenVersion`）、`token_use="access"`；默认有效期 60 分钟（`Iam:Auth:AccessTokenLifetimeMinutes`）。
  - id_token：header `alg=HS256`、`typ=JWT`；claims 含 `iss`、`sub`、`aud`、`azp`、`iat`、`exp`、`auth_time`、`nonce`（请求提供时）、`at_hash`（access token 的 SHA-256 左 128 位 base64url）、`sid`、`preferred_username`、`name`、`token_use="id"`。
- **即时撤销**：登出写 `iam_revoked_tokens` 并撤销当前会话（只影响当前应用令牌，无 SLO）；禁用/重置密码递增 `TokenVersion` 并撤销会话与未使用授权码（重新启用不恢复旧令牌）；删除用户后其令牌立即 401。
- **SSO 会话**：绝对有效期默认 480 分钟（`Iam:Auth:SessionLifetimeMinutes`），不滑动续期；开发环境三个前端与后端同用 `localhost`，Cookie 跨端口共享，因此登录 SSO 后打开两个后台无需重复输入密码。
- **前端 id_token 限制**：前端无签名密钥、无发现文档/JWKS，仅解码校验结构、`iss`/`aud`/`exp`/`token_use`/`nonce`/`at_hash`；id_token 仅用于界面身份展示，API 访问始终以后端校验的 access token 为准。
- **明确不提供**：刷新令牌（refresh token）、跨应用单点登出广播（SLO）、发现文档（Discovery / `/.well-known` 与 JWKS）、同意页（consent）、动态客户端注册。对应请求按契约返回错误或 404。
- 缓存控制：含令牌/授权码/密码的响应与授权端点响应设置 `Cache-Control: no-store`（令牌端点另设 `Pragma: no-cache`）；服务端日志不输出密码、哈希、Cookie、令牌、授权码与签名密钥。

## 5. 管理接口

- **用户管理**：`GET /api/users`（分页 `page` / `pageSize`，可选 `keyword`）、`POST /api/users`、`GET /api/users/{id}`、`PUT /api/users/{id}`（`displayName`、`enabled`）、`POST /api/users/{id}/password`（`newPassword`）、`DELETE /api/users/{id}`。
- **应用管理**：`GET /api/apps`（分页 + 可选 `keyword`）、`POST /api/apps`、`GET /api/apps/{id}`、`PUT /api/apps/{id}`、`DELETE /api/apps/{id}`。
- 访问控制：`/api/users*` 与 `/api/apps*` 均要求有效 Bearer access token（scheme `IamBearer`），未带/无效/过期/撤销或用户被禁用/删除返回 401；任意已登录用户均可调用，不返回 403 角色拒绝（本期无角色/权限模型）。
- 列表响应 `data: { items, total, page, pageSize }`，按 `createdAt desc, id asc` 排序；数据校验失败返回 400 与字段级 `errors`，唯一冲突返回 409，不存在返回 404。
- 完整请求/响应/错误契约以 `docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml` 为准；前端可见摘要见 [SSO 登录 API 契约](../frontend/features/sso-login/api-contract.yaml)。

## 6. 配置项与开发默认值

配置来源：`appsettings.json` + `appsettings.Development.json` + 环境变量（.NET 约定 `Iam__Section__Key`，如 `Iam__Jwt__SigningKey`、`Iam__Seed__InitialUser__Password`、`ASPNETCORE_URLS`）。

| 配置键 | 默认值 | 说明 |
| --- | --- | --- |
| `Urls` | `http://localhost:5000` | 监听地址，可被 `ASPNETCORE_URLS` 覆盖 |
| `Iam:Database:Path` | `data/nexus-iam.db` | SQLite 文件路径（相对 Host 内容根） |
| `Iam:Auth:SessionLifetimeMinutes` | `480` | SSO 会话有效期 |
| `Iam:Auth:AccessTokenLifetimeMinutes` | `60` | access token / id_token 有效期 |
| `Iam:Auth:AuthorizationCodeLifetimeSeconds` | `60` | 授权码有效期 |
| `Iam:Auth:CookieName` | `nexus_iam_session` | SSO 会话 Cookie 名 |
| `Iam:Auth:CookieSecure` | `false` | Cookie `Secure` 属性（生产 HTTPS 应设为 true） |
| `Iam:Jwt:SigningKey` | 仅 `appsettings.Development.json` 提供开发默认值 | HS256 签名密钥，至少 32 字节；生产必须由环境变量提供 |
| `Iam:Jwt:ClockSkewSeconds` | `0` | 时钟偏移容忍秒数，默认严格过期 |
| `Iam:OAuth:Issuer` | `http://localhost:5000` | 令牌 `iss` 与 `returnTo` 校验基准 |
| `Iam:OAuth:SsoLoginUrl` | `http://localhost:5668/login` | 授权端点无会话时跳转的 SSO 登录页 |
| `Iam:OAuth:Clients` | `iam-admin`、`file-admin` | 已注册公开客户端（`ClientId`、`Name`） |
| `Iam:OAuth:RedirectWhitelist` | `iam-admin` → `http://localhost:5666/`；`file-admin` → `http://localhost:5667/` | 回跳地址完整字符串精确匹配白名单 |
| `Iam:Seed:InitialUser` | `admin` / 「平台管理员」/ 开发密码见下 | 初始用户种子（`Username`、`DisplayName`、`Password`、`Enabled`） |
| `Iam:Seed:DefaultApps` | `iam-admin`、`file-admin` | 默认应用种子（`Name`、`Code`、`Url`、`Description`） |

- **仅开发环境默认值**：`appsettings.Development.json` 包含 `Iam:Seed:InitialUser:Password`（`admin / Admin@123456`）与 `Iam:Jwt:SigningKey` 开发默认密钥，文件内明确标注**仅开发**使用；基础 `appsettings.json` 不包含密码与签名密钥。生产环境必须通过环境变量覆盖签名密钥与初始用户密码，禁止使用仓库内开发默认值。
- **启动校验（fail-fast）**：`IamOptionsValidator` 校验数据库路径非空、有效期为正、Cookie 名非空、`SigningKey` 非空且 UTF-8 ≥32 字节、非 Development 环境不得使用开发默认密钥、`ClockSkewSeconds >= 0`、`ClientId` 唯一、白名单键对应已注册客户端、白名单 URI 为绝对 http/https 无 userinfo 无 fragment 且无重复；无效配置启动失败并输出非敏感错误。
- 客户端注册与回跳白名单完全独立于 `iam_apps` 应用清单，只由授权端点读取。

## 7. 运行、迁移、种子与测试

```bash
# 构建与测试（仓库根目录）
dotnet build aspnet-core/Nexus.Iam.sln
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj
# 或整体运行：dotnet test aspnet-core/Nexus.Iam.sln

# 启动 IAM 后端（默认 http://localhost:5000）
dotnet run --project aspnet-core/services/Nexus.Iam.HttpApi.Host
```

- 首次启动自动执行迁移与种子（`data/nexus-iam.db` 自动创建）。
- 测试工程：`Nexus.Iam.Tests`（Unit Test：密码哈希、PKCE、JWT、校验器、配置校验）与 `Nexus.Iam.IntegrationTests`（Integration Test：WebApplicationFactory + 临时 SQLite，覆盖登录、授权、令牌、撤销、用户/应用管理、种子幂等、启动配置）。
- 宿主与运行细节见 `aspnet-core/README.md`。

## 8. 与前端解耦及不涉及范围

- 三个前端（`apps/sso` 5668、`apps/iam-admin` 5666、`apps/file-admin` 5667）各自独立，不共享代码；只通过公开 HTTP API 契约与浏览器跳转协作。开发环境各前端 Vite 将 `/api` 代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，保留 `/api` 前缀不重写）。
- 本期**不涉及**：角色/权限模型（RBAC）、管理员权限区分、刷新令牌、跨应用单点登出广播（SLO）、发现文档（Discovery）、同意页（consent）、动态客户端注册、用户注册/找回密码/MFA、多租户、生产部署与 HTTPS 加固、前端单元测试框架。
- 历史变更记录与已批准 ADR 保持不改写；本模块当前状态以本文档与已批准变更 `ARCH-CHG-0009` 为准。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [变更记录 ARCH-CHG-0009](../../architecture/changes/0009-iam-sso-login-and-management.md) | 需求、设计与实施记录 |
| [API 契约（变更级）](../../architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml) | OpenAPI 3.0.3 完整契约 |
| [系统架构概览](../../architecture/overview.md) | 组件、运行关系与认证链路 |
| [模块边界](../../architecture/module-boundaries.md) | 模块职责与依赖约束 |
| [技术栈](../../architecture/technology-stack.md) | 技术选型与版本 |
| [前端模块设计](../frontend/design.md) | 三个前端应用与认证接入 |
| [SSO 登录设计](../frontend/features/sso-login/design.md) | 前端授权码 + PKCE 流程 |
| [SSO 登录 API 契约](../frontend/features/sso-login/api-contract.yaml) | 前端使用的接口摘要 |
| [SSO 登录测试计划](../frontend/features/sso-login/test-plan.md) | 自动化测试与验收边界 |
| [ADR-0002](../../architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md) | IAM 认证与令牌架构决策 |
| [aspnet-core README](../../../aspnet-core/README.md) | 后端构建、启动与配置说明 |
