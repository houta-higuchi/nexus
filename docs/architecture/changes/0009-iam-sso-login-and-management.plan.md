# IAM 真实登录与用户/应用管理（SSO OIDC 授权码） · Plan 文档

> 本文件是变更 `ARCH-CHG-0009` 唯一的**产品实施契约**，由 `plan-agent` 基于已批准的需求（Gate 1）、功能拆分（Gate 2）、Spec（Gate 3）与技术设计（Gate 4）编写。Plan 只约束产品文件与产品验收；测试文件、测试夹具、red/green/final profile、adapter/artifact 与 runner 指纹范围由已批准测试用例文档的「测试实现映射」和 `0009-iam-sso-login-and-management.test-manifest.json`（Gate 5 已批准）约束；测试代码只由 `test-case-impl-agent` 编写，测试只通过 `.claude/workflow/tools/test-evidence/runner.py` 执行。本版本全部步骤串行执行；不包含重构、依赖升级、格式化或范围外改动。

## 头部

- 变更编号：ARCH-CHG-0009
- 变更名称：IAM 真实登录与用户/应用管理（SSO OIDC 授权码）
- 工作流模式：Full
- 变更层级：架构
- 所属模块 / Feature：architecture/iam-sso-login-and-management（架构变更标记）
- 技术栈 / 应用或工程根：跨栈（按步骤拆分）：dotnet（`aspnet-core/`）、vue（`apps/sso`、`apps/iam-admin`、`apps/file-admin`）、docs（`docs/`、根 `README.md`、`apps/README.md`、`apps/sso/README.MD`、`aspnet-core/README.md`）
- 关联上游：需求 `docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4（FR-1～FR-10、AC-1～AC-13，Gate 1）；已批准功能拆分 `docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（FS-1～FS-12，Gate 2）；已批准 Spec `docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（AC-S1～AC-S29，Gate 3）；已批准技术设计 `docs/architecture/changes/0009-iam-sso-login-and-management.md` §6.1～§6.13（Gate 4）；配套 API 契约 `docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`、长期测试计划 `docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`、ADR-0001（遵循，不修改）与 ADR-0002（已批准）
- 关联测试用例 / manifest：`docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（Gate 5 已批准，已完成）与 `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（Gate 5 已批准）
- 关联变更记录：`docs/architecture/changes/0009-iam-sso-login-and-management.md`
- 文档状态：已完成

## 1. 背景与目标

### 1.1 来源与目标

- 目标：按已批准需求与技术设计，在 `aspnet-core/` 新建 .NET 8 / ABP 8.3.x / EF Core + SQLite 的 IAM 后端（OAuth2/OIDC 授权码 + PKCE S256 + state + 服务端 SSO 会话 + HS256 JWT access token/id_token + 撤销 + 用户/应用管理 + 幂等种子），把 `apps/sso`、`apps/iam-admin`、`apps/file-admin` 从开发期 mock 认证切换到真实 IAM，落地 `iam-admin` 用户管理/应用管理页面，完成登出/401 认证失效处理与受影响当前有效文档同步。
- 上游映射：
  - 需求：FR-1～FR-10、AC-1～AC-13（`docs/architecture/changes/0009-iam-sso-login-and-management.md` §3.4、§3.6、§4）。
  - 功能拆分：FS-1～FS-12（`0009-iam-sso-login-and-management.features.md` §2、§5 覆盖矩阵；每个 FS 均映射到本 Plan 步骤，见 §3 与各步骤「上游映射」）。
  - Spec：行为规格 §2.2.1～§2.2.11、数据与状态 §2.3、权限与安全 §2.4、验收标准 AC-S1～AC-S29（`0009-iam-sso-login-and-management.spec.md` §6）。
  - 技术设计：§6.1 总体流程、§6.2 后端工程/技术选型/分层、§6.3 数据模型/迁移/初始化、§6.4 OAuth2/OIDC 端点/令牌/会话、§6.5 管理接口与 API 契约、§6.6 配置项/客户端注册/回跳白名单、§6.7 前端设计、§6.8 失败路径/兼容性、§6.9 安全与权限影响、§6.10 文档同步、§6.11 FS 响应、§6.12 AC-S 验证方式、§6.13 决策/风险。
  - 配套契约：`0009-iam-sso-login-and-management.api-contract.yaml`（OpenAPI 3.0.3）、`0009-iam-sso-login-and-management.test-plan.md`、ADR-0001、ADR-0002。
- 完成后可观察到的结果：
  - `dotnet build aspnet-core/Nexus.Iam.sln` 通过（工程创建后），Host 默认监听 `http://localhost:5000`，首次启动完成 SQLite 迁移与种子，重启保留数据，重复初始化幂等；
  - 初始开发用户可登录 `apps/sso`，真实 SSO 会话有效期内可免重复输入账号密码授权 `iam-admin` 与 `file-admin`；授权码 + PKCE(S256) + state + 可选 nonce 全流程可用，令牌端点返回 HS256 JWT access token 与 id_token，URL 不出现 access token/id_token；
  - 登录失败、非法 client/redirect_uri、授权码重放/过期/跨客户端、PKCE 校验失败、伪造/过期/撤销/类型混淆令牌、未认证管理 API 均按设计拒绝（4xx 可区分错误 / 401）；
  - 已登录用户可完成用户与应用管理 CRUD、密码设置/重置、启用状态维护；禁用/删除/重置密码后旧令牌立即失效；应用清单 CRUD 不影响 OAuth 客户端、白名单与登录授权；
  - `apps/iam-admin` 提供 `/iam/users`、`/iam/apps` 管理页面并遵循 Vben Admin v5 + Ant Design Vue 约定（不修改 `vendor/vben`）；
  - 登出/401/令牌过期按设计清理状态并回到 SSO 登录流程，无白屏、无跳转循环、无跨应用单点登出广播（SLO）；不提供刷新令牌、发现文档/JWKS、同意页；
  - 三个前端应用保持 5666/5667/5668 端口与 `corepack pnpm typecheck`、`corepack pnpm build` 命令（各 app 根目录 CWD）；生产构建不含 mock 登录实现、写死账号或密钥；
  - 受影响的当前有效文档按 §6.10 / §9 同步更新，历史变更记录与已批准 ADR 不改写。
- 已知约束 / 验证缺口（来自 Gate 4 已批准设计，不得隐藏）：
  - 仓库当前 `aspnet-core/` 无 `.sln`/`.csproj`，`dotnet build` / `dotnet test` 在 S-1 完成前**无法执行**；S-1 的 Build Verification red 基线即记录解决方案缺失，之后步骤在后端工程创建后执行。
  - 前端无单元测试框架/E2E，且本期不新增；真实浏览器 UI 渲染、点击、书签深链导航等部分无法由 Unit/Integration/Static Analysis/Build Verification 四类现有设施自动执行，Gate 4 已接受该缺口。可自动验证部分由后端 Integration Test、前端 Static Analysis 与 Build Verification 覆盖；缺口在测试用例阶段如实标注（`needs_input`/`BLOCKED`），不得伪造通过或以人工项替代。
  - 前端无法对 id_token 做密码学签名验证（签名密钥不进前端、无 JWKS/发现文档），仅做结构/claims/nonce/at_hash 校验；id_token 只用于界面身份展示，API 认证仅认后端校验的 access token。

### 1.2 问题分析（Lite 必填，Full 可引用设计）

- Full 模式：见已批准技术设计 §6.1（当前 mock 登录闭环、限制与目标端到端流程）、§6.8（失败路径与兼容性）、§6.13（设计决策、已知限制与风险）；不适用 Lite 诊断区与适用性硬停止检查。
- 上游问题与实施边界说明：当前 `apps/sso` 使用 `dev/sso-mock.ts`、`jsonwebtoken` 与 `SSO_JWT_SECRET` 提供 mock 登录；`apps/iam-admin` 与 `apps/file-admin` 依赖 Vben Nitro mock 与 `sso_token` URL 参数；`aspnet-core/` 仅有空 `AGENTS.md`；`docs/modules/iam/` 为空目录。本变更以真实 IAM 后端与 OAuth2/OIDC 授权码流程替代上述 mock，不保留旧 mock 兼容。

## 2. 实施策略

- 总体方案：
  - 按「后端基础 → 配置/安全原语 → 种子 → 登录/会话 → 授权端点 → 令牌/用户信息/JWT Bearer → 登出撤销 → 用户管理 API → 应用管理 API → `apps/sso` → `apps/iam-admin` 认证 → `apps/file-admin` 认证 → `iam-admin` 管理页面 → 文档同步」共 14 个串行步骤实施，单步骤只属于一个技术栈。
  - 每个步骤按「测试实现（Unit/Integration cases 写测试；checks-only 只跑 red 基线）→ runner red profile → 产品实现 → runner green profile」收敛；本版本不启用并行红绿循环。S-1 为 checks-only（Build Verification + Static Analysis），因为 `.NET` 测试工程在 S-1 产品实现前尚不存在；S-1 仅创建两个测试工程的 `.csproj` 工程骨架（Gate 4 已批准新增测试工程），测试源码、夹具与用例由 `test-case-impl-agent` 在 Gate 5 后编写。
  - 后端先完成认证/令牌校验（S-4～S-6）再实现管理 API（S-8/S-9），使管理 API 401 与用户生命周期失效可在同一测试工程中直接验证；登出撤销（S-7）紧随令牌/校验之后，保证「登出当前 jti 立即 401、无 SLO、会话删除」可与令牌链路联合验证。
  - 前端先 `apps/sso` 真实登录页（S-10），再 `iam-admin`/`file-admin` 认证接入（S-11/S-12）与管理页面（S-13）；管理页面依赖后端管理 API 与 `iam-admin` 认证接入。
  - 产品文件按精确路径/glob 限定所有权；测试文件、测试夹具、测试根与测试配置不进入产品所有权（S-1 的 `.csproj` 工程骨架为 Gate 4 批准的工程文件，测试源码不属产品文件）。具体测试 ID、profile ID、argv、adapter、artifact、preconditions 由 `test-case-design-agent` 在 Gate 5 生成并冻结 `test-manifest.json`。
- 与上游方案的一致性 / 偏差：
  - 严格遵循已批准需求、功能拆分、Spec、设计、API 契约、长期测试计划与 ADR-0002；不新增需求语义、不扩大范围、不新增依赖/测试框架/工程脚手架。
  - 无实质偏差。实施层面的唯一排序决定：S-1 为 checks-only，将启动/迁移/重启持久化的 Integration 行为验证放在 S-2（S-1 创建测试工程 `.csproj` 后可用）；这是对 Gate 4 已批准测试工程创建方式的落地排序，不改变任何验收语义。
  - 回跳白名单/客户端注册独立配置、无管理界面；应用管理清单与 OAuth 配置解耦；无角色/权限字段，任何已登录用户可访问管理 API/页面；均严格按 Gate 1/Gate 4 决策。
- 风险评估：
  - .NET/NuGet 环境与版本（.NET 8、ABP 8.3.x、EF Core SQLite 8.0.8、JwtBearer 8.0.7、IdentityModel 7.5.1、xUnit/Mvc.Testing）：若还原失败或版本不可用，按实际环境校准但不得引入 SQLite 之外数据库或范围外框架；无法解决时返回 `blocked`，不得伪造构建/测试结果。
  - JWT 签名密钥管理：HS256 单一对称密钥仅由后端配置/环境变量持有；基础 `appsettings.json` 不含密钥，开发默认密钥仅 `appsettings.Development.json` 标注；不入库、不进前端、不写日志/错误；非 Development 使用开发默认/缺失/过短必须启动失败。无自动轮换，更换密钥会使已签发令牌失效（需重新登录）。
  - 撤销/无 SLO 语义：登出只撤销当前 access token 的 `jti` 并删除当前 SSO 会话，不广播其他应用令牌；禁用/删除/重置密码通过 `TokenVersion`、`Enabled`/用户存在性使该用户全部旧令牌立即失效；不得把会话存在性作为 access token 校验条件（否则形成 SLO）。
  - 前端安全上下文与 Cookie：PKCE/at_hash 依赖 `crypto.subtle` 安全上下文（`localhost`/HTTPS）；开发 Cookie 依赖 `localhost` 跨端口共享；生产 HTTPS/域名/Cookie 配置不在本期范围，文档需说明。
  - 浏览器 UI 验收缺口：Gate 4 已接受；测试用例阶段不得将前端真实浏览器渲染/点击/深链导航作为四类测试可直接通过项，也不得用手工/`UNVERIFIED` 替代，须如实处理。
  - 静态检查可执行性：文档/解耦/无 mock/密钥检查等自定义静态检查的精确命令/范围由 `test-case-design-agent` 在 manifest 定义；不得新增静态分析工具或脚本框架；若四类现有设施无法承载必需验收，测试设计阶段按工作流返回 `needs_input` / `BLOCKED`。
  - 文档同步与历史保护：同步列出的当前有效文档，不改写 `ARCH-CHG-0001`～`0008`、`FUNC-CHG-0001`、ADR-0001、ADR-0002、已批准变更级上游文档（features/spec/技术设计/API 契约/test-plan）与范围外文档。
- 为什么不采用替代方案：
  - 不采用 RS256/JWKS/发现文档/刷新令牌/SLO/同意页/不透明令牌：Gate 4 已裁决并批准 ADR-0002 的 HS256 JWT + id_token 方案；本项目明确不涉及这些扩展。
  - 不把 IAM 后端放到新的顶层目录：必须遵循 `aspnet-core/{modules,services}` 布局与「不新增仓库顶层目录」约束。
  - 不先做管理 API 再做认证/令牌：管理接口 401 与禁用/重置后旧令牌即时失效属于管理 API 验收核心，先完成登录/令牌/Bearer 校验可避免临时鉴权或后续返工。
  - 不由测试实现代理创建 `.NET` 测试工程 `.csproj`：Gate 4 已批准新增测试工程且用户要求产品步骤创建工程/配置文件、测试源码由 `test-case-impl-agent` 独占，故 S-1 仅创建 `.csproj` 骨架并保持测试源码所有权分离。
  - 不将 `iam-admin` 与 `file-admin` 合并成一个前端步骤：保持单应用所有权与单应用验证命令/工作目录清晰，降低修改面与回归定位成本；本版本仍串行执行。
  - 不新增前端测试框架/E2E 来填补浏览器 UI 缺口：超出已批准范围；按 Gate 4 接受的缺口如实处理。

## 3. 步骤总览

| ID | 步骤 | 技术栈 | 依赖 | 并行组（仅依赖信息） | 状态 |
| --- | --- | --- | --- | --- | --- |
| S-1 | IAM 后端解决方案、分层工程骨架与 SQLite 数据基础 | dotnet | - | - | done |
| S-2 | 配置校验与安全原语（密码哈希、校验器、PKCE、JWT） | dotnet | S-1 | - | done |
| S-3 | 幂等初始化种子（初始用户与默认应用） | dotnet | S-2 | - | done |
| S-4 | 真实登录接口与 SSO 会话 | dotnet | S-3 | - | done |
| S-5 | OAuth2/OIDC 授权端点与回跳白名单校验 | dotnet | S-4 | - | done |
| S-6 | 令牌端点、用户信息端点与 JWT Bearer 校验 | dotnet | S-5 | - | done |
| S-7 | 登出与即时撤销（无 SLO） | dotnet | S-6 | - | done |
| S-8 | 用户管理 API 与用户生命周期失效 | dotnet | S-6（及 S-3） | - | done |
| S-9 | 应用管理 API 与 OAuth 配置解耦 | dotnet | S-6（及 S-3） | - | done |
| S-10 | `apps/sso` 统一登录页对接真实 IAM | vue | S-6 | - | done |
| S-11 | `apps/iam-admin` 真实 OAuth 认证、登出与 401 处理 | vue | S-7、S-10 | - | done |
| S-12 | `apps/file-admin` 真实 OAuth 认证、登出与 401 处理 | vue | S-7、S-10 | - | done |
| S-13 | `apps/iam-admin` 用户管理与应用管理页面 | vue | S-8、S-9、S-11 | - | done |
| S-14 | 配置/运行说明与受影响当前有效文档同步 | docs | S-1～S-13 | - | done |

状态值：`pending / in_progress / done / blocked`。状态由 Skill 在调度、`record-implementation` 的 red/complete 结果或阻塞后与 State 同步更新；实现代理不得修改本文档。本版本全部步骤串行，并行组只作依赖信息。

