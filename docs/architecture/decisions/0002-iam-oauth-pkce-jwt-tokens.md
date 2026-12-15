# ADR-0002：IAM 认证采用授权码 + PKCE + 服务端会话与 JWT/id_token

- 状态：已批准（随 ARCH-CHG-0009 Gate 4 重新评审，2026-12-15）
- 日期：2026-12-15
- 关联变更：ARCH-CHG-0009（`docs/architecture/changes/0009-iam-sso-login-and-management.md`）
- 关联 ADR：ADR-0001（`docs/architecture/decisions/0001-per-app-vben-vendoring.md`，继续遵循，不修改、不取代）
- 说明：本 ADR 为 Gate 4 人工裁决后的修订版本。此前未获批准的「不透明访问令牌」ADR 草案已按裁决删除，本文件取代其设计决策；文件路径同步变更为 `0002-iam-oauth-pkce-jwt-tokens.md`。

## 背景

ARCH-CHG-0009 需要在 `aspnet-core/` 下新建 .NET/ABP IAM 后端，用真实登录与 OAuth2/OIDC 授权码流程替代三个前端应用（`apps/sso`、`apps/iam-admin`、`apps/file-admin`）的开发期 mock SSO 闭环，并满足以下已批准约束：

- 持久化采用 EF Core + SQLite；不引入 SQLite 之外的数据库；
- OAuth2/OIDC 范围为授权码流程 + PKCE(S256) + state 防护 + 基本登出；不包含刷新令牌、跨应用单点登出广播（SLO）、发现文档、同意页；
- OAuth2/OIDC 客户端注册与 SSO 回跳白名单由后端配置文件/环境变量独立维护，与应用管理清单（`iam_apps`）完全解耦；
- 管理接口（用户/应用 CRUD）只要求已认证用户身份，未认证返回 401；本期不做角色/管理员权限模型；
- 三个前端为独立工程（ADR-0001），互不共享代码，只能通过公开 API 契约协作；
- 令牌与密钥不写入日志、不暴露在前端产物或 URL；access token 不通过 URL 查询参数传递；
- 禁用/删除/重置密码后既有令牌/会话在后续受保护请求中被拒绝，登出即时撤销当前令牌，过期/失效令牌返回 401，且令牌过期后可通过重新授权继续使用而不依赖刷新令牌；
- 不提供跨应用 SLO：登出只撤销当前应用令牌并删除 SSO 会话，其他应用已签发令牌在过期前不被广播撤销。

Gate 4 人工裁决已明确：**不采用不透明访问令牌，改为「JWT + id_token（标准 OIDC）」方向**——令牌端点同时返回 JWT access token 与 id_token（JWT），前端可从 id_token 获取用户身份；保留授权码 + PKCE(S256) + state + 服务端 SSO 会话；仍不引入刷新令牌、SLO、发现文档、同意页。同时 Gate 4 批准新增后端测试工程、接受前端真实浏览器 UI 验收缺口，并确认实现层既定细节（用户名不可修改、重置/禁用/删除撤销会话与令牌、默认 TTL、错误码等）。

需要沉淀一组可复用的 IAM 认证与令牌架构决策，明确 JWT 签名算法、密钥配置、claims、id_token 使用方式与无状态 JWT 的即时撤销机制，避免后续实现偏离已批准范围。

## 决策

### 1. 后端形态、技术栈与工程落点

在 `aspnet-core/` 下新建 `Nexus.Iam.sln`，按仓库布局放置：

- `aspnet-core/modules/iam/src/Nexus.Iam.Domain`
- `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts`
- `aspnet-core/modules/iam/src/Nexus.Iam.Application`
- `aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore`
- `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi`
- `aspnet-core/services/Nexus.Iam.HttpApi.Host`（宿主，开发端口默认 `http://localhost:5000`）
- 后端测试工程 `aspnet-core/modules/iam/test/Nexus.Iam.Tests` 与 `Nexus.Iam.IntegrationTests`（xUnit + `Microsoft.AspNetCore.Mvc.Testing`；Gate 4 已批准新增，标准 .NET 测试工程，不引入前端测试框架或范围外依赖）

