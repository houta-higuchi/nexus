# IAM 真实登录与用户/应用管理 · 测试计划

- 变更编号：ARCH-CHG-0009
- 变更名称：IAM 真实登录与用户/应用管理（SSO OIDC 授权码）
- 文档状态：已批准（随技术设计 Gate 4 重新评审，2026-12-15）
- 关联设计：`docs/architecture/changes/0009-iam-sso-login-and-management.md` §6
- 关联 API 契约：`docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`
- 关联 Spec：`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（AC-S1～AC-S29）
- 关联功能拆分：`docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（FS-1～FS-12）
- 关联 ADR：`docs/architecture/decisions/0001-per-app-vben-vendoring.md`、`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`

> Gate 4 人工裁决（2026-12-15）：采用 JWT access token + id_token（HS256），保留授权码 + PKCE(S256) + state + 服务端 SSO 会话；不提供刷新令牌、SLO、发现文档、同意页。批准新增 `Nexus.Iam.Tests`、`Nexus.Iam.IntegrationTests`；接受前端真实浏览器 UI 验收缺口（测试用例阶段如实处理）。本测试计划据此同步 JWT/id_token 与撤销验证项。Gate 4 重新评审（2026-12-15）已批准技术设计、本测试计划与 ADR-0002（JWT + id_token 方案）。

> 本文件是本次变更的**长期测试策略**，按 Unit Test / Integration Test / Static Analysis / Build Verification 四类组织覆盖范围、命令、回归项与已知缺口。它不包含具体测试用例、测试实现或手工测试步骤；本次变更的具体可执行用例、测试实现映射与执行 profile 由后续 `test-case-design-agent` 在 Gate 5 产出，测试代码由 `test-case-impl-agent` 编写。测试类型仅限上述四类，不新增手工测试、浏览器 E2E 或其他测试框架。

## 1. 测试范围

- **IAM 后端（新建 .NET/ABP + EF Core + SQLite）**
  - 工程构建、启动、SQLite 迁移/初始化、重启持久化与幂等种子（FS-1、FS-8）；
  - 用户管理 CRUD、分页/检索、密码策略与哈希、禁用/删除失效语义（FS-2）；
  - 真实登录、SSO 会话、通用登录失败错误（FS-3）；
  - OAuth2/OIDC 客户端注册与回跳白名单独立配置及校验（FS-4）；
  - 授权码 + PKCE(S256) + state/nonce 流程、令牌端点（返回 HS256 签名的 JWT access token 与 id_token）、用户信息端点、基本登出（FS-5）；
  - JWT 校验（签名/算法/iss/aud/typ/token_use/exp 与必需 claims）、id_token claims/nonce/at_hash 验证、撤销机制（用户 `TokenVersion`、用户启用状态/存在性、`iam_revoked_tokens` jti 撤销表）、无 SLO 语义（FS-5、FS-11）；
  - 管理接口已认证访问控制、无角色/无管理员字段（FS-6）；
  - 应用清单 CRUD 与 OAuth 配置/登录授权解耦（FS-7）；
  - 初始用户与默认应用 `iam-admin`、`file-admin`（FS-8）。
- **前端三应用（`apps/sso`、`apps/iam-admin`、`apps/file-admin`）**
  - 真实认证接入、移除 mock 认证依赖、保留深链/端口/命令（FS-9）；
  - `iam-admin` 用户管理与应用管理页面、路由、API 调用与错误展示（FS-10）；
  - 登出与 401/令牌失效重新认证（FS-11）；
  - `file-admin` 既有功能与路由行为回归（FS-9、FS-11）。
- **配置、文档与约束（FS-12）**
  - 配置键（含 `Iam:Jwt:SigningKey`/`ClockSkewSeconds`）、开发默认值、无明文生产密钥、签名密钥不入库/不进前端/不进日志；
  - 受影响当前有效文档同步（AC-S29）；历史记录与 ADR-0001 未被改写；
  - 模块边界、`vendor/vben` 原样、不新增仓库顶层目录。

## 2. 基础设施现状与限制（设计时点核实）