## 4. 步骤详情

### S-1 IAM 后端解决方案、分层工程骨架与 SQLite 数据基础

- **目标**：在 `aspnet-core/` 下创建可构建的 `Nexus.Iam.sln` 与分层工程：`Nexus.Iam.Domain`、`Nexus.Iam.Application.Contracts`、`Nexus.Iam.Application`、`Nexus.Iam.EntityFrameworkCore`、`Nexus.Iam.HttpApi`、`services/Nexus.Iam.HttpApi.Host`，以及 Gate 4 已批准的两个测试工程 `.csproj` 骨架（`Nexus.Iam.Tests`、`Nexus.Iam.IntegrationTests`，不含测试源码）；落地设计 §6.2 的 .NET 8/ABP 8.3.x/EF Core 8.0.8/SQLite 8.0.8/JwtBearer 8.0.7/IdentityModel 7.5.1 依赖与工程引用；定义 Domain 实体与仓储接口（`IamUser`、`IamApp`、`SsoSession`、`AuthorizationCode`、`RevokedToken`）；实现 `IamDbContext`、实体配置、唯一索引/外键/级联、SQLite 初始迁移（`Migrations/`）；实现统一响应包装 `{code,message,data,errors?}`、错误码映射（40001/40101/40401/40901/50001）与 OAuth 错误响应辅助的类型基础；创建 Host `Program.cs`（ABP/DI 组合、配置绑定骨架、启动 `Database.Migrate()`、默认监听 `http://localhost:5000`、`public partial class Program` 供 WebApplicationFactory 使用）与基础 `appsettings.json` / `appsettings.Development.json`（§6.6 配置键骨架；基础文件不含签名密钥/开发密码，Development 仅含明确标注「仅开发使用」的默认值）；解决方案包含全部工程。
- **上游映射**：FR-1、FR-10（配置骨架）；AC-1；FS-1；Spec §2.2.1、§2.3、§2.4、AC-S1（工程可构建/无顶层新目录/仅 SQLite 部分）、AC-S28（配置键骨架/无基础密钥部分）；设计 §6.1、§6.2、§6.3（表结构/迁移/配置键）、§6.5（统一响应/错误模型基础）、§6.6（配置键与开发默认值约束）、§6.9（密钥/无 SQLite 之外数据库）。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/Nexus.Iam.sln`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Domain/**`（实体、领域常量、仓储接口）
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Nexus.Iam.Application.Contracts.csproj`、`aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Common/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Nexus.Iam.Application.csproj`
  - `aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/**`（`IamDbContext.cs`、实体配置、仓储实现、`Migrations/**`）
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Nexus.Iam.HttpApi.csproj`、`aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Common/**`
  - `aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj`
  - `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Nexus.Iam.HttpApi.Host.csproj`、`aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`、`aspnet-core/services/Nexus.Iam.HttpApi.Host/appsettings.json`、`aspnet-core/services/Nexus.Iam.HttpApi.Host/appsettings.Development.json`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/**` 与 `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/**` 中除上述 `.csproj` 外的全部内容（测试 `.cs` 源码、夹具、测试配置）；测试源码与用例由 `test-case-impl-agent` 负责
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`（含 SQLite 文件）
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`（含 `docs/architecture/changes/**`、`docs/architecture/decisions/**`）、`README.md`、`apps/README.md`、`apps/sso/README.MD`
- **依赖与并行**：
  - 依赖步骤：无
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S1、AC-S2（schema/迁移基础部分）、AC-S28（基础配置骨架部分）、FR-1、FR-10、FS-1、设计 §6.2/§6.3/§6.5/§6.6；预期覆盖类型：**Build Verification**（`dotnet build aspnet-core/Nexus.Iam.sln` 计划命令）、**Static Analysis**（无新增仓库顶层目录、仅 SQLite 数据库引用、工程/配置骨架与密钥分离检查）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收仅预期由 Unit/Integration 覆盖；本步骤不产生行为测试用例（测试工程仅本步骤创建 `.csproj`，启动/迁移/重启持久化行为测试在 S-2 落地）；静态验收预期 Static Analysis；可构建步骤预期 Build Verification。
  - 预期初始结果：Build Verification 检查 red 基线 **fail**（当前无 `aspnet-core/Nexus.Iam.sln`/工程，命令无法成功构建）；Static Analysis 检查 red 基线 **fail**（目标工程/配置骨架尚不存在）；green/final 必须 `pass`。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Build Verification / Static Analysis 为非 TDD 检查，red 只记录基线，不得称为 TDD 测试红测；具体命令、expected 与 adapter 由 manifest 定义。S-1 之前 `dotnet build`/`dotnet test` 无法执行；S-1 的 red 基线必须如实记录为失败，不得虚构构建结果。
- **验证方式**：
  - 引用待创建 `0009-iam-sso-login-and-management.test-manifest.json` 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet build aspnet-core/Nexus.Iam.sln` 在 S-1 创建解决方案后可用）；manifest 需保证 S-1 构建检查的 red 基线可执行且不把解决方案存在作为前置条件。
- **验收标准**：
  - [ ] `aspnet-core/Nexus.Iam.sln` 及 5 个模块工程、Host、2 个测试工程 `.csproj` 存在并互相引用；`dotnet build aspnet-core/Nexus.Iam.sln` 退出码 0（AC-S1、FR-1、FS-1）
  - [ ] 仅引用 .NET 8/ABP 8.3.x/EF Core 8.0.8 + `Microsoft.EntityFrameworkCore.Sqlite` 8.0.8/JwtBearer 8.0.7/IdentityModel 7.5.1 等已批准包；无 SQLite 之外数据库引用；未新增仓库顶层目录（AC-S1、设计 §6.2/§6.9）
  - [ ] EF 模型/迁移覆盖 `iam_users`、`iam_apps`、`iam_sessions`、`iam_authorization_codes`、`iam_revoked_tokens` 及其唯一索引、外键与级联（设计 §6.3；schema 部分 AC-S1/AC-S2）
  - [ ] 统一响应包装/错误码与 OAuth 错误结构基础可供后续控制器使用（设计 §6.5、API 契约）
  - [ ] `appsettings.json` 含 §6.6 配置键骨架且不含签名密钥/开发密码；`appsettings.Development.json` 仅含明确标注「仅开发使用」的开发默认值（AC-S28 部分、设计 §6.6）
  - [ ] `Program.cs` 暴露 `public partial class Program`、默认监听 `http://localhost:5000`、启动调用 `Database.Migrate()`；未实现任何业务端点、登录/授权逻辑或种子逻辑（接口由后续步骤实现）
  - [ ] 测试工程 `.csproj` 仅含工程/包/引用配置，未创建任何测试源码或测试夹具
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`；checks-only 步骤无测试文件，测试文件指纹记 `N/A`
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现认证/登录/授权/令牌/管理 API/种子业务逻辑、不实现前端改动、不编写测试源码/夹具、不修改任何文档或历史记录、不创建仓库顶层目录、不引入额外数据库/缓存/消息队列/后台服务。

### S-2 配置校验与安全原语（密码哈希、校验器、PKCE、JWT）

- **目标**：实现并接入 IAM 配置选项绑定与启动 fail-fast 校验（`Iam:Database:Path`、`Iam:Auth:*`、`Iam:Jwt:SigningKey` UTF-8 ≥32 字节、非 Development 使用开发默认/缺失/过短失败、`Iam:Jwt:ClockSkewSeconds` ≥0、`Iam:OAuth:Issuer`、`SsoLoginUrl`、`Clients` 非空且唯一、`RedirectWhitelist` 键对应已注册客户端、白名单 URI 绝对 http/https 且无 userinfo/fragment/重复、精确匹配；`Iam:Seed:*` 绑定）；实现安全与校验原语：PBKDF2-HMAC-SHA256 密码哈希（16 字节随机盐、100,000 次、32 字节、`pbkdf2-sha256$...` 格式、恒时校验）、用户字段/密码策略/应用字段/分页/关键字校验器、`redirect_uri` 白名单精确校验器、`return_to` 校验器（仅配置 Issuer 下 `/api/oauth/authorize` 绝对 URL，拒绝其他 origin/路径/userinfo）、PKCE `S256` verifier/challenge 校验、`at_hash` 计算、state/nonce/会话/授权码随机值生成、JWT 签发/校验（HS256、access/id_token header 与 claims、iss/aud/typ/token_use/exp/nbf/必需 claims、ClockSkew 默认 0、拒绝 `alg=none`/非 HS256/错误 typ/错误 token_use/id_token 当作 access token/缺失 claims）、`jti` SHA-256 哈希与通用登录失败消息构造；在 Host 中接入配置校验与启动流程。启动/迁移/重启持久化与配置覆盖通过 Integration Test 验证（使用 S-1 测试工程骨架；测试代码由 `test-case-impl-agent` 编写）。
- **上游映射**：FR-1、FR-2、FR-3、FR-4、FR-10；AC-1、AC-2；FS-1、FS-2、FS-4、FS-5、FS-8、FS-12；Spec §2.2.1、§2.2.3、§2.2.4、§2.2.5、§2.4、AC-S1、AC-S2、AC-S5（校验器部分）、AC-S9（配置部分）、AC-S10（白名单校验器部分）、AC-S11/AC-S13（JWT/PKCE/at_hash 纯逻辑部分）、AC-S28；设计 §6.3（密码存储/哈希格式/生命周期基础）、§6.4（JWT 算法/密钥/claims/校验/PKCE/at_hash/随机值）、§6.6（配置键与启动校验）、§6.8、§6.9。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Configuration/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Security/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Configuration/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Security/**`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/appsettings.json`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/appsettings.Development.json`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Common/**`（仅当配置/错误映射辅助需在此补充时；不实现控制器业务端点）
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/**`（全部；测试源码/夹具/配置由 `test-case-impl-agent` 独占；S-1 已创建的 `.csproj` 本步骤不得修改）
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`、`README.md`、`apps/README.md`、`apps/sso/README.MD`
  - 不属于本步骤所有权的后续端点/种子/管理服务文件
- **依赖与并行**：
  - 依赖步骤：S-1
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S1、AC-S2、AC-S5（校验器 Unit）、AC-S9（配置/白名单 Unit）、AC-S10（白名单校验 Unit）、AC-S11/AC-S13（JWT/PKCE/at_hash/claims Unit）、AC-S28（配置校验/密钥约束）；FR-1、FR-2、FR-3、FR-4、FR-10；FS-1、FS-2、FS-4、FS-5、FS-8、FS-12；设计 §6.3/§6.4/§6.6/§6.9。预期覆盖类型：**Unit Test**（校验器、密码哈希、PKCE/at_hash、JWT 签发/验签/claims、配置校验纯逻辑）、**Integration Test**（临时 SQLite 文件首次启动迁移/重启保留/配置覆盖；S-1 已创建测试工程）、**Static Analysis**（配置密钥/开发默认值分离约束检查）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收由 Unit/Integration 覆盖；静态验收由 Static Analysis 覆盖；不预填 TC ID。
  - 预期初始结果：新增 Unit/Integration 行为用例 red 预期 **fail**、green/final 必须 **pass**；Static Analysis 检查 red 基线预期 **fail**（启动校验/密钥约束相关实现尚不存在，具体检查由 manifest 定义）；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Static Analysis 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义。集成测试使用临时 SQLite 文件，不依赖外部服务。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj` 与 `Nexus.Iam.IntegrationTests`，在 S-1 工程与测试源码就绪后由 runner 执行）；不得虚构执行结果。
- **验收标准**：
  - [ ] 配置绑定与启动校验按 §6.6 生效：非法/缺失/过短签名密钥、非 Development 使用开发默认密钥、非法 `ClockSkewSeconds`、未注册客户端白名单键、非法/重复白名单 URI 均启动失败且错误非敏感；环境变量/配置可覆盖默认值（AC-S28、AC-S1、设计 §6.6）
  - [ ] 密码哈希/校验符合 PBKDF2-HMAC-SHA256 参数与格式、恒时比较、错误密码失败；无明文/哈希日志（FS-2、设计 §6.3/§6.9）
  - [ ] 用户/应用/密码策略/分页/关键字校验器按 §6.5 规则可判定且可单元测试；`redirect_uri` 精确白名单与 `return_to` 校验器按 §6.4/§6.6 拒绝非法输入（AC-S5/S10/FS-4/FS-5）
  - [ ] PKCE S256、at_hash、随机值生成与 JWT 签发/校验符合 §6.4：固定 HS256、access `typ=at+jwt`/id `typ=JWT`、正确 claims、ClockSkew=0、拒绝 alg none/非 HS256/错误 typ/token_use/id_token 当 access token/缺失 claims/错误 iss/aud（AC-S11/S13/FS-5）
  - [ ] 临时 SQLite 文件下 Host 可启动提供 HTTP API、迁移成功、重启后数据保留、配置覆盖生效（AC-S1/S2、FS-1/FS-8 配置部分）
  - [ ] JWT 签名密钥不入库、不进日志/错误响应；基础配置不含密钥/开发密码（AC-S28）
  - [ ] S-1 创建的测试工程仍可构建（未修改测试工程所有权范围）
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹由 reducer 计算（无测试文件记 `N/A`）
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现登录/授权/令牌/用户信息/登出/用户管理/应用管理端点业务、不实现种子逻辑、不实现前端、不编写测试源码/夹具、不修改文档/历史记录/ADR、不引入新依赖或测试框架。

### S-3 幂等初始化种子（初始用户与默认应用）

- **目标**：实现可重复执行的种子服务并在 Host `Database.Migrate()` 之后调用：按 `Iam:Seed:InitialUser`（仅当用户名非空且该用户名不存在时创建启用初始用户、哈希密码；已存在不重置密码/启用状态；配置缺少用户名或密码时跳过并记录非敏感警告）；按 `Iam:Seed:DefaultApps`（默认 `iam-admin`、`file-admin` 两条，仅当相同 `Code` 不存在时插入、不覆盖已有记录）；重复启动/重复执行幂等，不产生重复账号/应用、不破坏已有数据；不记录密码、哈希等敏感值。
- **上游映射**：FR-1、FR-10；AC-1、AC-2；FS-1、FS-2（初始用户）、FS-7（默认应用记录）、FS-8；Spec §2.2.1、§2.3、AC-S2、AC-S19；设计 §6.3（幂等种子/默认应用字段值）、§6.6（初始用户默认开发账号仅 Development）、§6.11 FS-8。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Seed/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Seed/**`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/**`（测试源码/夹具/配置由 `test-case-impl-agent` 独占）
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`、`README.md`、`apps/README.md`、`apps/sso/README.MD`
  - 其他步骤所有权的端点/安全/配置实现文件（不得修改测试工程、appsettings、登录/管理端点）
- **依赖与并行**：
  - 依赖步骤：S-2
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S2、AC-S19、AC-1/AC-2、FR-1/FR-10、FS-1、FS-2（初始用户）、FS-7（默认应用记录）、FS-8、设计 §6.3/§6.6。预期覆盖类型：**Integration Test**（首次启动迁移+种子、重启/重复种子幂等、不破坏已有数据、配置化初始用户、默认应用记录）；不新增 Unit Test 行为用例（已验证原语由 S-2 覆盖）；无 Static Analysis 检查项（文档/默认值标注静态检查在 S-14 与配置相关步骤覆盖）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收由 Integration Test 覆盖；不预填 TC ID。
  - 预期初始结果：新增 Integration 行为用例 red 预期 **fail**、green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：本步骤无 checks-only 项；Integration Test 使用临时 SQLite 文件并清理，具体 argv/adapter 由 manifest 定义。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`）；不得虚构执行结果。
- **验收标准**：
  - [ ] 首次启动临时 SQLite 数据库完成迁移并按配置创建初始用户（启用、密码为哈希、无角色字段）与默认应用 `iam-admin`/`file-admin`（名称/编码/地址/描述符合 §6.3）（AC-S2、AC-S19、FS-8）
  - [ ] 同一数据库再次启动/重复执行种子不产生重复记录、不重置已有用户密码/启用状态、不覆盖已有应用记录；删除数据文件后重启可重建（AC-S2、AC-S19）
  - [ ] 缺少初始用户配置时跳过创建并记录非敏感警告；默认应用按配置生成（可配置）且重复初始化幂等（AC-S19、设计 §6.3）
  - [ ] 种子日志/错误不包含密码或哈希；开发默认值仅位于 `appsettings.Development.json` 并标注仅开发使用（AC-S28 部分、设计 §6.6）
  - [ ] 种子在 `Database.Migrate()` 之后执行（Host 启动顺序正确）；未实现登录/管理端点（由 S-4/S-8/S-9 实现）
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹由 reducer 计算
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现登录/授权/令牌/管理 API/前端、不编写测试源码/夹具、不修改文档/历史记录/ADR、不添加后台清理任务、不引入旧 mock 数据迁移。

### S-4 真实登录接口与 SSO 会话

- **目标**：实现 `POST /api/auth/login`：接收 JSON `{username,password,returnTo}`；校验 `returnTo` 为配置 Issuer 下 `/api/oauth/authorize` 绝对 URL（拒绝其他 origin/路径/userinfo）；按持久化用户数据校验用户名/密码（存在、启用、密码哈希匹配）；失败统一返回 401 通用可读错误（不区分不存在/禁用/删除/密码错误，不建会话、不下发 Cookie）；成功创建 256-bit 随机 SSO 会话令牌（数据库仅存 SHA-256 哈希、绝对有效期默认 480 分钟、可配置），替换旧 Cookie 会话，设置 Cookie 默认名 `nexus_iam_session`、`HttpOnly`、`SameSite=Lax`、`Path=/`、`Secure` 可配置（默认 false），返回 `{code:0,message,data:{redirectUrl:returnTo}}`；提供会话读取/校验能力供后续授权端点使用（不存在/过期/撤销/无效会话视为未登录）；响应设置 `Cache-Control: no-store`；不记录密码/Cookie/令牌等敏感信息。
- **上游映射**：FR-2、FR-3（登录前置）；AC-3、AC-5；FS-2（禁用/删除用户登录失败）、FS-3；Spec §2.2.2、§2.2.5、§2.3、§2.4、AC-S6（登录失败部分）、AC-S7、AC-S8、AC-S19（初始用户可登录验证）；设计 §6.1（登录流程）、§6.4（`POST /api/auth/login`、SSO 会话 Cookie/有效期/替换）、§6.8（登录失败/`returnTo`/后端不可用）、§6.9。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Auth/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Auth/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Controllers/AuthController.cs`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Auth/**`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/**`（测试源码/夹具/配置由 `test-case-impl-agent` 独占）
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`、`README.md`、`apps/README.md`、`apps/sso/README.MD`
  - OAuth 授权/令牌/用户信息/登出/管理端点与种子/配置安全实现（后续或前序步骤所有权）
- **依赖与并行**：
  - 依赖步骤：S-3
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S6（登录失败部分）、AC-S7、AC-S8、AC-S19（初始用户登录验证）、AC-3/AC-5、FR-2/FR-3、FS-2/FS-3、设计 §6.4/§6.8。预期覆盖类型：**Integration Test**（登录成功/失败、Cookie 属性与会话记录、`returnTo` 校验、会话失效/过期/撤销视为未登录）；纯校验逻辑由 S-2 Unit 覆盖，不重复新增 Unit。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收由 Integration Test 覆盖；不预填 TC ID。
  - 预期初始结果：新增 Integration 行为用例 red 预期 **fail**、green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：本步骤无 checks-only 项；Integration Test 使用临时 SQLite 文件并清理，具体 argv/adapter 由 manifest 定义。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`）；不得虚构执行结果。
- **验收标准**：
  - [ ] 持久化启用用户凭据正确登录：创建会话记录（仅哈希）、设置正确 Cookie 属性、返回 `code=0` 包装及 `redirectUrl=returnTo`（AC-S7、FS-3、设计 §6.4）
  - [ ] 密码错误/用户不存在/禁用/已删除均返回同一 401 通用可读错误，不设置 Cookie、不创建会话记录；不泄露用户存在性或内部细节（AC-S5/AC-S8/AC-5、Spec §2.4）
  - [ ] `returnTo` 缺失/非法/其他 origin 或路径/userinfo 返回 400 包装错误，不创建会话（设计 §6.4/§6.8）
  - [ ] Cookie 名/HttpOnly/SameSite=Lax/Path=/`Secure` 可配置、默认有效期 480 分钟可配置；登录成功替换旧 Cookie 会话（设计 §6.4）
  - [ ] 会话不存在/过期/撤销/无效时授权端点读取为未登录（会话校验能力行为）；响应 `Cache-Control: no-store`；日志/错误不含密码、哈希、Cookie/令牌（Spec §2.4、设计 §6.9）
  - [ ] 未实现授权/令牌/用户信息/管理端点（由后续步骤实现）
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹由 reducer 计算
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现授权端点/令牌端点/用户信息/登出/用户管理/应用管理/前端、不编写测试源码/夹具、不修改文档/历史记录/ADR、不实现刷新令牌/SLO/发现文档/同意页、不修改 mock 兼容。

### S-5 OAuth2/OIDC 授权端点与回跳白名单校验

- **目标**：实现 `GET /api/oauth/authorize`：校验 `response_type=code`、已注册 `client_id`、白名单中精确匹配的 `redirect_uri`（绝对 http/https、拒绝 userinfo/fragment/非精确匹配）、必填 `state`（1～512 字符）、必填 `code_challenge`（43～128 位 base64url）与 `code_challenge_method=S256`、可选 `nonce`（1～512 字符）、`scope`（默认 `openid`，仅允许 `openid`/`profile` 子集）；参数/客户端/回跳非法时返回 400 标准 OAuth 错误 JSON，不跳转、不签发授权码；无有效 SSO 会话 Cookie 时 302 到配置 `Iam:OAuth:SsoLoginUrl` 并携带 `return_to=<原始 authorize 完整 URL>`；有效会话时生成随机 256-bit 授权码（仅存 SHA-256 哈希）并绑定 `ClientId`/`UserId`/`SessionId`/`RedirectUri`/`CodeChallenge`/`CodeChallengeMethod=S256`/`Scope`/`Nonce`/`ExpiresAt`（默认 60 秒，可配置）；302 到登记的 `redirect_uri` 追加 `code` 与 `state`，不返回 access token/id_token；授权端点响应设置 `Cache-Control: no-store`，不记录授权码/会话等敏感信息。
- **上游映射**：FR-3、FR-4；AC-3、AC-4、AC-8；FS-3（会话使用）、FS-4、FS-5；Spec §2.2.3、§2.2.4、§2.4、AC-S7（同会话授权部分）、AC-S9、AC-S10、AC-S11（authorize 部分）、AC-S12（非法 client/redirect 不签码）、AC-S13（state/回调无令牌部分）；设计 §6.1（端到端流程 1～2）、§6.4（`GET /api/oauth/authorize`、授权码存储/时效/随机值、no-store）、§6.6（精确白名单）、§6.8。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/OAuth/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/OAuth/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Controllers/OAuthController.cs`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/OAuth/**`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/**`（测试源码/夹具/配置由 `test-case-impl-agent` 独占）
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`、`README.md`、`apps/README.md`、`apps/sso/README.MD`
  - 令牌/用户信息/登出/管理端点、种子与配置安全原语（后续或前序步骤所有权）；不得读取 `iam_apps` 作为授权依据
- **依赖与并行**：
  - 依赖步骤：S-4
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S7（同会话授权部分）、AC-S9、AC-S10、AC-S11（authorize 部分）、AC-S12（非法 client/redirect 不签码）、AC-S13（state/授权码/回调不含令牌部分）、AC-3/AC-4/AC-8、FR-3/FR-4、FS-3/FS-4/FS-5、设计 §6.4/§6.6。预期覆盖类型：**Integration Test**（无会话 302 登录页、带 `return_to` 保留原始参数；有效会话签发授权码与 302；非法 client/redirect/state/PKCE/nonce/scope 的 400 OAuth 错误；授权码记录绑定/TTL/哈希）；白名单与参数纯校验由 S-2 Unit 覆盖。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收由 Integration Test 覆盖；不预填 TC ID。
  - 预期初始结果：新增 Integration 行为用例 red 预期 **fail**、green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：本步骤无 checks-only 项；Integration Test 使用临时 SQLite 文件并清理，具体 argv/adapter 由 manifest 定义。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`）；不得虚构执行结果。
- **验收标准**：
  - [ ] 无有效 SSO 会话访问合法授权请求：302 到配置的 SSO 登录页并携带编码后的 `return_to`（原始 authorize URL 或等价可解析授权 URL），不签发授权码（AC-S7/S8/S11、设计 §6.1/§6.4）
  - [ ] 有效会话 + 已注册客户端 + 精确白名单 `redirect_uri` + 必需 state/PKCE S256 + 可选 nonce/scope：302 到 `redirect_uri` 追加 `code` 与 `state`，URL 不含 access token/id_token，授权码仅存哈希且绑定全部字段、默认 60 秒 TTL（AC-S10/S11/S12/S13、设计 §6.4）
  - [ ] 未登记/非 http(s)/含 userinfo/含 fragment/非精确匹配（尾部斜杠或路径差异）的 `redirect_uri`、未注册 client、缺少或非法 state/PKCE/非 S256/非法 scope 均返回 400 标准 OAuth 错误 JSON，不跳转、不签发授权码（AC-S8/AC-S9/AC-S10/S12、Spec §2.4）
  - [ ] 授权码/会话随机值为 256-bit base64url，不记录明文；授权端点响应 `Cache-Control: no-store`；敏感信息不写日志/错误（设计 §6.4/§6.9）
  - [ ] 白名单与客户端注册来自独立配置且不读取 `iam_apps`、未新增管理界面/端点（AC-S9、FS-4）
  - [ ] 未实现令牌/用户信息/登出/管理端点（后续步骤实现）；授权码一次性消费校验与令牌签发在 S-6 实现
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹由 reducer 计算
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现令牌端点/授权码兑换/用户信息/登出、不实现管理 API/前端、不编写测试源码/夹具、不修改文档/历史记录/ADR、不实现刷新令牌/SLO/发现文档/JWKS/同意页、不实现客户端/白名单管理界面或 API。

### S-6 令牌端点、用户信息端点与 JWT Bearer 校验

- **目标**：实现 `POST /api/oauth/token`：接收 `application/x-www-form-urlencoded`，仅支持 `grant_type=authorization_code`（包括 `refresh_token` 在内的其他 `grant_type` 返回 400 `unsupported_grant_type`）；校验 `code`、`redirect_uri`、`client_id`、`code_verifier`；校验授权码存在/未消费/未过期/绑定 client+redirect_uri+用户+nonce+session、SSO 会话仍有效、用户存在且启用、PKCE `S256(verifier)==challenge`；在事务中对未消费授权码执行条件更新（`ConsumedAt IS NULL` 时置为当前时间），受影响行数为 0 视为重放/并发失败并返回 `invalid_grant`；成功签发 HS256 JWT access token（header `alg=HS256`、`typ=at+jwt`；claims `iss`/`sub`/`aud`/`client_id`/`sid`/`jti`/`iat`/`nbf`/`exp`/`scope`/`ver`/`token_use=access`）与 id_token（header `alg=HS256`、`typ=JWT`；claims `iss`/`sub`/`aud`/`azp`/`iat`/`exp`/`auth_time`/可选 `nonce`/`at_hash`/`sid`/`preferred_username`/`name`/`token_use=id`），默认 60 分钟可配置，返回 `{access_token, id_token, token_type:"Bearer", expires_in, scope}`，不返回刷新令牌；令牌响应设置 `Cache-Control: no-store` 与 `Pragma: no-cache`，不记录令牌/授权码/签名密钥。实现 `GET /api/oauth/userinfo`：以 `IamBearer` 校验 JWT access token（固定 HS256 签名、header `typ=at+jwt`、`iss` 精确等于配置 Issuer、`aud` 属于已注册客户端且与 `client_id` 一致、`exp`/`nbf`（ClockSkew 默认 0）、必需 claims `sub`/`sid`/`jti`/`ver`/`token_use=access`；查询用户存在、`Enabled=true`、`TokenVersion==ver`；按 `JtiHash=SHA-256(jti)` 查询 `iam_revoked_tokens` 未命中；拒绝 id_token 作为 Bearer；不检查会话记录以避免 SLO）；成功返回明文 JSON `{sub, username, displayName, enabled}`；无效/过期/撤销/类型不符返回 401 `{error:"invalid_token"}` 与 `WWW-Authenticate: Bearer error="invalid_token"`；为管理 API 提供同一 Bearer 认证处理器与 401 统一包装基础；不提供发现文档（含 JWKS）、同意页、刷新令牌或 SLO 端点；令牌过期后经有效 SSO 会话重新授权可取得新令牌。
- **上游映射**：FR-3、FR-8（401/撤销基础）、FR-9（用户信息端点 Bearer 校验）；AC-3、AC-4、AC-9、AC-10（令牌校验基础）；FS-5、FS-6（Bearer 认证基础）、FS-9（后端令牌契约）、FS-11（401 基础）；Spec §2.2.3、§2.2.7、§2.4、AC-S7、AC-S11、AC-S12、AC-S13、AC-S14、AC-S15/AC-S16（userinfo 401 部分）、AC-S20/AC-S21（后端 OAuth 链路模拟的令牌/用户信息部分）；设计 §6.1（流程 3）、§6.4（token/userinfo、JWT 签发与校验、`IamBearer`、无状态撤销、无扩展）、§6.5（管理 API 认证基础）、§6.8、§6.9。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/OAuth/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/OAuth/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Controllers/OAuthController.cs`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/OAuth/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Security/**`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/**`（测试源码/夹具/配置由 `test-case-impl-agent` 独占）
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`、`README.md`、`apps/README.md`、`apps/sso/README.MD`
  - 登出/用户/应用管理端点、种子、配置原语（后续或前序步骤所有权）；不得在 access token 校验中查询会话记录（避免 SLO）
- **依赖与并行**：
  - 依赖步骤：S-5
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S7、AC-S11、AC-S12、AC-S13、AC-S14、AC-S15/AC-S16（Bearer/userinfo 401 部分）、AC-S20/AC-S21（后端 OAuth 链路模拟、JWT/id_token 输出部分）、AC-3/AC-4/AC-9/AC-10、FR-3/FR-8/FR-9、FS-5/FS-6/FS-9/FS-11、设计 §6.4/§6.5/§6.8、Spec §2.4。预期覆盖类型：**Integration Test**（授权码换 JWT access_token+id_token、claims/header/at_hash/nonce 校验、授权码重放/过期/无效/跨客户端/重定向不匹配/PKCE 失败/会话失效/用户禁用失败、`unsupported_grant_type` 对 refresh_token、userinfo 成功/401、JWT 篡改/alg none/错误 typ/错误 token_use/id_token 当 Bearer/错误 aud/iss/缺 claims/用户禁用或删除/ver 不匹配/撤销 jti、过期后经有效会话重新授权）；JWT/PKCE 纯逻辑由 S-2 Unit 覆盖；**Static Analysis**（实现无刷新令牌/发现文档（含 JWKS）/同意页/SLO 端点或逻辑；源码无敏感日志的静态检查按要求落地）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收由 Unit/Integration 覆盖；静态验收由 Static Analysis 覆盖；不预填 TC ID。
  - 预期初始结果：新增 Integration 行为用例 red 预期 **fail**、green/final 必须 **pass**；Static Analysis 检查 red 基线预期 **pass**（实现前不存在被禁止的扩展逻辑/端点；若 manifest 检查定义为要求新端点/实现存在则按 manifest 记录基线失败），green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Static Analysis 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj` 等；JWT 纯逻辑 Unit 在 `Nexus.Iam.Tests`，由 S-2 创建的产品原语与测试用例覆盖）；不得虚构执行结果。
- **验收标准**：
  - [ ] 有效授权码 + 正确 PKCE verifier 换得 HS256 JWT access token 与 id_token：header/claims/iss/aud/exp/nbf/typ/token_use、id_token 的 nonce 回传与 at_hash 匹配、`token_type="Bearer"`、`expires_in`、`scope`，响应不含 refresh token（AC-S11/S13/S14、设计 §6.4）
  - [ ] 授权码重放/过期/随机无效/跨客户端/redirect_uri 不一致/PKCE 不匹配/会话已退出/用户禁用均返回 400 `invalid_grant`，不签发令牌；消费为事务内条件更新且原子一次性（AC-S12/S13/AC-S6、设计 §6.3/§6.4）
  - [ ] 非 `authorization_code`（含 `refresh_token`）返回 400 `unsupported_grant_type`；无发现文档/JWKS/同意页/SLO/刷新令牌实现或端点；过期令牌可经有效 SSO 会话重新授权取得新令牌（AC-S14）
  - [ ] `GET /api/oauth/userinfo` 接受有效 access token 返回 `{sub,username,displayName,enabled}`；无效/过期/撤销/篡改/伪造/alg none/非 HS256/错误 typ/token_use/iss/aud/缺失必需 claims/`TokenVersion` 不匹配/用户禁用或删除均 401 `invalid_token` + `WWW-Authenticate`；id_token 当 Bearer 被拒绝；不检查会话记录以保持无 SLO（AC-S13/S15/S27 后端部分、设计 §6.4）
  - [ ] 令牌/授权码/签名密钥不入日志/错误响应；令牌响应 `Cache-Control: no-store`、`Pragma: no-cache`；`jti` 唯一且可被撤销表查询（AC-S28、设计 §6.4/§6.9）
  - [ ] Bearer 认证处理器可为后续管理 API 提供 401 统一包装基础；未实现登出/用户/应用管理端点（后续步骤实现）
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹由 reducer 计算
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现登出端点/用户管理/应用管理/前端、不编写测试源码/夹具、不修改文档/历史记录/ADR、不实现刷新令牌/SLO/发现文档/JWKS/同意页/动态客户端注册、不将 id_token 作为 API 授权依据、不实现前端 id_token 验签。

### S-7 登出与即时撤销（无 SLO）

- **目标**：实现 `POST /api/auth/logout`：可选 Bearer access token + SSO 会话 Cookie；幂等返回 200 成功包装；若携带可验签且未过期的 access token，则将其 `jti` 的 SHA-256 哈希写入 `iam_revoked_tokens`（记录 UserId、ClientId、ExpiresAt 等，唯一约束；该令牌立即在后续受保护请求/用户信息请求中 401）；若携带会话 Cookie，则删除/撤销当前会话记录并下发过期 Cookie（`Max-Age=0`）；不广播撤销其他客户端已签发令牌（无 SLO）；无凭证/凭证失效也返回 200 成功包装；不记录令牌/Cookie/敏感信息；响应 `Cache-Control: no-store`；过期撤销记录按逻辑过期/写路径机会性清理，不引入后台任务。
- **上游映射**：FR-8、FR-3（基本登出）；AC-11、AC-9（撤销后 401）；FS-11、FS-5；Spec §2.2.10、§2.2.3、§2.4、AC-S11（logout 端点）、AC-S13（撤销后 401）、AC-S14（无 SLO）、AC-S26（后端）、AC-S27（后端重新认证/无 SLO）；设计 §6.3（`iam_revoked_tokens`/会话删除/撤销清理）、§6.4（`POST /api/auth/logout`、无状态 JWT 即时撤销、无 SLO）、§6.8。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Revocation/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Revocation/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Auth/**`（仅 logout/会话撤销相关文件；不修改登录逻辑语义）
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Auth/**`（仅 logout 相关接口）
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Controllers/AuthController.cs`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/**`（测试源码/夹具/配置由 `test-case-impl-agent` 独占）
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`、`README.md`、`apps/README.md`、`apps/sso/README.MD`
  - OAuth 授权/令牌/用户信息、用户/应用管理端点、种子与配置安全原语（其他步骤所有权）；不得在 access token 校验中查询会话记录以保持无 SLO
- **依赖与并行**：
  - 依赖步骤：S-6
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S11（logout 端点）、AC-S13（撤销后 401）、AC-S14（无 SLO）、AC-S26（后端）、AC-S27（后端重新认证/无 SLO）、AC-9/AC-11、FR-3/FR-8、FS-5/FS-11、设计 §6.3/§6.4/§6.8。预期覆盖类型：**Integration Test**（logout 写入 jti 撤销表后当前令牌立即 401、删除会话、清 Cookie、再次 authorize 需登录、幂等 200、另一应用令牌过期前仍有效、无 SLO、无凭证也成功）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收由 Integration Test 覆盖；不预填 TC ID。
  - 预期初始结果：新增 Integration 行为用例 red 预期 **fail**、green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：本步骤无 checks-only 项；Integration Test 使用临时 SQLite 文件并清理，具体 argv/adapter 由 manifest 定义。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`）；不得虚构执行结果。
- **验收标准**：
  - [ ] 携带有效 access token 登出：jti 哈希写入 `iam_revoked_tokens`，同一令牌后续 userinfo/受保护请求立即 401；响应成功包装 200（AC-S26/S13、设计 §6.4）
  - [ ] 携带会话 Cookie 登出：删除/撤销当前会话记录并设置过期 Cookie（`Max-Age=0`）；后续 authorize 视为未登录并 302 登录页，新授权需重新输入凭据（AC-S26、设计 §6.4）
  - [ ] 另一客户端已签发且未被单独登出的 access token 在过期前仍有效（不广播撤销/无 SLO）；不按 `sid` 校验会话（AC-S14/S26/S27、设计 §6.4/§6.13）
  - [ ] 无凭证或无效/过期令牌时仍返回 200 成功包装（幂等），重复登出不产生重复撤销记录或错误（设计 §6.4/§6.8）
  - [ ] 过期撤销记录按逻辑过期/写路径机会性清理，无后台任务；日志/错误无令牌/Cookie；响应 `Cache-Control: no-store`（设计 §6.4/§6.8）
  - [ ] 未实现用户/应用管理端点与前端（后续步骤实现）
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹由 reducer 计算
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现跨应用 SLO 广播、不实现刷新令牌/发现文档/同意页、不实现用户/应用管理 API 与前端、不编写测试源码/夹具、不修改文档/历史记录/ADR、不添加后台清理任务。

### S-8 用户管理 API 与用户生命周期失效

- **目标**：实现用户管理 API：`GET /api/users`（`page`/`pageSize` 默认 20、最大 100；`keyword` 可按用户名包含匹配且大小写不敏感；分页响应 `{items,total,page,pageSize}`；排序 `createdAt desc, id asc`）、`POST /api/users`、`GET /api/users/{id}`、`PUT /api/users/{id}`（仅 `displayName`、`enabled`；用户名创建后不可修改）、`POST /api/users/{id}/password`（`newPassword`）、`DELETE /api/users/{id}`；字段与校验按 §6.5：`username` 3～32 位且匹配 `^[A-Za-z0-9][A-Za-z0-9._-]{2,31}$` 且唯一、`displayName` 1～64、`password` 8～128 且至少一个字母和一个数字、`enabled` 默认 true；`UserDto {id, username, displayName, enabled, createdAt, updatedAt}` 永不返回密码/哈希；错误码 400（40001 + 字段级 `errors`）、401（40101）、404（40401）、409（40901 唯一冲突）、500（50001）；校验失败不产生部分写入（事务 + 唯一约束）；所有 `/api/users*` 需要有效 JWT Bearer（`IamBearer`，未认证/无效/过期/撤销/用户禁用或删除 401），任何已登录用户均可调用，不因缺少角色拒绝，无角色/管理员字段，不以 `iam_apps` 记录作授权依据；禁用：置 `Enabled=false` 且 `TokenVersion++`，事务内撤销/删除其所有 SSO 会话与未使用授权码；重置密码：更新 `PasswordHash` 且 `TokenVersion++`，事务内撤销/删除其会话与未使用授权码；删除：删除用户行并外键级联清理会话/授权码/撤销记录；重新启用不恢复旧令牌；不返回密码/哈希，不记录密码/哈希。
- **上游映射**：FR-5、FR-9、FR-2/FR-3（用户生命周期影响登录/令牌）；AC-5、AC-6、AC-9、AC-10；FS-2、FS-6；Spec §2.2.5、§2.2.7、§2.3、§2.4、AC-S3、AC-S4、AC-S5、AC-S6、AC-S15、AC-S16、AC-S23（后端 API 部分）；设计 §6.3（用户生命周期/即时失效、密码策略与哈希）、§6.5（用户 API、字段/校验/错误码/分页/排序/访问控制）、§6.8、§6.9。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Users/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Users/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Controllers/UsersController.cs`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`（仅在需要 DI/认证配置时允许）
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/**`（测试源码/夹具/配置由 `test-case-impl-agent` 独占）
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`、`README.md`、`apps/README.md`、`apps/sso/README.MD`
  - OAuth 授权/令牌/用户信息/登出端点、应用管理端点、种子与配置安全原语（其他步骤所有权）；不得引入角色/管理员字段或权限拒绝语义
- **依赖与并行**：
  - 依赖步骤：S-6（S-3 提供初始用户/应用种子）
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S3、AC-S4、AC-S5、AC-S6、AC-S15、AC-S16、AC-S23（后端 API 部分）、AC-5/AC-6/AC-9/AC-10、FR-5/FR-9、FS-2/FS-6、设计 §6.3/§6.5/§6.8。预期覆盖类型：**Integration Test**（用户列表分页/检索/排序/无密码/404、创建/查看/编辑/重置密码/启用禁用/删除、新增用户可登录（结合 S-4）、禁用/删除/重置后登录失败且旧 JWT/会话立即 401、重新启用旧令牌仍失效、重复用户名 409/非法输入 400 无部分写入、未认证/无效/撤销令牌访问 `/api/users*` 401、任意已登录用户可 CRUD、无角色字段）；用户/密码校验器纯逻辑由 S-2 Unit 覆盖。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收由 Integration/Unit 覆盖；不预填 TC ID。
  - 预期初始结果：新增 Integration 行为用例 red 预期 **fail**、green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：本步骤无 checks-only 项；Integration Test 使用临时 SQLite 文件并清理，具体 argv/adapter 由 manifest 定义。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`）；不得虚构执行结果。
- **验收标准**：
  - [ ] `GET /api/users` 支持分页与用户名包含检索（大小写不敏感）、非法分页 400、排序稳定；列表/详情响应不含密码/哈希；不存在用户 404（AC-S3、设计 §6.5）
  - [ ] 支持新增、查看、编辑显示名/启用状态、重置密码、删除；新增用户默认启用并可使用用户名密码登录 SSO；用户名不可修改（AC-S4/S6/AC-6）
  - [ ] 重复用户名 409、必填缺失/格式非法（用户名、显示名、密码策略、分页参数）400 且字段级错误可读；失败不产生部分写入（AC-S5）
  - [ ] 禁用/重置密码递增 `TokenVersion` 并事务内撤销会话/未使用授权码；删除用户级联清理；旧 access token（含禁用后重新启用）立即因用户状态/版本不匹配 401，旧会话/授权码不可用；删除后用户不存在 404/无法登录（AC-S6、设计 §6.3）
  - [ ] 未带/无效/过期/撤销/禁用/删除用户令牌访问 `/api/users*` 返回 401 包装错误；任何已登录用户可访问并完成 CRUD；模型/DTO/响应/表结构无角色/管理员字段；不以 `iam_apps` 作授权依据（AC-S15/S16/S23）
  - [ ] 事务与唯一约束保证原子性；日志/错误不含密码/哈希/令牌（Spec §2.4、设计 §6.9）
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹由 reducer 计算
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现应用管理 API、前端页面/路由、不编写测试源码/夹具、不修改文档/历史记录/ADR、不实现角色/权限/RBAC、不实现用户注册/自助找回密码/自助修改密码、不实现旧 mock 数据迁移。

### S-9 应用管理 API 与 OAuth 配置解耦

- **目标**：实现应用管理 API：`GET /api/apps`（分页 `page`/`pageSize` 默认 20 最大 100；可选 `keyword` 按名称或编码匹配；分页响应 `{items,total,page,pageSize}`；排序 `createdAt desc, id asc`）、`POST /api/apps`、`GET /api/apps/{id}`、`PUT /api/apps/{id}`、`DELETE /api/apps/{id}`；字段与校验按 §6.5：`AppDto {id, name, code, url, description, createdAt, updatedAt}`，`name` 1～64、`code` 2～32 且匹配 `^[A-Za-z0-9][A-Za-z0-9._-]{1,31}$` 且唯一、`url` 绝对 http/https URL（≤512，拒绝 userinfo）、`description` 可空 ≤256；错误码 400（40001 + 字段错误）、401（40101）、404（40401）、409（40901 重复编码）、500（50001）；所有 `/api/apps*` 需有效 JWT Bearer（`IamBearer`），未认证 401；任何已登录用户可 CRUD；应用清单仅操作 `iam_apps`，不读取/修改 OAuth 客户端配置、回跳白名单、会话、授权码、撤销表或令牌；应用增删改不改变 OAuth 客户端/白名单/登录授权/已有流程；不提供 OAuth 客户端/白名单管理 API 或界面；无角色字段；校验失败不产生部分写入。
- **上游映射**：FR-6、FR-4（解耦）、FR-9（管理 API 访问控制）；AC-7、AC-8、AC-10；FS-7、FS-6、FS-4（解耦约束）；Spec §2.2.6、§2.2.7、§2.3、§2.4、AC-S9、AC-S16、AC-S17、AC-S18、AC-S24（后端 API 部分）；设计 §6.3（`iam_apps`）、§6.5（应用 API/字段/校验/错误码/解耦）、§6.6（客户端/白名单独立配置）、§6.8、§6.9。
- **技术栈**：dotnet
- **产品文件所有权**：
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application/Apps/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Apps/**`
  - `aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Controllers/AppsController.cs`
  - `aspnet-core/services/Nexus.Iam.HttpApi.Host/Program.cs`（仅在需要 DI/认证配置时允许）
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：`aspnet-core/modules/iam/test/**`（测试源码/夹具/配置由 `test-case-impl-agent` 独占）
  - 其他模块 / 其他技术栈：`aspnet-core/modules/file/**`、`aspnet-core/framework/**`、`aspnet-core/gateways/**`、`fast-api/**`、`apps/**`、`aspnet-core/AGENTS.md`
  - `vendor/`、`node_modules/`、构建产物与运行数据：`**/vendor/**`、`**/node_modules/**`、`**/bin/**`、`**/obj/**`、`**/dist/**`、`data/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`docs/**`、`README.md`、`apps/README.md`、`apps/sso/README.MD`
  - OAuth 授权/令牌/用户信息/登出端点、用户管理端点、种子、配置安全原语（其他步骤所有权）；OAuth 授权/白名单代码不得引用 `iam_apps` 仓储/实体；应用服务不得引用 OAuth 配置/白名单/会话/令牌服务
- **依赖与并行**：
  - 依赖步骤：S-6（S-3 提供默认应用种子）
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S9、AC-S16、AC-S17、AC-S18、AC-S24（后端 API 部分）、AC-7/AC-8/AC-10、FR-6/FR-4/FR-9、FS-7/FS-6/FS-4、设计 §6.3/§6.5/§6.6/§6.8。预期覆盖类型：**Integration Test**（应用列表分页/按名称或编码检索/排序、详情/新增/编辑/删除、必填与格式校验 400、重复编码 409、不存在 404、未认证 401、任意已登录用户可访问、应用 CRUD 前后 authorize/token/白名单结果不变）；**Static Analysis**（OAuth 授权/白名单服务不引用 `iam_apps` 仓储/实体；应用服务不引用 OAuth 配置/白名单/会话/令牌服务；无 OAuth 客户端/白名单管理 API/界面）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收由 Integration 覆盖；静态验收由 Static Analysis 覆盖；不预填 TC ID。
  - 预期初始结果：新增 Integration 行为用例 red 预期 **fail**、green/final 必须 **pass**；Static Analysis 检查 red 基线预期 **fail**（应用管理/OAuth 解耦实现尚不存在，具体检查由 manifest 定义），green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Static Analysis 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。计划命令来源见 `test-plan.md` §9（`dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj` 及静态检查 profile）；不得虚构执行结果。
- **验收标准**：
  - [ ] 应用列表分页与按名称/编码关键字检索、CRUD、必填/格式校验 400、重复编码 409、不存在 404；失败不产生部分写入（AC-S17、设计 §6.5）
  - [ ] 未带/无效/过期/撤销令牌访问 `/api/apps*` 返回 401；任何已登录用户可访问并完成 CRUD；无角色/管理员字段（AC-S15/S16/S24）
  - [ ] 应用增删改仅影响 `iam_apps`；前后 OAuth 客户端配置、回跳白名单与 authorize/token 登录授权行为不变；授权端点不读取 `iam_apps`（AC-S9/S18、FR-4、设计 §6.6）
  - [ ] 静态解耦检查通过：OAuth/白名单代码不引用 `iam_apps`；应用服务不引用 OAuth 配置/白名单/会话/令牌服务；无 OAuth 客户端/白名单管理 API 或界面（AC-S9、设计 §6.9/§6.13）
  - [ ] 响应不含敏感信息、日志不含令牌/密钥；`AppsController`/服务无角色限制逻辑（Spec §2.4、设计 §6.9）
  - [ ] 未实现前端管理页面/认证改造或文档同步（后续步骤实现）
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹由 reducer 计算
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不实现 OAuth 客户端/白名单管理界面或 API、不将应用清单接入登录/授权判断、不实现前端页面、不编写测试源码/夹具、不修改文档/历史记录/ADR、不实现应用授权关系/登录开关/角色权限、不引入新依赖。

### S-10 `apps/sso` 统一登录页对接真实 IAM

- **目标**：按设计 §6.7 将 `apps/sso` 改为真实 IAM 统一登录页：删除 `dev/sso-mock.ts` 及 Vite mock 插件引用；从 `.env.development` 移除 `SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST`；从 `package.json`/`pnpm-lock.yaml` 移除 `jsonwebtoken`、`@types/jsonwebtoken` 依赖并同步 lockfile；移除页面写死 mock 账号提示（如 `admin / 123456`、其他 mock 账号）与「Mock」页脚；登录页读取 `return_to` 查询参数（授权端点生成的 authorize URL）与可选错误标记（`error=oauth_failed`/`session_expired` 等），缺少/空 `return_to` 显示可读提示并禁用提交（不自行构造授权地址），清理错误参数使用 `history.replaceState` 避免刷新重复提示且保留 `return_to`；表单提交 `POST /api/auth/login`（同源 `/api` 代理、`Content-Type: application/json`、`credentials: 'include'`、body `{username, password, returnTo}`）；HTTP 200 且 `code===0` 且 `data.redirectUrl` 为字符串时仅执行 `window.location.replace(redirectUrl)`（后端返回授权端点地址，前端不拼接 token）；401/400/网络错误/响应异常优先展示 `data.message` 否则显示可读通用错误，停留并可重试；Vite 配置增加/调整 `/api` 代理转发到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，不重写 `/api` 前缀，非 `VITE_` 变量不进入产物），保留 5668 端口 `strictPort`；保留 `Referrer-Policy: no-referrer`；新增可选 `VITE_IAM_API_BASE=/api`（默认同源 `/api/auth/login`）；不把任何令牌/密钥写入 URL、产物或日志。
- **上游映射**：FR-2、FR-3、FR-7；AC-3、AC-5、AC-12；FS-9（`apps/sso` 部分）；Spec §2.2.8、§2.3、§2.4、AC-S8（登录失败可读提示/停留部分）、AC-S20（统一登录页与真实登录回跳流程部分）、AC-S22（`apps/sso` 部分）、AC-S28（前端无密钥部分）；设计 §6.1（`apps/sso` 职责）、§6.7（通用约束、`apps/sso` 环境变量与登录页）、§6.8（登录失败/后端不可用/兼容性）、§6.9。
- **技术栈**：vue
- **产品文件所有权**：
  - `apps/sso/src/**`（`App.vue`、`main.ts`、`style.css` 等登录页实现）
  - `apps/sso/vite.config.ts`
  - `apps/sso/.env.development`
  - `apps/sso/package.json`
  - `apps/sso/pnpm-lock.yaml`
  - `apps/sso/dev/sso-mock.ts`（删除）
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：无前端测试框架；不得新增任何测试文件/框架/配置
  - 其他模块 / 其他技术栈：`apps/iam-admin/**`、`apps/file-admin/**`、`aspnet-core/**`、`fast-api/**`
  - `vendor/`、`node_modules/`、构建产物：`apps/sso/vendor/**`（如存在）、`**/vendor/**`、`**/node_modules/**`、`**/dist/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`README.md`、`apps/README.md`、`apps/sso/README.MD`、`docs/**`（文档同步在 S-14）
  - 不得修改 `apps/sso/index.html` 中的 `Referrer-Policy: no-referrer`（保留原样）；不得引入新依赖或重新加入 JWT mock 相关依赖