技术栈固定为 .NET 8（`net8.0`）+ ABP 8.3.x（`Volo.Abp.Core`/`AspNetCore.Mvc`/`EntityFrameworkCore`/`Ddd.Application` 8.3.1，`Autofac` 8.3.0）+ EF Core 8.0.8 + `Microsoft.EntityFrameworkCore.Sqlite` 8.0.8；JWT 签发与校验使用本地缓存可用的 `Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.7、`Microsoft.IdentityModel.Tokens` 7.5.1、`System.IdentityModel.Tokens.Jwt` 7.5.1。不引入未在本地包缓存中可用的 `Volo.Abp.EntityFrameworkCore.Sqlite` 等额外包。

### 2. 公开 SPA 客户端：授权码 + PKCE(S256) + state + nonce

`iam-admin` 与 `file-admin` 均为无法保守秘密的公开 SPA 客户端：

- 使用 Authorization Code + PKCE（`code_challenge_method=S256`）+ 必填 `state`；前端不持有任何 client secret；
- 每个客户端在后端配置中登记固定 `client_id` 与精确匹配的 `redirect_uri`（开发默认 `http://localhost:5666/`、`http://localhost:5667/`），`redirect_uri` 不含 hash 与动态路径，仅在白名单中做完整字符串精确匹配；
- 深链回跳目标（如 `/workspace`）保存在应用自身 `sessionStorage`，回调成功后通过前端路由恢复，不参与 OAuth `redirect_uri` 与后端重定向决策；
- 授权请求支持可选 `nonce`（1～512 字符；前端每次授权生成随机值并校验 id_token 中原样回传），用于 id_token 重放防护；
- 授权码 60 秒（可配置）有效、一次性原子消费，绑定客户端、`redirect_uri`、用户、SSO 会话、`code_challenge`、scope 与 `nonce`；重放、过期、无效、跨客户端或 PKCE 校验失败均拒绝且不签发令牌；
- 授权/令牌/用户信息端点采用标准 OAuth 错误结构，`authorize` 对非法 client 或非法 `redirect_uri` 返回 400 JSON 且不跳转。

### 3. 服务端 SSO 会话

- SSO 登录成功后由 IAM 后端创建服务端会话记录（`iam_sessions`），浏览器仅持有随机不透明会话令牌的 `HttpOnly; SameSite=Lax; Path=/` Cookie（`Secure` 可配置，开发默认关闭），数据库只存令牌 SHA-256 哈希；
- 会话绝对有效期默认 480 分钟（可配置）；授权端点、令牌端点（授权码换取令牌）与登录均校验会话（存在、未撤销、未过期、用户存在且启用）；
- 会话 Cookie 仅用于 SSO 登录/授权流程与登录状态判断，不是 API 访问凭证；会话退出/失效后新的授权请求需要重新输入账号密码；
- SSO 会话记录**不**作为每次 access token 校验的强制条件（原因见下节与第 5 节：避免登出即跨应用广播撤销，保持本期无 SLO 语义）。

### 4. JWT access token 与 id_token