| 设施 | 现状（2026-12-15 核实） | 可用命令 / 结论 |
| --- | --- | --- |
| Node / pnpm | Node v24.19.0、corepack pnpm 10.33.4 可用；三应用各自 `package.json` 均含 `typecheck` 与 `build` 脚本 | 以各 app 根目录为 CWD：`corepack pnpm typecheck`、`corepack pnpm build`（现有、可运行） |
| 前端单元测试 | 三应用均无单元测试框架、无测试脚本；仓库范围不引入前端测试框架/E2E | 不提供前端 Unit/E2E；仅 Static Analysis + Build Verification 覆盖前端静态/构建面 |
| .NET SDK / 运行时 | `dotnet` 可用；已安装 .NET SDK 8.0.101、8.0.303；Microsoft.NETCore.App / Microsoft.AspNetCore.App 8.0.x 运行时可用 | 可用于新建后端工程构建/运行 |
| .NET 工程 | 当前 `aspnet-core/` 仅空 `AGENTS.md`，无 `.sln`/`.csproj`，无既有构建或测试命令 | `dotnet build` / `dotnet test` 当前**无法执行**；实施创建 `aspnet-core/Nexus.Iam.sln` 及工程后可用（计划命令见 §3～§6） |
| NuGet 本地缓存 | 已缓存 `Volo.Abp.Core`/`AspNetCore.Mvc`/`EntityFrameworkCore`/`Ddd.Application` 8.3.0/8.3.1、`Volo.Abp.Autofac` 8.3.0、`Microsoft.EntityFrameworkCore.Sqlite` 8.0.8、`Microsoft.EntityFrameworkCore.Design` 8.0.8、`Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.7、`Microsoft.IdentityModel.Tokens` 7.5.1、`System.IdentityModel.Tokens.Jwt` 7.5.1、`xunit` 2.9.3、`xunit.runner.visualstudio` 2.8.2、`Microsoft.NET.Test.Sdk` 17.11.1、`Microsoft.AspNetCore.Mvc.Testing` 8.0.7 等 | 后端测试工程采用 xUnit + `Microsoft.AspNetCore.Mvc.Testing`；JWT 签发/校验使用缓存中的 JwtBearer 8.0.7 与 Microsoft.IdentityModel 7.5.1；不引入前端测试框架；未使用缓存中不存在的 `Volo.Abp.EntityFrameworkCore.Sqlite` |
| 浏览器 / UI 验收 | 无浏览器自动化/E2E 设施；本期不引入 | 真实浏览器中的渲染、深链往返、点击交互无法由四类测试中的现有设施直接执行（见 §8 缺口） |

> Gate 4 已批准新增后端测试工程（`Nexus.Iam.Tests`、`Nexus.Iam.IntegrationTests`），它们属于新建 .NET IAM 后端工程的标准测试工程；不引入范围之外的测试框架、前端测试框架或工程脚手架。测试证据的 runner/reducer 接入命令与输出格式由 `test-case-design-agent` / Plan 按 test-evidence adapter 现状确定，本计划不虚构未注册的 adapter 或命令。当前 `aspnet-core` 尚无工程文件，命令仍不可执行，待实施阶段创建后执行。

## 3. Unit Test 策略

- **范围**：IAM 后端纯逻辑与校验（不依赖 HTTP、数据库或外部服务）。计划工程 `aspnet-core/modules/iam/test/Nexus.Iam.Tests`（xUnit）。
- **覆盖对象**：
  - 密码哈希/校验（PBKDF2-HMAC-SHA256，随机盐、固定格式、恒时比较、错误密码失败；密码策略校验）；
  - 用户/应用输入校验（用户名、显示名、密码策略、应用编码、应用 URL 的 http/https 与 userinfo 拒绝、分页参数、关键字长度）；
  - `redirect_uri` 白名单校验（精确匹配、不允许前缀/通配、http/https、拒绝 userinfo 与 fragment、非法 URL）；
  - `return_to` 校验（必须为配置 Issuer 下的 `/api/oauth/authorize`、拒绝其他 origin/路径/userinfo）；
  - PKCE S256 校验（`code_verifier` 格式/长度、challenge 匹配与不匹配）、state/nonce 格式与授权码/会话随机值生成格式；
  - JWT 签发与校验纯逻辑：HS256 签名/验签、access token 与 id_token 的 claims 构造（iss/sub/aud/azp/sid/jti/iat/nbf/exp/scope/ver/auth_time/nonce/at_hash/preferred_username/name/token_use）、拒绝错误签名/`alg=none`/非 HS256/错误 `typ`/错误 `token_use`（如 id_token 当 access token）/错误 iss/aud/缺失必需 claims/过期（ClockSkew=0）、`at_hash` 计算、`jti`/`jti` 哈希；
  - 撤销辅助逻辑：用户 `TokenVersion` 递增语义、`jti` 撤销表条目构造/过期清理条件、登出与用户禁用/删除/重置密码的失效判定（纯逻辑/仓储契约层）；
  - OAuth/配置校验（客户端唯一、白名单只引用已注册客户端、URI 非法/重复拒绝；`Iam:Jwt:SigningKey` 缺失/长度不足/非开发环境使用开发默认密钥拒绝、非法 `ClockSkewSeconds`）；
  - 错误映射与通用登录失败消息构造（不包含用户是否存在等差异）。
- **计划命令（实施后可执行；当前工程不存在，无法执行）**：
  - `dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj`
- **回归项**：上述校验器每次修改后全量执行；不引入网络/SQLite 依赖，执行确定性。
- **覆盖缺口**：前端无单元测试框架，不为前端新增 Unit Test；前端可静态验证的纯函数行为以源码静态检查与构建验证覆盖（见 §5、§8）。

## 4. Integration Test 策略

- **范围**：IAM 后端 HTTP API、EF Core + SQLite 持久化与 OAuth2/OIDC 全流程。计划工程 `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests`（xUnit + `Microsoft.AspNetCore.Mvc.Testing`，使用临时 SQLite 文件而非仅内存库，以验证迁移、持久化与重启；通过可配置路由/临时目录隔离每个测试实例）。
- **覆盖对象**：
  - 首次启动迁移 + 种子；同一 SQLite 文件二次启动/重复种子幂等、数据保留；删除数据文件后重建（FS-1、FS-8、AC-S1/2/19）；
  - 用户 CRUD、分页/检索、密码不返回、重复用户名/非法输入/不存在用户错误、禁用/删除后无法登录且既有令牌/会话被拒绝（FS-2、FS-3、AC-S3～S6）；
  - 真实登录、SSO 会话 Cookie、错误凭据/不存在/禁用/删除统一失败且不建会话、无会话授权跳转登录（FS-3、AC-S7/8）；
  - 客户端与回跳白名单配置校验、非法 `redirect_uri`/客户端 400 不跳转不签码、应用清单 CRUD 与 OAuth 配置/授权解耦（FS-4、FS-7、AC-S9/10/17/18）；
  - 授权码 + PKCE + state/nonce 全流程、授权码一次性/过期/重放/跨客户端失败、令牌端点错误、令牌端点返回 JWT access_token + id_token（校验 HS256 签名、header `typ`、`iss`/`aud`/`exp`/必需 claims、id_token 的 `nonce` 回传与 `at_hash` 匹配）、用户信息端点、无刷新令牌（`unsupported_grant_type`）与无发现/同意页端点（FS-5、FS-11、AC-S11～S14）；
  - JWT 失效与撤销（Integration 关键项）：篡改签名/`alg=none`/错误 `typ`/id_token 当 Bearer/错误 `aud`/过期 JWT 访问管理 API 与 userinfo 返回 401；登出后当前 access token 的 `jti` 立即失败 401，登出同时删除会话使后续授权需重新登录；另一应用已签发的 access token 在登出后（无 SLO）仍可用至过期（用户版本未变、jti 未撤销）；禁用/删除/重置密码后旧 access token 立即 401（`Enabled`/用户不存在/`TokenVersion` 不匹配），重新启用用户后旧 token 仍无效；令牌过期后经有效 SSO 会话重新授权取得新 JWT；撤销表过期清理行为（FS-2、FS-5、FS-11、AC-S6、S13、S14、S26、S27）；
  - 管理 API 未认证 401、任何已认证用户可 CRUD、无角色字段、OAuth 匿名/令牌访问校验（FS-6、AC-S15/16）；
  - 配置驱动的初始用户与默认应用（FS-8、AC-S19）；
  - 后端侧跨应用 SSO 会话复用（先授权 `iam-admin`，再用同一会话 Cookie 授权 `file-admin` 无需重新登录）、无会话授权跳转登录，以及授权码换 JWT/id_token 链路的浏览器流程模拟（AC-S20/21 的后端部分）。
- **计划命令（实施后可执行；当前工程不存在，无法执行）**：
  - `dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`
  - 或整套：`dotnet test aspnet-core/Nexus.Iam.sln`
- **回归项**：每次修改认证/授权/会话/种子/EF 模型后全量执行；每个测试使用独立临时数据库文件并在结束后清理；不依赖外部服务或真实浏览器。
- **覆盖缺口**：Integration Test 运行在后端 HTTP 层，不执行前端 JavaScript/浏览器 DOM；前端守卫、深链恢复、页面渲染、点击交互无法由后端 Integration Test 覆盖（见 §8）。

### 4.1 AC-S 到测试类型与目标设施映射（详细验收语义见 §6.12）

| AC-S | 主要验证类型 | 目标设施 / 说明 |
| --- | --- | --- |
| AC-S1 | Build Verification、Integration Test、Static Analysis | 后端 `dotnet build` + 启动集成测试 + 静态检查无顶层新目录/仅 SQLite |
| AC-S2 | Integration Test | 临时 SQLite 文件迁移、重启保留、重复种子幂等 |
| AC-S3 | Integration Test | 用户列表/详情 API：分页、关键字、响应无密码、404 |
| AC-S4 | Integration Test | 用户 CRUD、密码设置/重置、启用状态、新增用户登录 |
| AC-S5 | Integration Test、Unit Test | 唯一/必填/格式错误；校验器单测；无部分写入 |
| AC-S6 | Integration Test | 禁用/删除（及重置密码）后登录失败；既有 JWT access token（用户禁用/`TokenVersion`/用户不存在）与会话立即 401/失效 |
| AC-S7 | Integration Test | 登录会话与同会话授权两个客户端；返回 JWT access_token + id_token |
| AC-S8 | Integration Test | 失败登录不建会话、通用错误、无效会话重新登录 |
| AC-S9 | Integration Test、Static Analysis | 独立配置、无管理界面、应用 CRUD 不影响白名单；静态确认解耦 |
| AC-S10 | Integration Test | 未登记/非 http(s)/userinfo/非精确匹配 400 且无跳转/授权码 |
| AC-S11 | Integration Test | 授权/令牌（JWT access_token + id_token，HS256 验签与 claims）/用户信息/登出端点全流程 |
| AC-S12 | Integration Test | 授权码一次性/过期/无效/跨客户端失败；非法 client/redirect |
| AC-S13 | Integration Test | PKCE/state/nonce；access token 不经 URL；JWT 签名/claims 校验、伪造/过期/登出撤销（jti）/禁用或重置（ver）/id_token 当 Bearer 返回 401 |
| AC-S14 | Integration Test、Static Analysis | 拒刷新令牌；无发现文档（含 JWKS）/同意页/SLO；过期后经有效会话重新授权可用；id_token 不作为 API 凭证 |
| AC-S15 | Integration Test | 管理 API 401；任意已登录用户 CRUD；无角色字段 |
| AC-S16 | Integration Test | 匿名/令牌端点校验；应用清单不参与访问控制 |
| AC-S17 | Integration Test | 应用 CRUD、校验、重复编码、404 |
| AC-S18 | Integration Test | 应用增删改不影响登录/OAuth 配置/白名单 |
| AC-S19 | Integration Test | 配置化初始用户与默认应用、幂等、不破坏已有数据 |
| AC-S20 | Integration Test、Static Analysis、Build Verification | 后端授权链模拟（含固定 redirect_uri、state/nonce、code 换 JWT access_token + id_token、重定向 URL 无 token）+ 前端源码静态检查/构建（id_token 解码/claims/nonce 校验）；**浏览器渲染与深链 UI 存在缺口（§8）** |
| AC-S21 | Integration Test、Static Analysis、Build Verification | 后端同会话双客户端授权 + JWT/id_token 获取 + file-admin 源码/构建回归；**浏览器 UI 存在缺口（§8）** |
| AC-S22 | Build Verification、Static Analysis | 三应用 typecheck/build；源码与构建产物无 mock 实现/写死账号/密钥；端口/脚本保持 |
| AC-S23 | Integration Test、Static Analysis、Build Verification | 用户 API 集成覆盖 + iam-admin 用户管理页面源码/路由/API 静态检查与构建；**浏览器交互存在缺口（§8）** |
| AC-S24 | Integration Test、Static Analysis、Build Verification | 应用 API 集成覆盖 + 应用管理页面源码/路由/API 静态检查与构建；**浏览器交互存在缺口（§8）** |
| AC-S25 | Static Analysis、Integration Test | 组件使用 Ant Design Vue/Vben 约定、不受改 `vendor/vben`；管理 API 401 集成测试；401 前端处理静态检查；**浏览器行为缺口（§8）** |
| AC-S26 | Integration Test、Static Analysis、Build Verification | 登出 API 撤销当前 JWT 的 jti（立即 401）/删除会话/清 Cookie；另一应用令牌无 SLO 仍有效；前端登出调用与跳转源码检查；**浏览器流程缺口（§8）** |
| AC-S27 | Integration Test、Static Analysis | 401 后经有效会话重新授权取得新 JWT、登出后需重新登录、令牌过期/撤销；前端 401/循环保护源码检查；**浏览器流程缺口（§8）** |
| AC-S28 | Static Analysis、Build Verification、Integration Test | 配置键（含 `Iam:Jwt:SigningKey` 长度/开发默认/环境变量覆盖）、开发默认值/文档说明；签名密钥不入库/不进前端/不进日志；无明文生产密钥；后端构建 |
| AC-S29 | Static Analysis | 当前有效文档同步、链接有效、历史记录与 ADR-0001 未改写、命令与端口保持 |

## 5. Static Analysis 策略

- **已存在且可执行**：三个前端应用根目录的 `corepack pnpm typecheck`（`vue-tsc --noEmit --skipLibCheck`）。实施后必须通过。
- **计划静态检查项（实施后由测试用例/Plan 落地为可执行检查，不新增工具框架）**：
  - 三应用源码与生产构建产物（`apps/*/src`、`dist`）不得包含：`dev/sso-mock`、`jsonwebtoken`、`SSO_JWT_SECRET`、`access_token_secret`、`/api/sso/login`、`sso_token` 认证依赖、`MOCK_USER_OPTIONS`、写死密码 `123456`、任何 JWT 签名密钥值（vendor 目录不作为修改或检索目标，保持原样）；
  - 前端认证辅助检查：回调使用 `/api/oauth/token` 获取 `access_token` 与 `id_token`，从 `id_token` 解码/校验 `iss`/`aud`/`exp`/`token_use`/`nonce`（及 `at_hash`）并映射 `UserInfo`（`sub`、`preferred_username`、`name`），不把 `id_token` 或 access token 放入 URL，不将签名密钥放入前端；`/api/oauth/userinfo` 仅作为可选用户信息恢复/补充，不依赖 mock；
  - 三应用环境变量与代理配置：开发 `VITE_NITRO_MOCK=false`、`/api` 代理指向 `http://localhost:5000`（无 `/api` 重写）；`VITE_IAM_*` 配置存在且不含任何 client secret/签名密钥；端口 5666/5667/5668 保持；
  - `apps/iam-admin` 管理页面路由、API 模块、Ant Design Vue 组件引用与 `vendor/vben` 无差异检查（git diff 路径校验，禁止修改 vendor）；
  - 后端源码结构：模块分层依赖方向，不新增仓库顶层目录；OAuth 服务/白名单校验器不引用 `iam_apps` 仓储/实体；应用管理服务不引用 OAuth 配置或会话/令牌服务（解耦约束）；JWT 校验使用固定 `HS256`、校验 `typ`/`token_use`/`iss`/`aud`/`exp` 与用户 `Enabled`/`TokenVersion`/`jti` 撤销表；无刷新令牌/SLO/发现文档/同意页实现；
  - 文档检查：`docs/modules/iam/design.md` 等待同步文档存在且不再描述 mock 认证；相关链接有效；变更记录/Spec/features 关联引用可解析；历史变更记录与 ADR-0001 未修改（git diff 检查）；本变更新增 ADR/test-plan/api-contract 路径存在；
  - 配置与密钥检查：仓库不包含明文生产密钥；开发默认密码与开发默认 JWT 签名密钥仅位于 `appsettings.Development.json` 且文档明确标注仅开发使用；`Iam:Jwt:SigningKey` 不出现在数据库迁移/种子数据/前端环境变量/前端产物/日志中；非 Development 环境使用开发默认密钥应启动失败；前端产物不含密钥值；
  - 错误与日志检查：源码中不记录密码/令牌/授权码/签名密钥；敏感响应设置 `Cache-Control: no-store`（可由源码检查 + Integration Test 响应头断言）；日志脱敏不输出 Authorization/Cookie/id_token/access_token。
- **当前限制**：上述自定义检查的精确命令、脚本与范围由测试用例/Plan 阶段定义；不引入新静态分析工具或依赖。
- **回归项**：每次修改前端/后端/配置/文档后执行 typecheck 与相关静态检查。

## 6. Build Verification 策略

- **后端**：`dotnet build aspnet-core/Nexus.Iam.sln`（计划；当前 `aspnet-core` 无工程，**无法执行**；实施创建解决方案与工程后必须以退出码 0 通过）。不新增 SQLite 之外的数据库依赖。
- **前端（现有命令，必须以各 app 根目录为 CWD）**：
  - `cd apps/iam-admin && corepack pnpm build`
  - `cd apps/file-admin && corepack pnpm build`
  - `cd apps/sso && corepack pnpm build`
- **回归项**：三应用构建产物生成、端口与环境配置保留；`vendor/vben` stub/类型检查不受影响；构建前后不修改依赖锁定（除移除 SSO mock 相关依赖的预期变更由 Plan 约束）。
- **当前限制**：后端构建命令在工程创建前不可用；不得以不存在的命令或前端构建替代后端 Build Verification。

## 7. 回归范围

- 三个前端应用可独立安装、启动（端口 5666/5667/5668）与生产构建；hash 路由深链回跳行为与 `file-admin` 既有功能/路由保持不变。
- `apps/iam-admin` 既有页面/路由/布局不回归；新增管理页面不影响既有路由访问控制。
- `vendor/vben` 保持上游原样（ADR-0001）；前端命令仍以 app 根目录为 CWD。
- IAM 后端重启后 SQLite 数据保留；重复初始化不产生重复数据、不重置已有用户；应用清单 CRUD 不影响 OAuth 客户端/白名单/登录授权。
- 登录/登出/401/会话过期的核心路径多次重复执行无残留会话、无跳转循环、无过期授权码可重放。
- JWT 与撤销回归：登出后当前 access token 立即 401，另一应用已签发 access token 在过期前仍有效（无 SLO）；禁用/删除/重置密码后旧 JWT 立即 401，重新启用后旧 JWT 仍无效；过期 JWT、篡改 JWT、`alg=none`、id_token 当 Bearer 均 401；id_token 的 nonce/at_hash/claims 校验正确；签发密钥缺失/过短启动失败。
- 文档同步后链接有效；历史变更记录、已批准 ADR-0001 与范围外模块未被修改；ADR-0002 为重新评审后的 JWT 方案文件且旧文件无残留链接。

## 8. 覆盖缺口与升级条件

1. **后端工程当前不存在**：`dotnet build` / `dotnet test` 目前无法执行；实施前所有后端 Build Verification / Unit / Integration 均不可执行。Gate 4 已批准新增 `Nexus.Iam.Tests`/`Nexus.Iam.IntegrationTests`，实施创建工程后可执行 §3～§6 命令；在此之前后端行为验收保持未验证，不得伪造证据。
2. **前端浏览器行为不可由四类现有设施完整覆盖**：仓库无前端单元测试框架、无 E2E/浏览器自动化，且本期明确不引入前端测试框架/E2E；Gate 4 已接受该缺口（测试用例阶段如实处理）。AC-S20、AC-S21、AC-S23、AC-S24、AC-S25、AC-S26、AC-S27 中涉及实际浏览器渲染、深链导航、UI 点击与登录态流转的用户可见行为，可由后端 Integration Test（OAuth/API 服务端链路）、Static Analysis（前端源码接线/配置/无 mock/claims 校验检查）与 Build Verification（typecheck/build）覆盖其可自动验证部分，但无法自动验证真实 DOM/浏览器导航与渲染。测试用例阶段须如实记录该缺口，并按工作流对无法由四类覆盖的必需验收返回 `needs_input` 或 `BLOCKED`，不得以人工测试或 `UNVERIFIED` 结论替代，也不得伪造证据。
3. **前端无 Unit Test**：不新增前端测试框架；前端纯逻辑（PKCE/state/nonce、id_token 解码与 claims 校验、`at_hash`、`returnTo`）的可测性通过后端 Unit/Integration 与源码静态检查覆盖，若测试用例阶段认为需要前端单测来满足必需验收，应返回 `needs_input` 由上游决定是否扩展范围，不得自行引入框架。
4. **测试证据适配器**：runner 现有 adapter 为 `junit-xml`（unit/integration cases）与 `exit-code`（integration/static_analysis/build_verification checks）；.NET 测试命令与前端命令的精确输出/证据接入由 Plan/测试用例阶段按 `.claude/workflow/tools/test-evidence/README.md` 落地，本计划不虚构未注册 adapter 或不存在命令。
5. **生产部署/HTTPS/跨域名 Cookie 配置与密钥托管**不在本期范围；开发依赖 `localhost` 跨端口共享 Cookie 与安全上下文（`crypto.subtle`），签名密钥仅通过后端配置/环境变量注入且开发默认密钥仅本地开发使用，不作为自动化验收扩容项。
6. **id_token 前端签名验证限制**：签名密钥不进入前端且本期无 JWKS/发现文档，前端只能解码并校验 id_token 的 iss/aud/exp/nonce/at_hash/结构 claims，无法在浏览器内做密码学签名验证；该限制已在设计 §6.4/§6.9/§6.13 与 ADR-0002 如实记录，后端 access token 签名与撤销校验由 Integration Test 严格覆盖，前端仅将 id_token 用于界面身份展示、不作为授权依据。测试用例阶段不得把「前端验证 id_token 签名」列为可自动化通过项。

## 9. 命令摘要

以下前端命令**现有、当前可执行**（均须在对应 app 根目录为 CWD）：

```bash
cd apps/iam-admin && corepack pnpm typecheck && corepack pnpm build
cd apps/file-admin && corepack pnpm typecheck && corepack pnpm build
cd apps/sso && corepack pnpm typecheck && corepack pnpm build
```

以下后端命令为**实施创建 `aspnet-core` 工程后可用**；当前仓库无 `aspnet-core` 工程，**无法执行**：

```bash
# 计划命令（当前不可执行）
dotnet build aspnet-core/Nexus.Iam.sln
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj
```

> 所有测试证据必须通过 `.claude/workflow/tools/test-evidence/runner.py` 执行并由 `reducer.py` 裁决；不接受直接命令结果、手写哈希或口头 PASS。本文件不提供手工测试计划。