- **依赖与并行**：
  - 依赖步骤：S-6（真实登录/授权/令牌接口可用；后端登录接口 S-4 为其依赖）
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S22（`apps/sso` 部分）、AC-S20（登录页真实提交/回跳部分）、AC-S8（登录失败停留/可读提示部分）、AC-S28（无密钥进入前端部分）、AC-3/AC-5/AC-12、FR-2/FR-3/FR-7、FS-9、设计 §6.7/§6.8/§6.9。预期覆盖类型：**Static Analysis**（源码/配置/依赖/产物无 mock 实现、`jsonwebtoken`、`SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST`、`/api/sso/login`、写死账号或 Mock 页脚；登录页读取 `return_to`/错误标记、提交 `/api/auth/login` 含 credentials/returnTo、`redirectUrl` 使用 `location.replace`、`/api` 代理指向 `IAM_BACKEND_URL` 默认 5000 不重写、端口 5668、`no-referrer` 保留；env/产物无客户端密钥/签名密钥）；**Build Verification**（`apps/sso` 根目录 `corepack pnpm typecheck`、`corepack pnpm build`，现有命令）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收预期由前端真实浏览器 UI 覆盖的部分存在 Gate 4 已接受缺口：本步骤可自动验证部分为 Static Analysis + Build Verification；测试用例阶段须如实标注浏览器渲染/点击/交互缺口（`needs_input`/`BLOCKED`），不得伪造通过或以人工项替代；后端登录行为由 S-4 Integration Test 覆盖。
  - 预期初始结果：Static Analysis 检查 red 基线预期 **fail**（当前 `sso-mock`/`jsonwebtoken`/`SSO_JWT_SECRET`/mock 文案存在，具体检查由 manifest 定义），green/final 必须 **pass**；Build Verification red 基线预期 **pass**（现有 `apps/sso` 可构建，基线记录），green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Static Analysis / Build Verification 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义；前端命令须在 `apps/sso` 根目录执行。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：`apps/sso`（前端类型检查/构建命令必须在该应用根目录执行，遵循 ADR-0001；代理配置/环境变量检查的 cwd 由 manifest 定义）。计划命令来源见 `test-plan.md` §9（`corepack pnpm typecheck`、`corepack pnpm build`，现有命令）；不得虚构执行结果。