- 令牌端点（`POST /api/oauth/token`）在同一响应中返回 `access_token`（JWT access token）与 `id_token`（JWT），另含 `token_type: "Bearer"`、`expires_in`、`scope`；不返回刷新令牌。access token 与 id_token 均只通过响应体返回，不写入 URL、日志或前端产物；前端在回调 URL 中只处理 `code`/`state`，读取后立即清理地址栏。
- **签名算法**：`HS256`（HMAC-SHA256），固定算法，不允许 `none` 或其它算法；签发与后端校验使用同一对称签名密钥。选择 HS256 的原因是本平台只有 IAM 后端作为唯一令牌签发/校验方，不需要向第三方资源服务器分发公钥，也不引入发现文档/JWKS 端点（超出已批准范围）。
- **密钥配置**：`Iam:Jwt:SigningKey`（UTF-8 字符串，至少 32 字节），仅通过后端配置/环境变量提供（如 `Iam__Jwt__SigningKey`）；**不写入 SQLite 等任何数据库、不进入前端环境变量/前端构建产物、不写入日志或错误响应**。基础 `appsettings.json` 不包含密钥；`appsettings.Development.json` 可包含明确标注「仅开发使用」的开发默认密钥，非 Development 环境不得使用该开发默认值；缺失、长度不足或非开发环境仍使用开发默认值时启动失败（fail-fast）。`Iam:Jwt:ClockSkewSeconds` 默认 `0`（严格过期校验，可按配置调整）。本期不提供自动密钥轮换；更换签名密钥会使已签发令牌全部失效，需重启并重新登录（属可接受运维动作，后续如需要再单独设计）。
- **JWT Header/claims（最小必要，不含角色/权限）**：
  - Access token：header `alg=HS256`、`typ=at+jwt`；claims：`iss`（`Iam:OAuth:Issuer`）、`sub`（用户 Id）、`aud`（客户端 `client_id`）、`client_id`、`sid`（SSO 会话 Id，仅用于签发绑定与审计）、`jti`（每条令牌唯一随机标识）、`iat`、`nbf`、`exp`（默认 `now + AccessTokenLifetimeMinutes`，默认 60 分钟）、`scope`、`ver`（用户 `TokenVersion`）、`token_use: "access"`。
  - ID token：header `alg=HS256`、`typ=JWT`；claims：`iss`、`sub`（用户 Id）、`aud`（客户端 `client_id`）、`azp`（客户端 `client_id`）、`iat`、`exp`（默认与对应 access token 相同有效期，默认 60 分钟）、`auth_time`（SSO 会话创建时间 Unix 秒）、`nonce`（授权请求提供时原样回传）、`at_hash`（`access_token` 的 SHA-256 哈希左半部分 base64url）、`sid`、`preferred_username`（用户名）、`name`（显示名）、`token_use: "id"`；不含密码、密码哈希、角色/管理员字段或敏感配置。
- **后端校验（Access token，`IamBearer` / ASP.NET Core JwtBearer）**：
  1. 校验 JWT 签名、固定算法 `HS256`、header `typ=at+jwt`、`iss` 精确等于配置 Issuer、`aud` 属于已注册客户端且与 `client_id` 一致、`exp`/`nbf` 有效（按 `ClockSkewSeconds`，默认 0）、必需 claims（`sub`、`sid`、`jti`、`ver`、`token_use=access`）完整；
  2. 查询 `iam_users`：用户必须存在且 `Enabled=true`，且 `TokenVersion == ver`；
  3. 查询 `iam_revoked_tokens`（按 `Sid` 无关的 `JtiHash = SHA-256(jti)`）：若 `jti` 已被登出撤销则拒绝；
  4. 任一失败返回 401（`/api/users*`、`/api/apps*` 返回统一错误包装；`/api/oauth/userinfo` 返回 OAuth 错误与 `WWW-Authenticate: Bearer error="invalid_token"`）。不检查会话记录（不因会话删除而批量失效其他应用令牌）。