- **验收标准**：
  - [ ] 静态检查确认 `apps/sso` 源码/配置/构建产物不含 `dev/sso-mock`、`jsonwebtoken`、`SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST`、`/api/sso/login`、写死 mock 账号或 Mock 页脚（AC-S22、FS-9、设计 §6.7）
  - [ ] 登录页读取 `return_to` 与可选错误标记，缺失/空 `return_to` 显示可读提示并禁用提交；提交 `POST /api/auth/login`（JSON、`credentials: 'include'`、`username`/`password`/`returnTo`）；仅当 200 且 `code===0` 且 `redirectUrl` 为字符串时 `window.location.replace`；失败展示可读错误并停留可重试（设计 §6.7/§6.8）
  - [ ] Vite `/api` 代理转发到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，无 `/api` 重写），非 `VITE_` 变量不进入前端产物；端口 5668 保持；`Referrer-Policy: no-referrer` 保留；无客户端密钥/JWT 签名密钥进入环境变量或产物（AC-S22/S28）
  - [ ] 登录页不自行构造授权地址、不拼接 token、URL 中无 access token；不依赖旧 `sso_token` 或路径（设计 §6.7/§6.8）
  - [ ] `apps/sso` 根目录 `corepack pnpm typecheck` 与 `corepack pnpm build` 退出码 0（AC-S12/S22）；生产构建无 mock 残留（AC-S22）
  - [ ] 未修改 `apps/iam-admin`、`apps/file-admin`、文档、后端或 `vendor`；浏览器 UI 真实交互缺口如实记录
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹（无测试文件记 `N/A`）
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（如浏览器 UI 缺口）如实记录
- **不涉及范围**：
  - 不修改 `apps/iam-admin`/`apps/file-admin`、不实现管理页面、不新增前端测试框架/E2E、不修改文档/历史记录/ADR、不引入新依赖（仅移除已批准删除的 mock 相关依赖）、不新增 mock 登录或兼容旧 mock 路径。

### S-11 `apps/iam-admin` 真实 OAuth 认证、登出与 401 处理

- **目标**：按设计 §6.7 将 `apps/iam-admin` 从 mock 认证切换为真实 OAuth2/OIDC 授权码 + PKCE(S256) + state + nonce 流程：新增 `src/utils/oauth.ts` 提供 `beginAuthorization(returnTo)`（使用 Web Crypto 生成 256-bit state、nonce、43～128 位 base64url `code_verifier` 与 `S256` challenge；将 `{state, nonce, codeVerifier, redirectUri, returnTo, createdAt}` 存入应用命名空间 `sessionStorage` 单条 pending，如 `nexus:iam-admin:oauth-pending`；返回 `${VITE_IAM_ISSUER}/api/oauth/authorize?...`，整页跳转）；`handleAuthorizationCallback()` 在创建/安装路由前调用：若 URL 含 `code`/`state` 立即 `history.replaceState` 去除并保留 hash/其他参数；校验 pending 的 `state` 完全一致、未超 10 分钟、`redirect_uri` 与当前 `VITE_IAM_REDIRECT_URI` 一致；以 `fetch('/api/oauth/token', POST, form-urlencoded)`（不走 Vben 拦截器、不触发 401 重定向逻辑）提交 `grant_type=authorization_code`/`code`/`redirect_uri`/`client_id`/`code_verifier` 换取 `{access_token,id_token,token_type,expires_in,scope}`；对 `id_token` 做 base64url 解码与 JSON 结构校验，校验 `iss` 等于 `VITE_IAM_ISSUER`、`aud` 等于 `VITE_IAM_CLIENT_ID`、`exp`/`iat` 有效、`token_use="id"`、`nonce` 与 pending 一致，并使用 Web Crypto 校验 `at_hash` 与 `access_token` 匹配（按 §6.4/§6.7）；从 `sub`/`preferred_username`/`name` 映射 Vben `UserInfo`（`userId`、`username`、`realName`、`roles: []`）；原始 `id_token` 解码后丢弃不持久化；写入 `accessStore.setAccessToken(access_token)`、`accessStore.setAccessCodes([])`、`userStore.setUserInfo(...)`，删除 pending 并暂存内部 `returnTo` 供路由就绪后恢复；`returnTo` 仅接受站内路径（以 `/` 开头且不以 `//` 开头、不含 scheme/`\\`），恢复用 `router.replace(returnTo)`，无有效 `returnTo` 回退默认首页；失败（网络/非 2xx/state 校验失败/token 交换失败/id_token 校验失败）清理 pending 与本地登录态、不设置 token，生成新授权地址并以 `error=oauth_failed` 跳转 SSO 登录页（带 `return_to=<encoded authorize URL>`），不自动循环；路由守卫 `src/router/guard.ts`：`/auth/*` 仍由 SSO 负责，无 `accessToken` 访问受保护页面/本地登录路径时以当前 `to.fullPath` 调用 `beginAuthorization` 整页跳转授权端点（不使用 `redirect_uri` 动态深链或 `sso_token`），有 token 访问 `/auth/*` 跳首页，保留 `ignoreAccess` 行为；`src/api/request.ts`：移除 `refreshTokenApi` 与刷新令牌调用（`enableRefreshToken` 保持 false），错误信息提取兼容 `responseData?.message ?? responseData?.error?.message ?? responseData?.error ?? fallback`，401 调用 `handleUnauthorized()` 清理本地 token/用户信息但**不删除 SSO 会话**，若 SSO 会话有效则重新走 `beginAuthorization(当前站内路径)` 自动续期，若会话失效授权端点会 302 登录页；循环保护：同一应用 10 秒内再次 401 不自动跳授权端点，而是清理本地状态并直接跳 SSO 登录页带可读错误标记，bootstrap 回调初始化阶段抑制并发 401 重复跳转；登出 `src/store/auth.ts`：调用 `POST /api/auth/logout`（`fetch`，带 `Authorization: Bearer <access_token>` 与 `credentials: 'include'`，失败不阻塞）+ 清理所有本地 store/token/pending/重授权标记 → 通过 `beginAuthorization` 生成新授权地址并整页跳 `${VITE_SSO_LOGIN_URL}?return_to=<encoded authorize URL>`（SSO 会话已由 logout 删除，需重新输入凭据）；移除 mock 依赖：`src/api/core/auth.ts` 的 `/auth/login`、`/auth/refresh`、`/auth/logout`、`/auth/codes` mock 调用，`src/api/core/user.ts` 不再调用 `/user/info`（用户信息优先从 id_token 映射；刷新/回退按设计通过 `oauth.ts` 调 `/api/oauth/userinfo`），`src/api/core/menu.ts` 不调用 `/menu/all`，`bootstrap.ts` 改为回调消费流程，`api/core/index.ts` 同步导出调整；`src/views/_core/authentication/login.vue` 等 app 级认证页面移除 `MOCK_USER_OPTIONS`、写死密码 `123456` 与 mock 登录逻辑（不修改 `vendor/vben` 内同源模板）；`vite.config.ts` 移除 Nitro mock 选项/端口 5321 与 `/api` 重写，增加 `/api` 代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，不重写 `/api`）；`.env.development`/`.env.production` 配置 `VITE_PORT=5666`、`VITE_GLOB_API_URL=/api`、`VITE_ROUTER_HISTORY=hash`、`VITE_NITRO_MOCK=false`、`VITE_SSO_LOGIN_URL=http://localhost:5668/login`、`VITE_IAM_ISSUER=http://localhost:5000`、`VITE_IAM_CLIENT_ID=iam-admin`、`VITE_IAM_REDIRECT_URI=http://localhost:5666/`（无 secret）。
- **上游映射**：FR-2、FR-3、FR-7、FR-8、FR-9（401 重新认证接线）；AC-3、AC-4、AC-11、AC-12、AC-10（前端 401 进入重新认证部分）；FS-9、FS-11、FS-6（前端 401 处理）；Spec §2.2.8、§2.2.10、§2.4、AC-S20、AC-S22、AC-S25（前端 401/组件约定部分）、AC-S26/AC-S27（`iam-admin` 前端部分）；设计 §6.1（`iam-admin`）、§6.7（通用约束、admin 环境变量、认证辅助、路由守卫、request.ts、登出、回调失败、移除 mock）、§6.8、§6.9。
- **技术栈**：vue
- **产品文件所有权**：
  - `apps/iam-admin/src/utils/oauth.ts`（新增）
  - `apps/iam-admin/src/utils/sso.ts`（删除/替换）
  - `apps/iam-admin/src/bootstrap.ts`
  - `apps/iam-admin/src/router/guard.ts`
  - `apps/iam-admin/src/api/request.ts`
  - `apps/iam-admin/src/api/core/auth.ts`
  - `apps/iam-admin/src/api/core/user.ts`
  - `apps/iam-admin/src/api/core/menu.ts`
  - `apps/iam-admin/src/api/core/index.ts`
  - `apps/iam-admin/src/store/auth.ts`
  - `apps/iam-admin/src/views/_core/authentication/*.vue`
  - `apps/iam-admin/vite.config.ts`
  - `apps/iam-admin/.env.development`
  - `apps/iam-admin/.env.production`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：无前端测试框架；不得新增任何测试文件/框架/配置
  - 其他模块 / 其他技术栈：`apps/file-admin/**`、`apps/sso/**`、`aspnet-core/**`、`fast-api/**`
  - `vendor/`、`node_modules/`、构建产物：`apps/iam-admin/vendor/**`（尤其是 `vendor/vben/**`）、`**/vendor/**`、`**/node_modules/**`、`**/dist/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`README.md`、`apps/README.md`、`apps/sso/README.MD`、`docs/**`（文档同步在 S-14）
  - 不属于本步骤所有权的管理页面/路由/API/locale（S-13 所有：`apps/iam-admin/src/router/routes/modules/iam.ts`、`src/api/iam/**`、`src/views/iam/**`、locale `page.json`）；不得修改 `apps/iam-admin/package.json`/`pnpm-lock.yaml`（不新增依赖）；不得修改 `vendor/vben` 任何文件
- **依赖与并行**：
  - 依赖步骤：S-7、S-10（后端 OAuth/令牌/登出端点与 SSO 登录页可用）
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S20、AC-S22、AC-S25（前端 401 接线部分）、AC-S26/AC-S27（`iam-admin` 前端部分）、AC-3/AC-4/AC-11/AC-12、FR-2/FR-3/FR-7/FR-8、FS-9/FS-11/FS-6、设计 §6.7/§6.8/§6.9。预期覆盖类型：**Static Analysis**（`oauth.ts` 使用 Web Crypto 生成 state/nonce/PKCE S256 并保存 pending、回调先 `history.replaceState` 去除 code/state、校验 state/过期/redirect_uri、token 端点 form-urlencoded 调用、id_token 解码与 iss/aud/exp/iat/token_use/nonce/at_hash 校验、UserInfo 映射 `roles: []`、原始 id_token 不持久化、token 不写入 URL；守卫/request.ts 401 重授权与 10 秒循环保护/`beginAuthorization`；登出调用 `/api/auth/logout` 带 Bearer+credentials、清理状态并跳 SSO；移除 `/auth/login`、`/auth/refresh`、`/auth/logout`、`/auth/codes`、`/user/info`、`/menu/all` mock 调用与 `refreshTokenApi`；无 `sso_token`；认证页无 `MOCK_USER_OPTIONS`/`123456`；Vite 无 Nitro mock/端口 5321/`/api` rewrite 且代理到 `IAM_BACKEND_URL` 默认 5000；env 配置正确、无 client secret/签名密钥；`vendor/vben` 无改动）；**Build Verification**（`apps/iam-admin` 根目录 `corepack pnpm typecheck`、`corepack pnpm build`，现有命令）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收预期：后端 OAuth/授权码/JWT/id_token 服务端链路由 S-5/S-6/S-7 Integration Test 覆盖；前端接线/无 mock/id_token 校验由 Static Analysis + Build Verification 覆盖；真实浏览器渲染/深链导航/点击/登录态流转存在 Gate 4 已接受缺口，测试用例阶段如实标注（`needs_input`/`BLOCKED`），不得伪造通过或人工替代。
  - 预期初始结果：Static Analysis 检查 red 基线预期 **fail**（当前 mock/sso_token/Nitro mock/refreshTokenApi 等存在，具体检查由 manifest 定义），green/final 必须 **pass**；Build Verification red 基线预期 **pass**（现有 `apps/iam-admin` 可构建，基线记录），green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Static Analysis / Build Verification 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义；前端命令须在 `apps/iam-admin` 根目录执行。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：`apps/iam-admin`（类型检查/构建命令必须在该应用根目录执行，遵循 ADR-0001；静态检查 cwd 由 manifest 定义）。计划命令来源见 `test-plan.md` §9（`corepack pnpm typecheck`、`corepack pnpm build`，现有命令）；不得虚构执行结果。
- **验收标准**：
  - [ ] 静态检查确认 `oauth.ts` 实现 PKCE S256/state/nonce/pending/回调清理/令牌交换/id_token 校验与 UserInfo 映射，`id_token` 与 access token 不进入 URL、原始 id_token 不持久化、无签名密钥/客户端密钥（AC-S20/S22/S28、设计 §6.7/§6.9）
  - [ ] 守卫无 token 访问受保护页面（含 hash 深链）使用 `beginAuthorization(to.fullPath)` 跳授权端点；`/auth/*` 由 SSO 统一处理；不再使用 `sso_token` 或动态 `redirect_uri` 深链；保留深链 `returnTo` 恢复（AC-S20、设计 §6.7）
  - [ ] `request.ts` 移除刷新令牌逻辑且错误提取兼容包装/OAuth；401 清理本地 token/用户信息并重新授权（有效会话自动续期、失效回 SSO），10 秒循环保护与 bootstrap 抑制有效（AC-S27、设计 §6.7/§6.8）
  - [ ] 登出调用 `POST /api/auth/logout`（Bearer + credentials）并清理本地 store/token/pending/重授权标记，跳转 SSO 登录页的新授权地址；再次访问需重新认证；无 SLO/刷新令牌（AC-S26/S27、设计 §6.7）
  - [ ] 移除 `/auth/login`、`/auth/refresh`、`/auth/logout`、`/auth/codes`、`/user/info`、`/menu/all` mock 依赖、`refreshTokenApi`、`MOCK_USER_OPTIONS`/`123456` 与 Nitro mock 配置/端口/路径重写；环境变量/代理指向真实 IAM（`IAM_BACKEND_URL` 默认 5000，无 `/api` 重写）；`vendor/vben` 无改动（AC-S22/S25、设计 §6.7）
  - [ ] `apps/iam-admin` 根目录 `corepack pnpm typecheck` 与 `corepack pnpm build` 退出码 0；构建产物无 mock 实现/写死账号/密钥；端口 5666 保持（AC-S12/S22）
  - [ ] 后端服务端链路由 S-5/S-6/S-7 Integration Test 覆盖；真实浏览器 UI 缺口如实记录
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹（无测试文件记 `N/A`）
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（含浏览器 UI 缺口）如实记录
- **不涉及范围**：
  - 不修改 `apps/file-admin`/`apps/sso`、不实现用户/应用管理页面（S-13）、不修改 `vendor/vben`、不新增前端测试框架/E2E、不修改文档/历史记录/ADR、不引入新依赖、不实现刷新令牌/SLO/发现文档/同意页、不删除 Vben 自带本地登录页。

### S-12 `apps/file-admin` 真实 OAuth 认证、登出与 401 处理

- **目标**：按设计 §6.7 将 `apps/file-admin` 从 mock 认证切换为真实 OAuth2/OIDC 授权码 + PKCE(S256) + state + nonce 流程，与 S-11 相同模式但使用 `file-admin` 客户端配置：新增 `src/utils/oauth.ts` 提供 `beginAuthorization(returnTo)` 与 `handleAuthorizationCallback()`（Web Crypto 生成 256-bit state/nonce、base64url `code_verifier` + `S256` challenge；应用命名空间 `sessionStorage` 单条 pending，如 `nexus:file-admin:oauth-pending`；回调先 `history.replaceState` 去除 `code`/`state`；校验 `state` 一致、未超 10 分钟、`redirect_uri` 与 `VITE_IAM_REDIRECT_URI` 一致；以 `fetch('/api/oauth/token', POST, form-urlencoded)`（不走 Vben 拦截器）提交 `grant_type=authorization_code`/`code`/`redirect_uri`/`client_id`/`code_verifier`；校验 `id_token` 的 base64url/JSON 结构、`iss` 等于 `VITE_IAM_ISSUER`、`aud` 等于 `VITE_IAM_CLIENT_ID`、`exp`/`iat` 有效、`token_use="id"`、`nonce` 与 pending 一致，并用 Web Crypto 校验 `at_hash` 与 `access_token` 匹配；映射 Vben `UserInfo`（`userId=sub`、`username=preferred_username`、`realName=name`、`roles: []`）；原始 `id_token` 解码后丢弃；写入 access token/codes/userInfo、清理 pending 并仅恢复站内 `returnTo`；失败清理 pending/本地状态并以 `error=oauth_failed` 跳转 SSO 登录页（带新授权地址 `return_to`）且不循环）；路由守卫无 token 访问受保护页面（含 hash 深链）调用 `beginAuthorization(to.fullPath)` 跳授权端点，`/auth/*` 由 SSO 负责、有 token 访问 `/auth/*` 跳首页，不使用 `sso_token` 或动态深链 `redirect_uri`；`src/api/request.ts` 移除 `refreshTokenApi`/刷新逻辑，错误提取兼容 `responseData?.message ?? responseData?.error?.message ?? responseData?.error ?? fallback`，401 清理本地 token/用户信息但不删除 SSO 会话，有效会话自动重新 `beginAuthorization(当前站内路径)`、失效由授权端点 302 登录页，10 秒循环保护与 bootstrap 抑制并发 401 重复跳转；登出调用 `POST /api/auth/logout`（Bearer + `credentials: 'include'`，失败不阻塞）、清理所有本地 store/token/pending/重授权标记并整页跳 `${VITE_SSO_LOGIN_URL}?return_to=<encoded 新授权地址>`；移除 `src/api/core/{auth,user,menu}.ts` 的 `/auth/login`、`/auth/refresh`、`/auth/logout`、`/auth/codes`、`/user/info`、`/menu/all` mock 依赖以及认证页面 `MOCK_USER_OPTIONS`/写死密码 `123456`；`vite.config.ts` 移除 Nitro mock 选项/端口 5322 与 `/api` 重写，增加 `/api` 代理到 `IAM_BACKEND_URL`（默认 `http://localhost:5000`，不重写 `/api`）；`.env.development`/`.env.production` 配置 `VITE_PORT=5667`、`VITE_GLOB_API_URL=/api`、`VITE_ROUTER_HISTORY=hash`、`VITE_NITRO_MOCK=false`、`VITE_SSO_LOGIN_URL=http://localhost:5668/login`、`VITE_IAM_ISSUER=http://localhost:5000`、`VITE_IAM_CLIENT_ID=file-admin`、`VITE_IAM_REDIRECT_URI=http://localhost:5667/`（无 secret）；保留 `file-admin` 既有文件业务路由/页面/功能不回归。
- **上游映射**：FR-2、FR-3、FR-7、FR-8、FR-9（401 重新认证接线）；AC-3、AC-4、AC-11、AC-12、AC-10（前端 401 进入重新认证部分）；FS-9、FS-11、FS-6（前端 401 处理）；Spec §2.2.8、§2.2.10、§2.4、AC-S21、AC-S22、AC-S25（前端 401/组件约定部分）、AC-S26/AC-S27（`file-admin` 前端部分）；设计 §6.1（`file-admin`）、§6.7、§6.8、§6.9。
- **技术栈**：vue
- **产品文件所有权**：
  - `apps/file-admin/src/utils/oauth.ts`（新增）
  - `apps/file-admin/src/utils/sso.ts`（删除/替换）
  - `apps/file-admin/src/bootstrap.ts`
  - `apps/file-admin/src/router/guard.ts`
  - `apps/file-admin/src/api/request.ts`
  - `apps/file-admin/src/api/core/auth.ts`
  - `apps/file-admin/src/api/core/user.ts`
  - `apps/file-admin/src/api/core/menu.ts`
  - `apps/file-admin/src/api/core/index.ts`
  - `apps/file-admin/src/store/auth.ts`
  - `apps/file-admin/src/views/_core/authentication/*.vue`
  - `apps/file-admin/vite.config.ts`
  - `apps/file-admin/.env.development`
  - `apps/file-admin/.env.production`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：无前端测试框架；不得新增任何测试文件/框架/配置
  - 其他模块 / 其他技术栈：`apps/iam-admin/**`、`apps/sso/**`、`aspnet-core/**`、`fast-api/**`
  - `vendor/`、`node_modules/`、构建产物：`apps/file-admin/vendor/**`（尤其是 `vendor/vben/**`）、`**/vendor/**`、`**/node_modules/**`、`**/dist/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`README.md`、`apps/README.md`、`apps/sso/README.MD`、`docs/**`（文档同步在 S-14）
  - `file-admin` 既有的文件业务页面/路由/API/locale 不得做与本步骤无关的修改；不修改 `apps/file-admin/package.json`/`pnpm-lock.yaml`（不新增依赖）；不修改 `vendor/vben`