- **ID token 的验证与使用方式（前端）**：
  - 前端在回调 bootstrap 中通过同源 `fetch` 直接接收令牌端点响应（不经过 URL）；对 `id_token` 做 base64url 解码与 JSON 结构校验（不信任格式错误内容），校验 `iss` 等于 `VITE_IAM_ISSUER`、`aud` 等于 `VITE_IAM_CLIENT_ID`、`exp`/`iat` 有效、`token_use="id"`、`nonce` 与 `sessionStorage` 中本次授权生成的 nonce 完全一致，并可用 Web Crypto 校验 `at_hash` 与 `access_token` 匹配；从 `sub`、`preferred_username`、`name` 映射 Vben `UserInfo`（`userId`、`username`、`realName`，`roles: []`），用于界面用户身份显示与路由初始化；`id_token` 与 `access_token` 不在 URL 中出现，原始 `id_token` 原则上不持久化到 `localStorage`（解码后即丢弃即可，页面刷新时如本地已有 `access_token` 但缺少用户信息，可调用 `GET /api/oauth/userinfo` 重建用户信息）。
  - **签名验证限制（如实记录）**：签名密钥不进入前端，且本期不提供发现文档/JWKS 端点，因此前端不对 `id_token` 做密码学签名验证，仅依赖令牌端点同源 HTTPS/受信通道的响应完整性与上述 claims 校验；`id_token` 仅用于前端展示身份，**不作为任何 API 访问或授权依据**；所有受保护请求的身份与权限判定均由后端对 JWT access token 的签名与 DB 校验完成。前端不因 `id_token` 中的 claims 获得任何额外权限。
  - `GET /api/oauth/userinfo` 端点继续保留（满足 Spec 的用户信息端点要求）：携带有效 access token 时返回 `{sub, username, displayName, enabled}`；可由前端作为用户信息恢复/补充手段，也供联调与自动化验证使用。
- **无状态 JWT 的撤销机制（即时生效）**：
  - **登出（当前令牌即时失效 + 删除 SSO 会话，无 SLO）**：`POST /api/auth/logout` 若携带可验签的未过期 access token，则将其 `jti` 的 SHA-256 哈希写入 `iam_revoked_tokens`（含 `ExpiresAt`、`UserId`、`ClientId`、`RevokedAt`），并删除/撤销当前 SSO 会话、下发过期 Cookie。该 `jti` 后续校验立即返回 401；其他应用已签发的 access token 的 `jti` 不在撤销表且用户 `ver` 未变化，仍有效至 `exp`（不广播、无 SLO）；新授权因会话已删除需重新登录。登出幂等，无有效 Bearer 时仍删除会话并返回 200。
  - **禁用用户**：更新 `Enabled=false` 同时递增 `iam_users.TokenVersion`，并在事务内撤销该用户所有会话、删除未使用授权码；旧 access token 因用户禁用（且 `ver` 不匹配）立即 401；即使之后重新启用，旧 `ver` 仍不匹配，旧令牌保持无效；登录/授权/令牌端点拒绝禁用用户。
  - **删除用户**：删除 `iam_users` 行，外键级联删除会话、授权码与撤销记录；JWT 校验查询不到用户立即 401；登录失败；无部分写入。
  - **重置密码**：更新 `PasswordHash` 同时递增 `TokenVersion`，并撤销该用户会话与未使用授权码；旧 access token 因 `ver` 不匹配立即 401，旧会话失效，重置后需使用新密码重新登录；旧密码无法登录。
  - **过期 / 伪造 / 篡改 / 类型混淆**：`exp` 过期、签名错误、`alg` 非 `HS256`、`typ`/`token_use` 错误（如将 `id_token` 当作 Bearer）、`aud`/`iss` 不符、缺少必需 claims 均返回 401；错误响应不暴露具体密钥或内部栈。
  - **清理**：`iam_revoked_tokens` 按 `ExpiresAt` 建索引，在登出/令牌签发/启动等写路径机会性清理已过期撤销记录，不引入后台服务或缓存；`id_token` 不参与 API 鉴权，其失效由 `exp` 与前端登出/401 清理处理。
  - **为何不将 `sid` 会话校验用于 access token**：若每次 access token 请求都校验 `sid` 对应会话，则登出删除会话会同时使另一应用已签发令牌失效，形成事实上的跨应用 SLO，与已批准「无 SLO、登出只撤销当前令牌」语义冲突。因此会话有效性在授权/令牌签发时校验，access token 失效通过 `TokenVersion`/用户状态/`jti` 撤销表实现；`sid` 仅作签发关联与审计字段保留在 JWT 中。

### 5. OAuth 客户端与回跳白名单独立配置

- 客户端注册（`Iam:OAuth:Clients`）与回跳白名单（`Iam:OAuth:RedirectWhitelist`，按 `client_id` 映射精确 URI 列表）位于后端配置/环境变量，启动时校验（绝对 http/https、无 userinfo、无 fragment、不重复、不引用未注册客户端）；
- 授权端点只读取该配置进行校验，不读取 `iam_apps` 应用清单；应用管理 CRUD 不修改 OAuth 配置、授权关系或回跳白名单；
- 支持精确到路径的白名单字符串（不做前缀/通配匹配）。

### 6. 管理接口访问控制

- 用户与应用管理 API 只要求有效 JWT access token（Bearer，经 `IamBearer` 完成签名、claims 与 DB 撤销校验）；任何已登录用户均可访问并执行 CRUD；
- 用户模型不引入管理员标识、角色或权限字段；不实现 RBAC 与管理员角色区分；
- 用户信息端点与 OAuth 端点按 OAuth 规范处理匿名/令牌访问；管理接口未认证或令牌失效返回 401。

### 7. 前端接入方式

- 两个 admin 保持各自独立工程（ADR-0001），各自在应用代码内实现最小 OAuth 授权辅助（PKCE/state/nonce 生成、`sessionStorage` 暂存、回调换码、`id_token` claims 解析与用户身份映射、`returnTo` 恢复、登出与 401 重新授权）；不新增共享前端 workspace，不修改 `vendor/vben`；
- 开发期通过 Vite `/api` 代理指向 `http://localhost:5000`，`VITE_NITRO_MOCK=false`，不再启动或依赖 Vben Nitro mock；生产通过网关转发 `/api`；
- `apps/sso` 登录页调用 `POST /api/auth/login` 获取 `redirectUrl` 后整页跳转授权端点；登录失败显示通用可读错误；不再提供 mock 登录接口、写死账号或 mock 密钥。

## 备选方案

1. **不透明随机访问令牌 + 数据库哈希记录（此前 Gate 4 未获批准的方案）**：可天然即时撤销，但用户裁决明确选择 JWT + id_token；本 ADR 不再采用。`iam_access_tokens` 表不再保留，改为用户 `TokenVersion` 与 `iam_revoked_tokens` 撤销表。
2. **RS256/ES256 + 公钥/JWKS 分发**：更符合典型 OIDC 提供商对外场景，但需新增公钥分发/JWKS（乃至发现文档）与密钥格式管理，超出本期已批准范围；本平台只有单一 IAM 后端签发/校验且前端不验证签名，选择 HS256 更简单。若未来需要第三方资源服务器离线验签，应新建 ADR 引入非对称签名与公钥端点。
3. **每次请求校验 `sid` 会话**：撤销简单，但会导致登出使同一 SSO 会话下其他应用令牌一起失效（事实上的 SLO），与已批准「无 SLO」语义冲突；改用 `jti` 撤销表 + 用户 `TokenVersion` 组合。
4. **纯无状态 JWT（无任何数据库撤销查询）**：无法满足禁用/删除/重置密码/登出即时失效的已批准验收标准（AC-S6、AC-S26、AC-S27），故访问校验保留最小的用户状态/版本与撤销表查询。
5. **ASP.NET Identity / Cookie 仅认证管理后台**：不是已批准的 OAuth2/OIDC 授权码流程，且会自然引入角色/声明模型，超出本期无角色约束。
6. **在 OAuth `redirect_uri` 中直接携带 hash 深链**：需要为每个深链维护白名单或放宽匹配，扩大开放重定向面；选择固定根 `redirect_uri` + 前端 `sessionStorage` 保存 `returnTo`。
7. **在 SPA 内置 client secret 或引入刷新令牌**：公开 SPA 无法安全保存密钥；刷新令牌已由 Gate 1 明确不纳入本期；令牌过期后通过有效 SSO 会话重新授权获取新令牌。