- **依赖与并行**：
  - 依赖步骤：S-7、S-10（后端 OAuth/令牌/登出端点与 SSO 登录页可用）
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S21、AC-S22、AC-S25（前端 401 接线部分）、AC-S26/AC-S27（`file-admin` 前端部分）、AC-3/AC-4/AC-11/AC-12、FR-2/FR-3/FR-7/FR-8、FS-9/FS-11、设计 §6.7/§6.8/§6.9。预期覆盖类型：**Static Analysis**（与 S-11 同类检查针对 `apps/file-admin`：`oauth.ts` Web Crypto PKCE/state/nonce/pending/回调清理/token 交换/id_token 校验/UserInfo 映射/不持久化原始 id_token/token 不入 URL；守卫与 `request.ts` 401 重授权/10 秒循环保护/错误提取/移除刷新令牌；登出带 Bearer+credentials 并清理状态跳 SSO；移除 `/auth/login`、`/auth/refresh`、`/auth/logout`、`/auth/codes`、`/user/info`、`/menu/all` mock 调用与 `MOCK_USER_OPTIONS`/`123456`；Vite 无 Nitro mock/端口 5322/`/api` rewrite、代理到 `IAM_BACKEND_URL` 默认 5000；env 配置 `VITE_PORT=5667`、`VITE_IAM_CLIENT_ID=file-admin`、`VITE_IAM_REDIRECT_URI=http://localhost:5667/`、无 secret；`vendor/vben` 无改动）；**Build Verification**（`apps/file-admin` 根目录 `corepack pnpm typecheck`、`corepack pnpm build`，现有命令）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收预期：服务端链路依赖 S-5/S-6/S-7 Integration Test；前端接线由 Static Analysis + Build Verification 覆盖；真实浏览器渲染/点击/深链/401 交互缺口为 Gate 4 已接受缺口，测试用例阶段如实标注（`needs_input`/`BLOCKED`），不得伪造通过或人工替代。
  - 预期初始结果：Static Analysis 检查 red 基线预期 **fail**（当前 mock/sso_token/Nitro mock/refreshTokenApi 等存在，具体检查由 manifest 定义），green/final 必须 **pass**；Build Verification red 基线预期 **pass**（现有 `apps/file-admin` 可构建，基线记录），green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Static Analysis / Build Verification 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义；前端命令须在 `apps/file-admin` 根目录执行。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：`apps/file-admin`（类型检查/构建命令必须在该应用根目录执行，遵循 ADR-0001；静态检查 cwd 由 manifest 定义）。计划命令来源见 `test-plan.md` §9（`corepack pnpm typecheck`、`corepack pnpm build`，现有命令）；不得虚构执行结果。
- **验收标准**：
  - [ ] 静态检查确认 `apps/file-admin` 实现与 `iam-admin` 同构的真实 OAuth/PKCE/id_token 校验/401/登出流程；无 `sso_token`、无刷新令牌、access token/id_token 不进入 URL（AC-S20/S21/S22/S27、设计 §6.7/§6.9）
  - [ ] 无 token 访问受保护页面（含 hash 深链）跳授权端点并保留站内 `returnTo` 恢复；`/auth/*` 由 SSO 处理；401 清理本地状态并自动续期/回 SSO；10 秒循环保护与 bootstrap 抑制有效（AC-S20/S27、设计 §6.7/§6.8）
  - [ ] 登出调用 `POST /api/auth/logout`（Bearer + credentials）、清理本地状态并跳 SSO 新授权地址；再次访问需重新认证（AC-S26/S27）
  - [ ] 移除 mock API 调用、`MOCK_USER_OPTIONS`/`123456`、Nitro mock 配置/端口 5322/`/api` rewrite；`/api` 代理到 `IAM_BACKEND_URL` 默认 5000；环境变量 `VITE_IAM_CLIENT_ID=file-admin`、`VITE_IAM_REDIRECT_URI=http://localhost:5667/`、`VITE_PORT=5667`，无密钥；`vendor/vben` 无改动（AC-S21/S22/S25、设计 §6.7）
  - [ ] `apps/file-admin` 根目录 `corepack pnpm typecheck` 与 `corepack pnpm build` 退出码 0；`file-admin` 既有业务路由/页面/功能不回归；构建产物无 mock 实现/写死账号/密钥（AC-S12/S22）
  - [ ] 后端服务端链路由 S-5/S-6/S-7 Integration Test 覆盖；真实浏览器 UI 缺口如实记录
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹（无测试文件记 `N/A`）
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（含浏览器 UI 缺口）如实记录
- **不涉及范围**：
  - 不修改 `apps/iam-admin`/`apps/sso`、不实现管理页面/文件业务改动、不修改 `vendor/vben`、不新增前端测试框架/E2E、不修改文档/历史记录/ADR、不引入新依赖、不实现刷新令牌/SLO/发现文档/同意页、不删除 Vben 自带本地登录页、不实现跨应用 SLO。

### S-13 `apps/iam-admin` 用户管理与应用管理页面