## 后果

正面：

- 令牌端点同时返回 JWT access token 与 id_token，符合 Gate 4 选定的标准 OIDC 方向；前端可直接从 id_token 获取身份，无需额外往返；
- JWT 访问令牌可自包含声明、后端无状态验签，配合 `TokenVersion`、用户状态与 `jti` 撤销表实现禁用/删除/重置密码/登出即时生效；
- 登出不广播撤销其他应用令牌，保持无 SLO 语义；SSO 会话删除后新授权必须重新登录；
- 签名密钥仅存在于后端配置，不入库、不进前端；白名单与客户端配置与 `iam_apps` 解耦；前端无密钥、无 URL token；
- 后端分层清晰，可在新增 IAM 模块内独立构建与测试，其他模块仅依赖 HTTP 契约。

负面与约束：

- JWT 签名密钥为后端对称密钥（HS256），由单一 IAM 后端校验；密钥轮换无自动机制，更换密钥会使现有令牌失效需重新登录；
- 受保护请求每次需查询 SQLite 校验用户存在/启用/`TokenVersion` 与 `iam_revoked_tokens`（按 `JtiHash` 唯一索引）；不引入缓存/分布式组件，内部管理规模可接受，SQLite 单写者并发需事务与唯一约束保护；
- 前端无法校验 id_token 密码学签名（无签名密钥、无 JWKS/发现文档），仅做 claims/nonce/`at_hash` 等校验，身份来自受信令牌端点响应；id_token 只影响界面身份、不作为 API 授权依据，后端始终校验 access token 签名；这是本期范围下的已知限制，部署需保证 HTTPS；
- 无 `id_token` 签名验证/发现文档/JWKS，仅支持本平台预注册的两个 SPA 客户端，不属于通用 OIDC 提供商；
- `PKCE S256`、`at_hash` 计算依赖浏览器 Web Crypto（`crypto.subtle`），要求 `localhost` 或 HTTPS 等安全上下文；
- 无 SLO：登出只撤销当前应用令牌与 SSO 会话，另一个应用已签发访问令牌在过期前仍有效（新授权需重新登录）；这是已批准范围，不是缺陷；
- 无刷新令牌：访问令牌过期（默认 60 分钟）后需经由仍有效的 SSO 会话重新授权获取新令牌；会话过期（默认 480 分钟）后需重新输入凭据；
- 开发期 Cookie 依赖 `localhost` 跨端口共享，开发签名密钥仅用于本地开发；生产域名/HTTPS/网关/Cookie 与密钥注入配置不在本期范围，部署时需配套设置 `CookieSecure=true`、HTTPS 与安全的 `Iam__Jwt__SigningKey`。

## 约束

- 遵循 ADR-0001：不修改 `vendor/vben`，三个前端各自独立安装/构建，命令以各 app 根目录为 CWD；
- 不新增仓库顶层目录，后端工程仅位于 `aspnet-core/modules/iam`、`aspnet-core/services`（及 `aspnet-core/Nexus.Iam.sln`）；新增测试工程 `Nexus.Iam.Tests`、`Nexus.Iam.IntegrationTests` 已获 Gate 4 批准；
- 不引入 SQLite 之外的数据库、外部 IdP、刷新令牌、SLO、发现文档/同意页、前端测试框架或其它范围外依赖；
- 签名密钥不得入库、不得进入前端、不得写入日志/响应；开发默认密钥只可存在于本地开发配置并明确标注；不提交明文生产密钥；
- 本 ADR 已随 ARCH-CHG-0009 Gate 4 重新评审（2026-12-15）人工批准生效；后续若改变签名算法（如改用 RS256/JWKS）、引入密钥轮换、刷新令牌、SLO 或共享前端认证库，必须新建 ADR 或修订并重新走变更流程。