- **目标**：按设计 §6.7 / §6.5 / Spec §2.2.9 在 `apps/iam-admin` 新增用户管理（`/iam/users`）与应用管理（`/iam/apps`）页面并接入 S-8/S-9 真实 API：新增路由模块 `src/router/routes/modules/iam.ts`（按 Vben 约定导出路由数组，`component` 使用布局/视图，`meta` 使用 `$t(...)` 标题，无 `roles`/`authority` 权限限制元数据，任何已登录用户可访问，保留既有 dashboard/演示路由）；新增 `src/api/iam/users.ts` 与 `src/api/iam/apps.ts`（使用 Vben `requestClient`/`baseURL` 指向 `/api`，路径与字段对齐 API 契约与 S-8/S-9：用户 `GET/POST /api/users`、`GET/PUT/DELETE /api/users/{id}`、`POST /api/users/{id}/password`，返回 `{code,message,data,errors?}`，分页 `{items,total,page,pageSize}`；应用 `GET/POST /api/apps`、`GET/PUT/DELETE /api/apps/{id}`），按需更新 `src/api/index.ts` 导出；新增 `src/views/iam/users/**` 与 `src/views/iam/apps/**` 页面（Ant Design Vue + Vben 既有组件规范，无新增 UI 依赖）：用户页支持关键字搜索/查询/重置、分页、表格列（用户名、显示名、启用状态、创建/更新时间、操作）、新增弹窗（用户名、显示名、密码、启用状态，前端校验与后端一致：用户名正则与长度、显示名 1～64、密码 8～128 含字母+数字、必填）、编辑弹窗（仅显示名、启用状态；用户名只读）、重置密码弹窗（新密码输入，不显示旧密码）、删除确认；应用页支持关键字搜索（名称/编码）/查询/重置、分页、表格列（名称、编码、URL、描述、创建/更新时间、操作）、新增/编辑弹窗（名称、编码、URL、描述；编码创建后可编辑但不重复校验；URL 为 http/https 绝对地址）、删除确认；前端与后端校验一致并展示后端 400/409/404/401 错误的可读 `message`/字段 `errors`，成功后刷新列表；不提供 OAuth 客户端/回跳白名单/登录开关/授权关系界面，不显示密码/哈希；多语言键添加到 `src/locales/langs/zh-CN/page.json` 与 `src/locales/langs/en-US/page.json`（不修改其他既有键）。
- **上游映射**：FR-5、FR-6、FR-7、FR-9、FR-4（仅管理页面，不涉及 OAuth 配置）；AC-6、AC-7、AC-10、AC-12；FS-10、FS-2/FS-6/FS-7（前端页面部分）；Spec §2.2.9、§2.3、§2.4、AC-S23、AC-S24、AC-S25（页面静态/401 交互接线）、AC-S9（无 OAuth 配置界面）、AC-S17；设计 §6.4（管理页面 API 约定引用）、§6.5、§6.6（管理页面不回显/不管理 OAuth 客户端与白名单）、§6.7（管理页面）、§6.8、§6.9。
- **技术栈**：vue
- **产品文件所有权**：
  - `apps/iam-admin/src/router/routes/modules/iam.ts`（新增）
  - `apps/iam-admin/src/api/iam/**`（新增 `users.ts`、`apps.ts` 等）
  - `apps/iam-admin/src/views/iam/**`（新增用户管理/应用管理页面与组件）
  - `apps/iam-admin/src/api/index.ts`（仅在需要导出 iam API 模块时允许）
  - `apps/iam-admin/src/locales/langs/zh-CN/page.json`
  - `apps/iam-admin/src/locales/langs/en-US/page.json`
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：无前端测试框架；不得新增任何测试文件/框架/配置
  - 其他模块 / 其他技术栈：`apps/file-admin/**`、`apps/sso/**`、`aspnet-core/**`、`fast-api/**`
  - `vendor/`、`node_modules/`、构建产物：`apps/iam-admin/vendor/**`（尤其是 `vendor/vben/**`）、`**/vendor/**`、`**/node_modules/**`、`**/dist/**`
  - 既有历史文档、变更记录、ADR、当前有效文档：`README.md`、`apps/README.md`、`apps/sso/README.MD`、`docs/**`（文档同步在 S-14）
  - S-11 所有权的认证文件（`oauth.ts`、`sso.ts`、`bootstrap.ts`、`guard.ts`、`request.ts`、`api/core/**`、`store/auth.ts`、认证页、`vite.config.ts`、env 文件）不得修改；不修改 `apps/iam-admin/package.json`/`pnpm-lock.yaml`（不新增依赖）；不新增角色/权限控制、不新增 OAuth 配置/白名单界面
- **依赖与并行**：
  - 依赖步骤：S-8、S-9、S-11
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S23、AC-S24、AC-S25（页面与 401 接线部分）、AC-S9（无 OAuth 配置界面部分）、AC-S17（前端表单校验/错误展示部分）、AC-6/AC-7/AC-10/AC-12、FR-5/FR-6/FR-7/FR-9、FS-10、设计 §6.7/§6.5/§6.8。预期覆盖类型：**Static Analysis**（路由 `/iam/users`、`/iam/apps` 存在于路由模块且无角色/权限元数据、组件存在、使用 `requestClient` 调用 `/api/users*`/`/api/apps*` 契约路径与字段、用户/应用表单字段与校验规则存在、重置密码不显示旧密码/密码不回显、删除确认、i18n 键存在、页面不包含 OAuth 客户端/白名单/授权关系配置界面、无新依赖）；**Build Verification**（`apps/iam-admin` 根目录 `corepack pnpm typecheck`、`corepack pnpm build`，现有命令）。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收预期：后端用户/应用 CRUD、校验/错误码/分页与权限语义由 S-8/S-9 Integration Test 覆盖；前端 401/重认证由 S-11 Static Analysis + 后端 Integration 覆盖；页面真实浏览器渲染/点击/表单交互存在 Gate 4 已接受缺口，测试用例阶段如实标注（`needs_input`/`BLOCKED`），不得伪造通过或人工替代。
  - 预期初始结果：Static Analysis 检查 red 基线预期 **fail**（当前管理路由/页面/API 不存在，具体检查由 manifest 定义），green/final 必须 **pass**；Build Verification red 基线预期 **pass**（当前 `apps/iam-admin` 可构建，基线记录），green/final 必须 **pass**；回归用例（如适用）red 预期 pass。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Static Analysis / Build Verification 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义；前端命令须在 `apps/iam-admin` 根目录执行。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：`apps/iam-admin`（类型检查/构建命令必须在该应用根目录执行，遵循 ADR-0001；静态检查 cwd 由 manifest 定义）。计划命令来源见 `test-plan.md` §9（`corepack pnpm typecheck`、`corepack pnpm build`，现有命令）；不得虚构执行结果。
- **验收标准**：
  - [ ] 路由 `/iam/users` 与 `/iam/apps` 可访问（任何已登录用户，无角色/权限限制），保留既有路由页面不回归；页面组件与 i18n 文案完整（AC-S23/S24、设计 §6.7）
  - [ ] 用户管理页覆盖列表/检索/分页/新增/编辑（显示名、启用）/重置密码/删除，字段与校验与后端 S-8 一致，展示后端 400/409/404 可读错误，成功刷新列表，不显示密码/哈希、旧密码不可见（AC-S23/S25、设计 §6.5/§6.7）
  - [ ] 应用管理页覆盖列表/检索/分页/新增/编辑/删除，字段与校验与后端 S-9 一致（名称、编码、URL、描述），展示后端错误，成功刷新列表；不提供 OAuth 客户端/回跳白名单/登录开关/授权关系界面（AC-S24/S9、设计 §6.6/§6.7）
  - [ ] 静态检查确认 API 调用路径/字段对齐契约、表单字段与校验规则、无新增依赖/无角色元数据/无 OAuth 配置界面、`vendor/vben` 无改动（AC-S23/S24/S25）
  - [ ] `apps/iam-admin` 根目录 `corepack pnpm typecheck` 与 `corepack pnpm build` 退出码 0；构建产物无 mock/写死账号/密钥（AC-S12/S22）
  - [ ] 后端用户/应用 API 行为由 S-8/S-9 Integration Test 覆盖；真实浏览器页面交互缺口如实记录
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹（无测试文件记 `N/A`）
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`
  - 类型检查/构建自检结果仅作参考，不是正式测试证据；未验证项及原因（含浏览器 UI 缺口）如实记录
- **不涉及范围**：
  - 不修改认证/OAuth 基础代码、不修改 `apps/file-admin`/`apps/sso`、不修改 `vendor/vben`、不新增前端测试框架/E2E、不修改文档/历史记录/ADR、不引入新依赖、不实现角色/权限/授权关系、不实现 OAuth 客户端/白名单配置、不修改后端接口、不实现刷新令牌/SLO。

### S-14 配置/运行说明与受影响当前有效文档同步

- **目标**：按设计 §6.10 与 Spec §3/§5 同步受影响当前有效文档与运行/配置说明（由主 Skill 执行本 `docs` 步骤）：新增 `docs/modules/iam/design.md`（IAM 模块职责与边界、后端工程/分层与启动、SQLite 数据模型/迁移/种子、登录与 OAuth/OIDC 端点与令牌/撤销模型、配置项与开发默认值、运行/迁移/种子/测试入口、与前端解耦及不涉及范围）；更新 `docs/architecture/overview.md`、`docs/architecture/module-boundaries.md`、`docs/architecture/technology-stack.md`（真实 IAM 组件、前后端边界、技术栈与测试工程）；更新根 `README.md`、`apps/README.md`、`apps/sso/README.MD` 与新增 `aspnet-core/README.md`（启动顺序：先后端 `http://localhost:5000` 再前端；各应用端口、`/api` 代理与 `IAM_BACKEND_URL`、SSO 登录页 `return_to` 流程、环境变量、IAM 开发默认配置与仅开发环境默认管理员账号提示/生产必须覆盖密钥与密码、SQLite 文件位置与重置方式、类型检查/构建命令、默认应用 `iam-admin`/`file-admin`、无刷新令牌/SLO/发现/同意页）；同步 `docs/modules/frontend/design.md` 与 `docs/modules/frontend/features/sso-login/{requirements.md,design.md,test-plan.md,api-contract.yaml}` 为真实 IAM 登录/授权码+PKCE 流程/接口与测试策略（移除 mock 描述；保留长期文档结构）；文档需如实标注开发默认值（如 `admin / Admin@123456` 仅开发环境）、移除旧 mock 账号（如 `admin / 123456`）与 mock 流程描述、链接使用相对路径且有效、遵循中文 Markdown 约定；不修改历史变更记录、ADR、已批准的变更级上游文档（变更记录 §2～§4/§6、features、spec、API 契约、test-plan 的审批版本）与 State。
- **上游映射**：FR-7、FR-10；AC-13；FS-12（及 FS-2/FS-3/FS-4/FS-5/FS-6/FS-7/FS-8/FS-9/FS-10/FS-11 的文档同步收尾）；Spec §2.2.11、§3、§5、AC-S28（文档中开发默认标注与无生产密钥部分）、AC-S29；设计 §6.6、§6.9、§6.10；变更记录 §6.10。
- **技术栈**：docs
- **产品文件所有权**：
  - `docs/modules/iam/design.md`（新增）
  - `docs/architecture/overview.md`
  - `docs/architecture/module-boundaries.md`
  - `docs/architecture/technology-stack.md`
  - `docs/modules/frontend/design.md`
  - `docs/modules/frontend/features/sso-login/requirements.md`
  - `docs/modules/frontend/features/sso-login/design.md`
  - `docs/modules/frontend/features/sso-login/test-plan.md`
  - `docs/modules/frontend/features/sso-login/api-contract.yaml`
  - `README.md`
  - `apps/README.md`
  - `apps/sso/README.MD`
  - `aspnet-core/README.md`（新增）
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：不适用于 docs 步骤；不得修改测试用例/测试代码/manifest
  - 产品代码与其他技术栈：`aspnet-core/**`（除新增 `aspnet-core/README.md`）、`apps/**`（除 `apps/README.md`、`apps/sso/README.MD`）、`fast-api/**`
  - 历史与已批准上游文档：`docs/architecture/changes/**`（含 `ARCH-CHG-0001`～`ARCH-CHG-0008`、`0009` 的 features/spec/design/api-contract/test-plan/plan/change record）、`docs/modules/**/changes/**`、`docs/architecture/decisions/**`（含 ADR-0001/0002）、`docs/modules/*/features/*/changes/**`
  - State：`.claude/workflow/state/**`；其他与本变更无关的当前有效文档；不得删除历史记录或改写审批状态
- **依赖与并行**：
  - 依赖步骤：S-1～S-13
  - 并行组：-（仅作依赖信息，本版本串行）
- **测试类型与预期（四类）**：
  - 覆盖：AC-S28（文档开发默认标注/无生产密钥部分）、AC-S29、AC-13、FR-7/FR-10、FS-12、设计 §6.10。预期覆盖类型：**Static Analysis**（文档存在且非空；包含真实 IAM 流程/端点/配置项/端口/开发默认值及仅开发环境提示；无旧 mock 描述/`admin / 123456`/`/api/sso/login`/`jsonwebtoken`/`SSO_JWT_SECRET` 等残留；Markdown 相对链接有效、必要章节与关联文档存在；未修改历史变更记录/ADR/已批准上游文档/State）；不适用 Unit/Integration/Build Verification。具体 TC ID 与 profile 由后续 `test-case-design-agent`/manifest 编号。
  - 行为验收预期：文档同步的正确性由本步骤 Static Analysis 检查验证；产品行为由 S-1～S-13 的 Unit/Integration Test 覆盖；不预填 TC ID。
  - 预期初始结果：Static Analysis 检查 red 基线预期 **fail**（当前相关文档缺失或仍描述 mock，具体检查由 manifest 定义），green/final 必须 **pass**；无 Unit/Integration/Build Verification 预期。
  - 本步骤 red profile（由 manifest 定义）：待创建；green/final profile 同样引用待创建 manifest。
  - 检查型基线说明：Static Analysis 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义。
- **验证方式**：
  - 引用待创建 manifest 中的 green/final profile（Gate 5 冻结），不在此重复定义 argv。
  - 工作目录：仓库根目录（`.`）。由主 Skill 执行 `docs` 步骤（写入文档），`test-case-execution-agent` 通过 runner/reducer 独立运行 Static Analysis green/final 检查；不得虚构执行结果。
- **验收标准**：
  - [ ] `docs/modules/iam/design.md` 与 `aspnet-core/README.md` 新增且内容完整；`docs/architecture/*`、`docs/modules/frontend/**`、根 `README.md`、`apps/README.md`、`apps/sso/README.MD` 已同步为真实 IAM 登录/授权/管理/配置/运行说明（AC-S29/AC-13、设计 §6.10）
  - [ ] 文档包含端点、环境变量/配置项与开发默认值并明确标注仅开发环境、生产密钥与密码必须覆盖；SQLite 路径/迁移/种子/重置说明；启动顺序（先后端 5000 再前端）与端口/代理；无刷新令牌/SLO/发现/同意页说明（FR-7/FR-10、Spec §2.4）
  - [ ] 文档无 mock 残留（`admin / 123456`、`/api/sso/login`、`jsonwebtoken`、`SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST` 等所在旧说明已更新为真实流程或移除）、无生产密钥/令牌；相对链接有效；保持中文 Markdown 结构与「关联文档」（AC-S28/S29、FS-12）
  - [ ] 历史变更记录、ADR-0001/0002、已批准变更级上游文档与 State 未被修改；历史记录保留（AC-13、变更记录 §6.10）
  - [ ] `test-case-execution-agent` 通过 runner/reducer 产出 green/final 证据：Static Analysis 通过，无未验证/阻塞项（或如实记录）
- **证据要求**：
  - 待创建 manifest 的 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹（无测试文件记 `N/A`）
  - `test-case-execution-agent` 独立执行的 green/final summary 与 `final_result_sha256`；文档变更 diff/校验摘要（如 manifest 定义）
  - 未验证项及原因（如有）如实记录
- **不涉及范围**：
  - 不修改产品代码、测试代码/用例/夹具/配置、State、历史变更记录、ADR、已批准变更级上游文档；不实现新功能、不新增目录体系；不改写无关当前有效文档；不实现业务行为变更。

## 5. 执行顺序与并行策略

- **依赖图（按逻辑批次）**：
  - 批次 1：S-1
  - 批次 2：S-2（依赖 S-1）
  - 批次 3：S-3（依赖 S-2）
  - 批次 4：S-4（依赖 S-3）
  - 批次 5：S-5（依赖 S-4）
  - 批次 6：S-6（依赖 S-5）
  - 批次 7：S-7、S-8、S-9、S-10（均仅依赖 S-1～S-6 中已满足项；S-8/S-9 另依赖 S-3 种子）
  - 批次 8：S-11、S-12（依赖 S-7、S-10；同时依赖 S-5/S-6 后端端点）
  - 批次 9：S-13（依赖 S-8、S-9、S-11）
  - 批次 10：S-14（依赖 S-1～S-13）
- **本版本执行策略**：全部步骤按 S-1 → S-2 → … → S-14 严格串行，每步按「测试实现（Unit/Integration cases 写测试；checks 只跑 red 基线）→ runner red profile → 产品实现 → runner green profile」收敛；并行组不用于红绿循环。上表批次仅表达逻辑依赖，不授权并行执行。
- **串行原因（构建目录、端口、数据库、共享状态、测试指纹）**：
  - 后端共享同一解决方案/工程与 NuGet 还原、共享临时 SQLite 文件与进程内 Host 配置，并行实施/测试会争用构建输出、数据文件与测试证据目录；
  - 前端三应用共享 `apps` 端口约定（5666/5667/5668）、Vite 代理目标（`http://localhost:5000`）与同一 SSO 登录页/后端，串行避免端口冲突与交互状态不一致；
  - 测试文件与证据由 `test-case-impl-agent` / `test-case-execution-agent` 独占并经 runner 串行写入 `.claude/workflow/evidence/ARCH-CHG-0009/`，避免证据与测试指纹并发冲突；
  - S-10 依赖 S-6 的登录/授权契约、S-11/S-12 依赖 S-7 登出与 S-10 SSO 登录页、S-13 依赖 S-8/S-9 API 与 S-11 认证基础、S-14 依赖全部产品实现完成，依赖链天然串行。
- **范围停止规则**：实现代理需要改动所有权之外的文件、测试文件、测试夹具/测试根、已批准上游文档或历史记录时，必须返回 `blocked`，不得自行扩大范围或修改其他步骤所有权文件；需要新依赖、新测试框架、新语义或上游文档缺口时返回 `blocked` / `needs_input`，由 Skill 处理。
- **`docs` 步骤**：S-14 由主对话 Skill 执行文档写入，`test-case-execution-agent` 通过 runner 独立执行批准的 `TC-SA-*` 静态一致性检查；不得由产品实现代理修改文档，也不得由 Skill 修改测试代码或测试证据。
- **测试实施契约独立性**：具体 `TC-*` 编号、red/green/final profile、adapter、artifact 与运行命令由待批准测试用例文档与 test-manifest 定义；本 Plan 不预填、不创建测试源码/夹具。

## 6. 回归与不回退

- **受影响的既有行为**：
  - `apps/iam-admin`（端口 5666）、`apps/file-admin`（端口 5667）、`apps/sso`（端口 5668）现有可构建状态、hash 路由/深链、既有 dashboard 与演示路由、`file-admin` 既有文件业务页面/API/locale、`apps/sso/index.html` 的 `Referrer-Policy: no-referrer` 与各应用 `vendor/vben` 私有副本；
  - 后端为全新工程（当前 `aspnet-core/` 无可构建 .NET 工程），不存在既有后端运行行为；新实现必须保持 SQLite 开发数据在进程重启后保留、迁移与种子幂等、应用清单 CRUD 不影响 OAuth 客户端/白名单/授权流程；
  - 现有 mock 登录行为（`apps/sso` mock、`apps/iam-admin`/`apps/file-admin` 的 `sso_token`/Nitro mock/refresh 调用/写死账号 `123456`）属于本变更有意替换对象，不要求回退兼容，但不得残留或被绕过（AC-S22）。
- **回归范围与预期（由后续测试用例文档映射到四类之一，覆盖意图标 `regression`）**：
  - 前端构建与类型检查：`apps/sso`、`apps/iam-admin`、`apps/file-admin` 各自根目录 `corepack pnpm typecheck` 与 `corepack pnpm build`（现状基线预期 pass），S-10～S-13 后仍 pass；
  - 静态不回退：既有路由/页面/`vendor/vben` 不被修改、端口与代理配置保持、无 mock 残留、`apps/sso` 无密钥/写死账号；既有深链 `returnTo` 恢复与 `/auth/*` 由 SSO 统一处理（AC-S20/S25/S26/S27）；
  - 后端 Integration Test 回归（S-2/S-3/S-5/S-6/S-7/S-9）：迁移/重启/幂等种子、重复登录/登出不残留会话、禁用/删除/重置后旧令牌失效且重新启用不复活、应用 CRUD 前后 authorize/token/白名单结果不变（AC-S9/S18、设计 §6.8）；
  - 当前仓库不存在前端单测/E2E 框架与既有后端测试；前端真实浏览器交互缺口为 Gate 4 已接受缺口，测试用例阶段如实标注，不伪造回归覆盖；
  - 无 .NET 既有测试基线；首次可运行基线为 S-1 建立后由 runner 记录。
- **不应发生的行为变化**：
  - 不得引入角色/权限/RBAC 限制或角色字段；不得实现刷新令牌、SLO、发现文档/JWKS、同意页、动态客户端注册、外部 IdP、非 SQLite 数据库；
  - 不得改变已批准令牌/撤销语义（access token 按用户 `TokenVersion`/用户状态/`iam_revoked_tokens` 即时撤销；登出仅撤销当前 jti 并删除 SSO 会话；其他应用令牌不因无 SLO 被撤销）；
  - 不得修改 `vendor/vben`、既有历史变更记录、ADR-0001/0002、已批准变更级上游文档与 State；不得引入新依赖/测试框架/新顶层目录；
  - 不得改写 `docs/modules/frontend/features/sso-login/**` 之外的无关当前有效文档或删除历史记录。
- **现有测试 / 检查基线**：
  - 前端：`apps/README.md` 与各应用现有脚本提供 `corepack pnpm typecheck`、`corepack pnpm build`；现状构建基线记录于 S-10～S-13 red 基线（Build Verification）；
  - 后端：当前 `aspnet-core/` 无可构建工程/无测试工程，`.NET` 命令在 S-1 前不可执行，不得虚构；S-1 后可用 `dotnet build aspnet-core/Nexus.Iam.sln` 与测试工程命令；
  - 静态检查：由后续 manifest 定义（需现有工具能力，无法执行时测试设计返回 `needs_input`/`BLOCKED`）。

## 7. 验证命令与证据汇总

- **工作目录**：
  - 后端 / 文档静态检查：仓库根目录 `/Users/pang/cc_project/nexus`（`.`）；
  - 前端类型检查/构建：分别在 `apps/sso`、`apps/iam-admin`、`apps/file-admin` 应用根目录执行（遵循 ADR-0001 与应用 README）。
- **red/green/final profile**：引用待创建 `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（Gate 5 冻结）中的 `red:<S-N>:*`、`green:<S-N>:*`、`final:*` profile ID 与预期，不重复定义 argv；具体 expected、adapter 与 artifact 由 manifest 定义。
- **测试用例执行入口**：仅通过 `.claude/workflow/tools/test-evidence/runner.py` + manifest + `reducer.py` 执行与裁决；引用待创建 `docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（不预填 TC ID 或 argv）。
- **类型检查 / 构建 / 集成检查（作为 Static Analysis / Build Verification / Integration check profile 或产品自检）**：
  - 后端命令（S-1 建立工程后适用；来源 `test-plan.md` §9，当前尚无工程，执行前不虚构结果）：
    - `dotnet build aspnet-core/Nexus.Iam.sln`（工作目录：仓库根）
    - `dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj`（工作目录：仓库根）
    - `dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`（工作目录：仓库根；Integration Test 使用临时 SQLite 文件并清理）
  - 前端命令（现有能力，工作目录为各应用根目录；来源 `apps/README.md` 与 `package.json`）：
    - `apps/sso`：`corepack pnpm typecheck`、`corepack pnpm build`
    - `apps/iam-admin`：`corepack pnpm typecheck`、`corepack pnpm build`
    - `apps/file-admin`：`corepack pnpm typecheck`、`corepack pnpm build`
  - 自定义静态检查（如 OAuth/用户/应用解耦、无 mock/无密钥、文档同步、`vendor/vben` 未改等）：由 `test-case-design-agent` 基于仓库现有工具能力定义到 manifest；若无法用现有四类能力验证须返回 `needs_input` / `BLOCKED`，不得降级为人工项或 `UNVERIFIED`。
  - 产品实现后的类型检查/构建自检仅作参考，不是正式测试证据；测试通过/失败只能来自 runner/reducer。
- **必须保留的证据**：
  - 每步 red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹（无测试文件记 `N/A`）；
  - 产品实现后执行代理的 `GREEN_OK` summary；final summary 与 `final_result_sha256`；
  - 证据目录 `.claude/workflow/evidence/ARCH-CHG-0009/` 由 runner 在运行时创建（Plan 不预创建，不手写哈希/PASS）；
  - 未验证/阻塞项及原因如实记录。

## 8. 回滚方案

- **回滚方式**：
  - 按 S-14 → S-13 → … → S-1 逆序回滚对应步骤的产物：删除新增产品文件/目录与步骤写入的文档；恢复被修改的既有前端文件、`package.json`/`pnpm-lock.yaml`、当前有效文档到变更前内容；删除新增 `aspnet-core/Nexus.Iam.sln`、`aspnet-core/modules/iam/**`、`aspnet-core/services/Nexus.Iam.HttpApi.Host/**` 及测试工程 `.csproj` 骨架；
  - 前端与后端应成组回滚，避免残留前端指向不存在后端或反向半套认证流程；测试源码/夹具由 `test-case-impl-agent` 按其所有权回滚，证据目录由流程按规则处理，不手工篡改证据；
  - 若已生成后端并运行过，删除本地开发 SQLite 文件 `data/nexus-iam.db`（以及 WAL/SHM 伴生文件，如存在）以重置为初始种子状态；无生产数据迁移，不涉及外部数据库回滚；
  - 不得修改历史变更记录、ADR-0001/0002、已批准变更级上游文档；回滚记录由 Skill/流程在 State 与变更记录中如实标注，不自行改写已批准内容。
- **回滚后需要恢复的行为 / 数据**：
  - 前端恢复为变更前现有 mock 构建可运行状态（`apps/sso`/`apps/iam-admin`/`apps/file-admin` 端口、路由与既有页面可构建）；
  - 删除本地 SQLite 开发库后重新部署/启动将重新执行迁移与幂等种子（默认应用 `iam-admin`/`file-admin` 与开发初始用户），需接受开发数据丢失；
  - 已签发令牌/会话在回滚后失效（后端删除）；浏览器中残留 token/pending 由用户清理或重新加载，不保留兼容层。
- **风险**：
  - 删除开发数据库将丢失本地测试数据，仅限开发环境（生产部署不涉及；本项目无生产数据库迁移）；
  - 半回滚导致前后端版本不匹配、登录不可用或端口/代理失效；应整组回滚并在回滚后执行受影响应用类型检查/构建自检；
  - 回滚不撤销对已验证证据、历史记录或 State 的流程性记录（由流程管理），不得以回滚为由改写历史。

## 9. 文档同步

| 文档 | 需要的更新 | 由谁完成 |
| --- | --- | --- |
| 变更记录 §8 / §10 / §11 | 本 Plan 创建后由 plan-agent 更新 §8 的 Plan 链接与「关联文档」Plan 状态为已就绪；§10 最终实施结果与 §11 由 Skill 在 `finalize` 时回填（当前保持未回填；不修改 §4 范围与已批准 §2～§7/§6 设计语义） | Skill（§8 Plan 链接由 plan-agent） |
| 当前有效 Feature 文档 | `docs/modules/iam/design.md`（新增）、`docs/modules/frontend/design.md`、`docs/modules/frontend/features/sso-login/{requirements.md,design.md,test-plan.md,api-contract.yaml}`、`docs/architecture/{overview.md,module-boundaries.md,technology-stack.md}`、`README.md`、`apps/README.md`、`apps/sso/README.MD`、`aspnet-core/README.md`（新增），均为 S-14 `docs` 步骤范围 | Skill（执行 S-14 `docs` 步骤；`test-case-execution-agent` 独立检查） |
| API 契约 | 变更级已批准 `0009-iam-sso-login-and-management.api-contract.yaml` 不修改；当前有效 Feature 契约 `docs/modules/frontend/features/sso-login/api-contract.yaml` 随 S-14 同步为真实 IAM 登录/授权/管理接口说明 | Skill（S-14 `docs` 步骤） |
| test-plan.md | 变更级已批准 `0009-iam-sso-login-and-management.test-plan.md` 不修改；当前有效 Feature 测试计划 `docs/modules/frontend/features/sso-login/test-plan.md` 随 S-14 同步为真实 IAM 策略 | Skill（S-14 `docs` 步骤；Full 如涉及长期测试计划语义变更由 tech-agent，但目前不修改已批准变更级 test-plan） |
| 历史记录 / ADR | 不修改既有历史变更记录（`ARCH-CHG-0001`～`0008`、`FUNC-CHG-*`）与 ADR-0001/0002；State 由 `state-agent` 维护，Plan 与产品代理不写入 | 不适用（保持只读；State 由 `state-agent`） |

> 说明：本 Plan 不修改已批准的 `features.md`、`spec.md`、变更记录 §2～§4 与 §6 设计方案；S-14 文档同步不得改写上述已批准变更级上游文档。

## 10. 不涉及范围

- 角色、权限、RBAC、管理员角色/权限字段、以角色作为访问控制依据、用户-应用授权关系或登录开关；
- 刷新令牌、令牌轮换/自动续期、跨应用 SLO 广播、令牌吊销列表查询 API、令牌自省端点（仅按设计实现 `iam_revoked_tokens` 即时撤销与登出当前 jti）、自动密钥轮换、RS256/JWKS、发现文档、同意页、动态客户端注册；
- 外部 IdP、LDAP/AD、第三方登录（微信/钉钉等）、多租户、用户自主注册、忘记密码/自助找回、邮箱/短信验证、MFA、账号锁定/验证码；
- 非 SQLite 数据库（PostgreSQL/MySQL/SQL Server 等）、Redis、消息队列、生产数据库迁移与数据迁移、旧 mock 数据导入/兼容；
- 应用清单与 OAuth 客户端配置/回跳白名单/会话/令牌/授权关系的耦合或统一管理界面/API、在管理页配置 OAuth 客户端或白名单；应用清单仅管理 `iam_apps`；
- `fast-api/` AI 服务、File 模块业务功能、其他模块/应用/网关/框架改动；跨模块公开契约变更；新顶层目录；`vendor/vben` 或 Vben 私有副本改动；
- 生产部署、容器化、CI/CD、HTTPS/TLS 证书、反向代理/网关配置、跨域生产 Cookie 配置（`Secure` 仅按配置项支持）、监控/审计系统集成、日志平台；
- 前端单元测试/E2E/浏览器自动化测试框架、测试代码/测试夹具/测试根、测试用例文档/manifest/证据的手工创建或伪造；
- 新增前端/后端依赖、依赖升级、包管理器切换、格式化、无关重构或性能优化、与本次认证/管理无关的页面/路由/locale 改动；
- 在 Plan 中创建 State、预填 TC ID/argv、修改已批准需求/功能拆分/Spec/技术设计/API 契约/变更级 test-plan/历史变更记录/ADR。

## 11. 关联文档

| 关系 | 路径 |
| --- | --- |
| 需求 / Spec | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4（Gate 1 已批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（AC-S1～AC-S29，Gate 3 已批准） |
| 上游文件（Lite 可选） | 不适用（Full） |
| 功能拆分（Full） | `docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（FS-1～FS-12，Gate 2 已批准） |
| 技术设计 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §6（Gate 4 已批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`（Gate 4 已批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`（Gate 4 已批准）；`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`（Gate 4 已批准） |
| 测试用例 | `docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（已产出，Gate 5 待批准） |
| 测试 manifest | `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（已产出，Gate 5 待批准；与测试用例同目录） |
| 变更记录 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` |
| 相关设计 / 测试计划 / API 契约 | `docs/modules/frontend/design.md`；`docs/modules/frontend/features/sso-login/{requirements.md,design.md,test-plan.md,api-contract.yaml}`；`docs/modules/iam/design.md`（S-14 新增）；`docs/architecture/decisions/0001-per-app-vben-vendoring.md`（遵循，不修改）；`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`（相关，不修改） |
| 当前有效文档（只读，S-14 同步） | `docs/architecture/{overview.md,module-boundaries.md,technology-stack.md}`；`README.md`；`apps/README.md`；`apps/sso/README.MD`；`aspnet-core/README.md`（S-14 新增） | 
