# 变更记录

## 1. 基本信息

- 变更编号：ARCH-CHG-0009
- 变更名称：IAM 真实登录与用户/应用管理（SSO OIDC 授权码）
- 变更类型：架构变更
- 当前状态：已完成
- 创建时间：2026-12-15
- 关联变更：
  - FUNC-CHG-0001（`docs/modules/frontend/features/sso-login/changes/0001-sso-mock-login.md`）：mock SSO 登录闭环；本次以真实 IAM/OAuth2/OIDC 流程替代其认证路径，不改写其历史正文。
  - ARCH-CHG-0001（`docs/architecture/changes/0001-frontend-apps-scaffold.md`）：前端应用工程搭建；本次在其之上接入真实后端。
- 关联架构决策（ADR）：ADR-0001（`docs/architecture/decisions/0001-per-app-vben-vendoring.md`，遵循且不修改）；新增 ADR-0002（`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`，已批准，Gate 4 重新评审）
- 变更落点：架构变更（`docs/architecture/changes/`）；不新建长期 Feature 目录，需求与范围写入本记录，功能拆分/Spec/Plan/测试用例使用同目录点号后缀文件（见「关联文档」）
- 涉及模块：IAM（新建 .NET/ABP 后端）、前端（`apps/sso`、`apps/iam-admin`、`apps/file-admin`）

## 2. 变更背景与原因

### 2.1 现状

- 仓库已具备三个前端应用（`apps/iam-admin`、`apps/file-admin`、`apps/sso`），但 SSO 登录闭环为本地开发 mock（FUNC-CHG-0001）：`apps/sso` 通过 dev-only `POST /api/sso/login` 校验写死账号并签发与 Vben mock 兼容的 JWT，经 URL `sso_token` 回跳 admin；admin 依赖 Vben Nitro mock 的 `/api/user/info`、`/api/auth/codes` 初始化用户态。
- `aspnet-core/` 仅含空的 `AGENTS.md`，无可构建工程；`docs/modules/iam/` 为空目录，无 IAM 模块设计与功能文档。
- `docs/architecture/overview.md`、`docs/architecture/module-boundaries.md`、`docs/architecture/technology-stack.md` 为空占位；`docs/modules/file/design.md` 为空占位。
- 当前不存在真实用户体系、登录认证、用户管理与平台接入应用管理能力，两个管理后台无法基于真实后端打开。

### 2.2 用户需求与人工澄清

用户需求原文（2026-12-15）：

> 实现nexus的登录功能。需要做到sso登录后，iam和文件系统都能打开。iam需要有应用管理、用户管理，应用是接入平台的应用，比如iam前端应用、文件系统前端应用，可在iam增删查改。用户管理也可在iam增删查改。

已确认的人工澄清（2026-12-15）：

1. 新建 .NET/ABP IAM 后端工程（`aspnet-core`），提供真实登录认证、用户管理 CRUD、应用管理 CRUD API，三个前端改为对接真实接口；
2. 数据存储采用 EF Core + SQLite；
3. SSO 与两个后台的认证采用完整 OAuth2/OIDC 授权码流程；
4. 应用管理仅维护平台接入应用清单（名称/编码/地址等 CRUD），不限制登录，SSO 回跳白名单独立配置。

补充确认的决策（2026-12-15，Gate 1 前人工澄清）：

5. **管理接口权限模型**：本期不做角色相关能力——用户模型不引入管理员标识/角色字段；用户管理、应用管理 API 仅要求已登录认证（未认证返回 401），任何已登录用户可访问；完整角色/权限体系（含管理员角色区分）明确不涉及，留待下一个需求。
6. **OAuth2/OIDC 客户端注册与 SSO 回跳白名单配置方式**：采用后端配置文件/环境变量独立维护，不提供管理界面，与应用管理清单完全解耦。
7. **初始用户账号与默认种子数据**：采用可配置初始化——首次初始化按配置/环境变量创建初始用户账号（用户名为配置项，密码可由配置/环境变量提供，开发默认值在文档说明；本期无角色区分），并预置 `iam-admin`、`file-admin` 两条默认应用记录；重复初始化幂等。
8. **OAuth2/OIDC 扩展范围**：核心授权码流程 + PKCE + state 防护 + 基本登出；令牌过期后重新授权；不包含刷新令牌、跨应用单点登出广播（SLO）、发现文档/同意页等扩展。

### 2.3 变更目标

- 建立真实 IAM 后端与认证能力，替换开发期 mock 登录闭环，使 SSO 登录后 `iam-admin` 与 `file-admin` 均能打开。
- 在 `iam-admin` 提供用户管理与平台接入应用清单管理（增删查改）。
- 建立可演进的 OAuth2/OIDC 授权码认证架构与独立回跳白名单配置，为后续模块接入提供统一认证基础。

## 3. 变更内容

### 3.1 变更概述

- 新增：`aspnet-core` 下的 .NET/ABP IAM 后端工程、EF Core + SQLite 持久化、真实登录认证与 OAuth2/OIDC 授权码流程、用户 CRUD API、应用清单 CRUD API、初始数据与相关配置。
- 修改：`apps/sso` 登录页对接真实 IAM；`apps/iam-admin`、`apps/file-admin` 认证链路改为真实 OAuth2/OIDC 授权码流程，替代 URL `sso_token` 与 Vben Nitro mock 登录态接口；`apps/iam-admin` 新增用户管理、应用管理页面与接口调用；前端环境变量/代理配置指向真实 IAM 后端。
- 移除/替代：开发期 mock 登录接口、写死 mock 账号与 URL 传递 token 的方式不再作为认证路径；生产构建不得包含 mock 登录实现与密钥。
- 保留：三个前端应用的启动方式、开发端口、hash 深链回跳、未登录跳转 SSO、登出/401 回 SSO 的行为，以及 `vendor/vben` 源码原样。

### 3.2 用户角色

- 平台用户（已登录用户）：通过 SSO 登录并访问 `iam-admin` / `file-admin` 的用户。本期不做角色区分，任何已登录用户均可访问用户管理与应用管理功能。
- 未登录用户：访问受保护应用时被引导至 SSO 登录页；调用用户/应用管理 API 返回 401。
- 开发者/运维：初始化、配置与启动 IAM 后端及独立回跳白名单，本地联调三个前端。

### 3.3 用户故事

- US-1：作为未登录用户，访问 `iam-admin` 或 `file-admin` 任意页面（含深链）时应被引导至 SSO 登录页；使用真实账号密码登录后回到原目标页面。
- US-2：作为已登录 SSO 的用户，能够打开 `iam-admin` 与 `file-admin`，无需为第二个应用重复输入账号密码。
- US-3：作为已登录用户，在 `iam-admin` 查看、检索、新增、编辑、删除用户，并可设置/重置用户密码与启用状态。
- US-4：作为已登录用户，在 `iam-admin` 查看、检索、新增、编辑、删除平台接入应用（名称、编码、地址等）。
- US-5：作为运维，可独立配置 SSO 回跳白名单（后端配置文件/环境变量）；对应用清单的增删改不影响登录授权与白名单。
- US-6：作为用户，登录失败时看到可读错误；登出或凭证失效后回到 SSO 重新认证，不出现白屏或跳转循环。
- US-7：作为开发者，可通过真实 IAM 接口完成联调与自动化验证，不依赖开发期 mock 账号或 mock 登录接口。

### 3.4 功能需求

#### FR-1 后端工程与数据持久化

- 在 `aspnet-core/` 下按仓库目录约定（`framework/`、`modules/iam/`、`services/` 等，具体落点由技术设计确定）建立可构建（`dotnet build` 通过）、可运行的 .NET/ABP IAM 后端工程，提供 HTTP API 服务。
- 使用 EF Core + SQLite 持久化 IAM 数据（至少包含用户与接入应用清单）；提供数据库初始化/迁移机制，应用重启后数据保留，重复初始化不破坏已有数据、不产生重复记录。
- 不新增仓库顶层目录；不引入 SQLite 之外的数据库。

#### FR-2 真实登录认证与 SSO 会话

- 用户登录凭据（用户名/密码）由 IAM 后端对照持久化用户数据校验；不再使用写死 mock 账号、前端签名或开发期 mock 登录接口作为认证来源。
- 登录成功后在 SSO 侧建立真实登录会话；同一 SSO 会话有效期内，用户打开 `iam-admin` 与 `file-admin` 均能完成授权并进入应用，无需重复输入账号密码。
- 登录失败（密码错误、用户不存在/禁用/已删除等）不建立会话，返回可读错误且不泄露敏感信息。
- SSO 会话失效或不存在时，访问受保护应用需重新登录。

#### FR-3 OAuth2/OIDC 授权码流程

- IAM 后端实现 OAuth2/OIDC 授权码流程：授权端点（未登录时引导至 SSO 登录页）、授权码签发与回调、令牌端点（授权码换取令牌）、用户信息端点，以及基本登出接口；接口路径、令牌格式与其他细节由 Spec/技术设计确定并写入 API 契约。
- OAuth2/OIDC 客户端注册由后端配置文件/环境变量独立维护，不提供管理界面，与应用管理清单完全解耦（见 FR-4）。
- `iam-admin` 与 `file-admin` 作为授权码客户端接入：未登录访问受保护页面时跳转授权流程；回调携带授权码；应用以授权码换取令牌并加载用户身份后进入目标页面（含 hash 深链）。
- 授权码一次性且短时效；重放、无效、过期或不属于该客户端的授权码换取令牌必须失败；非法 client 或 `redirect_uri` 不签发授权码。
- 授权流程必须包含 state 防 CSRF 与 SPA 客户端 PKCE 防护（其他安全细节由技术设计确认）；access token 不通过 URL 查询参数传递。
- 本期 OAuth2/OIDC 范围为：核心授权码流程 + PKCE + state 防护 + 基本登出；令牌过期后重新授权；不包含刷新令牌、跨应用单点登出广播（SLO）、发现文档、同意页等扩展（见 §2.2 第 8 条）。
- 令牌过期或失效后，受保护业务请求被拒绝（401），前端清理登录态并按 FR-8 处理。

#### FR-4 SSO 回跳白名单

- SSO 回跳白名单独立于应用管理清单配置，仅由 IAM/SSO 授权端点读取与校验；应用管理 CRUD 不维护、不修改白名单。
- OAuth2/OIDC 客户端注册与 SSO 回跳白名单均由后端配置文件/环境变量独立维护，不提供管理界面，与应用管理清单完全解耦（已确认，见 §2.2 第 6 条）。
- 仅接受白名单中登记的 `redirect_uri`（精确匹配；协议限 http/https；拒绝包含 userinfo 等混淆形式的 URL）；未登记或非法时返回 4xx、不签发授权码、不执行跳转。
- 白名单配置至少覆盖 `iam-admin`、`file-admin` 的开发访问地址；具体配置项格式与是否支持路径级配置由技术设计确定，且不通过应用管理界面维护。
- 对应用清单的增、删、改不影响白名单校验结果与 SSO 登录能力。

#### FR-5 用户管理

- 在 `iam-admin` 提供用户管理页面与 IAM 后端用户 CRUD API：列表查询（至少支持分页与按用户名检索，具体条件设计确定）、新增、查看/编辑、删除。
- 用户核心字段至少包含用户名（唯一）、显示名、密码（可设置/重置）、启用状态；完整字段、必填校验、密码策略与删除/禁用规则在 Spec/技术设计确认。
- 新增用户可使用其用户名密码登录 SSO；用户名重复、必填项缺失、格式非法等返回明确错误，不产生部分写入。
- 禁用或删除用户后不能登录；其已有令牌/会话在后续受保护请求中被拒绝（具体失效时序由设计确定，验收以无法继续访问受保护接口为准）。
- 密码不得明文存储，不得在查询或错误响应中返回密码。
- 对不存在用户的操作返回明确错误（状态码由设计确定）。

#### FR-6 应用管理

- 在 `iam-admin` 提供应用管理页面与 IAM 后端应用 CRUD API：列表查询、新增、查看/编辑、删除。
- 应用用于维护平台接入应用清单（如 `iam-admin`、`file-admin` 前端应用）；核心字段至少包含名称、编码（唯一）、地址（URL），可选其他描述字段由设计补充；具备必填与格式校验，重复编码返回明确错误。
- 应用清单仅作为平台接入应用台账：新增、修改、删除应用不限制或开通用户登录，不改变 OAuth2/OIDC 客户端或授权关系，不改变 SSO 回跳白名单与已有授权流程。
- 初始提供 `iam-admin`、`file-admin` 两个默认应用记录（具体字段值由设计确定）。
- 对不存在应用的操作返回明确错误。

#### FR-7 前端对接真实 IAM

- `apps/sso` 保留统一登录页角色，对接 IAM 后端真实认证/授权接口；不再以开发期 `POST /api/sso/login` mock 作为认证来源，生产构建不得包含写死账号、mock 密钥或 mock 登录实现。
- `apps/iam-admin`、`apps/file-admin` 接入真实 OAuth2/OIDC 授权码流程与用户信息接口，移除对 Vben Nitro mock（`/api/user/info`、`/api/auth/codes`）与 URL `sso_token` 的认证依赖；保留未登录跳转 SSO、登录后回跳原地址（含 hash 深链）、登出/401 回 SSO 的用户行为。
- `apps/iam-admin` 增加用户管理、应用管理入口与页面，具备 FR-5、FR-6 的查询、新增、编辑、删除交互，调用真实 IAM API；继续遵循 Vben Admin v5 + Ant Design Vue 约定，不修改 `vendor/vben` 源码。
- `apps/file-admin` 在真实登录后正常打开并可访问既有功能；既有 file 功能页面与路由行为保持。
- 三个应用通过现有 `corepack pnpm typecheck` 与 `corepack pnpm build`；开发端口保持 5666/5667/5668；环境变量/代理配置指向真实 IAM 后端；客户端密钥等秘密不得进入前端产物。

#### FR-8 登出与认证失效处理

- 用户从 admin 登出时，调用 IAM 后端登出/撤销接口（具体机制由设计确定），清理当前应用登录态并回到 SSO 登录页；再次访问受保护页面需重新认证。
- 接口返回 401 或令牌过期时，应用清理本地登录态并重新进入授权/登录流程，不得出现白屏或跳转循环。
- SSO 登录会话退出后，新授权请求需要重新输入账号密码。跨应用单点登出广播（SLO）已确认不纳入本期（见 §2.2 第 8 条）。

#### FR-9 管理接口访问控制

- 用户管理、应用管理 API 要求已认证的 IAM 用户身份；未认证请求返回 401。
- 本期不做角色相关能力：用户模型不引入管理员标识/角色字段，任何已登录用户均可访问用户管理、应用管理 API 与页面；完整角色/权限体系（含管理员角色区分）不涉及，留待后续需求（见 §2.2 第 5 条）。
- 登录/授权/令牌/用户信息端点按 OAuth2/OIDC 规范允许匿名或按令牌访问，但必须完成凭据、参数与令牌校验。
- 访问控制不以应用清单记录为授权依据（与 FR-6 保持一致）。

#### FR-10 初始数据、配置与运行说明

- 提供可重复执行的初始化/种子机制：首次初始化按配置/环境变量创建可登录的初始用户账号（用户名为配置项，密码可由配置/环境变量提供，开发默认值在文档说明；本期无角色区分），并预置默认接入应用 `iam-admin`、`file-admin`；重复初始化幂等（见 §2.2 第 7 条）。
- IAM 后端配置可指定 SQLite 数据文件路径、OAuth2/OIDC 客户端配置、回跳白名单、服务监听地址等；敏感配置不写入前端，仓库内不得提交明文生产密钥（开发默认值/示例配置需明确标注）。
- 补充后端构建、启动、数据库初始化、初始用户账号与前端配置说明（README/模块文档由设计/实施阶段同步），保持现有前端命令和端口约定可用。

### 3.5 非功能需求

- 安全：遵循 OAuth2/OIDC 安全实践（state 防 CSRF、PKCE、授权码一次性且短时效、`redirect_uri` 白名单精确匹配、密码哈希存储、令牌与密钥不写入日志、不暴露在前端产物或 URL）；管理接口需已登录认证（本期无角色区分）；对输入做校验。
- 兼容性：支持 Chrome/Edge 最新版本；保持 hash 路由深链往返；保持三个前端应用的启动命令与开发端口（5666/5667/5668）；三个应用保持独立安装与构建。
- 可维护与模块边界：IAM 后端遵循仓库 `aspnet-core` 布局与模块边界；跨模块/跨栈协作只依赖公开 API 契约，不直接引用内部实现；相关文档保持同步。
- 数据一致性与可用性：数据库唯一约束与 CRUD 原子性，校验失败不产生部分写入；SQLite 数据文件重启后持久保留；列表支持分页。
- 可测试性：后端 API 返回可区分、可自动验证的状态码与错误响应，具备自动化 Unit/Integration 测试条件（不新增范围外测试框架/工程）。
- 性能：面向平台内部管理场景，SQLite 与常规查询满足使用；不在本期引入额外缓存或分布式组件。
- 文档同步：实现完成后同步更新受影响的当前有效文档（模块设计、架构概览/边界/技术栈、SSO 功能文档、API 契约与测试计划）。

### 3.6 验收标准

- AC-1（FR-1、FR-10）：后端工程可构建（`dotnet build` 通过）并可启动；首次启动完成 SQLite 数据库初始化；重启后已有用户与应用数据保留；重复初始化不产生重复记录。
- AC-2（FR-1、FR-5、FR-6、FR-10）：初始化后存在按配置创建的、可登录的初始用户账号（本期无角色区分），以及默认接入应用 `iam-admin`、`file-admin`；重复初始化不产生重复账号或应用记录。
- AC-3（FR-2、FR-3、FR-7）：未登录访问 `iam-admin`（含深链）跳转 SSO；使用 IAM 中真实用户登录成功后回到原深链页面并正常渲染；URL 中不含 access token。
- AC-4（FR-2、FR-3、FR-7）：已登录 SSO 会话下打开 `file-admin`，无需再次输入账号密码即可通过授权码流程进入并打开目标页面；直接从 `file-admin` 未登录访问同样跳转 SSO 并可完成登录回跳。
- AC-5（FR-2）：错误密码、不存在或已禁用/删除用户无法登录，返回可读错误且不建立会话。
- AC-6（FR-5）：`iam-admin` 用户管理支持列表查询、新增、编辑、删除；新增用户可登录，禁用/删除用户不能登录；重复用户名与非法输入返回明确错误；响应不含密码明文。
- AC-7（FR-6）：`iam-admin` 应用管理支持列表查询、新增、编辑、删除；名称/编码/地址可维护，重复编码与非法输入返回明确错误；应用增删改不影响 SSO 登录、授权流程与回跳白名单。
- AC-8（FR-3、FR-4）：非白名单、非 http/https、含 userinfo 混淆等非法 `redirect_uri` 被拒绝（4xx），不签发授权码、不跳转；白名单由独立配置决定。
- AC-9（FR-3）：授权码一次性且短时效，重放/过期/无效授权码换取令牌失败；伪造或过期令牌访问受保护接口返回 401。
- AC-10（FR-9）：未认证访问用户/应用管理 API 返回 401；任何已登录用户均可访问用户管理、应用管理 API 并完成 CRUD（本期不引入角色/管理员标识，不要求角色拒绝行为）；登录/授权按设计可匿名访问并完成校验。
- AC-11（FR-8、FR-3）：登出后回到 SSO 登录页，应用本地登录态被清除，再次访问受保护页面需重新认证；令牌失效/401 时可重新认证，无白屏与跳转循环。
- AC-12（FR-7）：三个前端 `corepack pnpm typecheck`、`corepack pnpm build` 通过；开发/生产环境以真实 IAM 接口为认证来源，生产构建不包含 mock 登录实现、写死账号或 mock 密钥；开发端口 5666/5667/5668 保持可用。
- AC-13（非功能-文档同步）：实现完成后，受影响的当前有效文档同步更新（`docs/modules/iam/design.md`、`docs/modules/frontend/design.md`、`docs/modules/frontend/features/sso-login/` 当前有效文档、`docs/architecture/overview.md`、`docs/architecture/module-boundaries.md`、`docs/architecture/technology-stack.md` 等），API 契约与测试计划按仓库约定补齐；既有历史变更记录与已批准 ADR 不被改写。

### 3.7 非目标

详见 §4.2「不涉及范围」。概要包括：用户自助注册/找回密码、多租户、角色/权限体系（含管理员角色区分、完整 RBAC、菜单/数据权限，留待后续需求）、应用清单与 OAuth 客户端/白名单联动、OAuth2/OIDC 扩展（刷新令牌、跨应用单点登出广播 SLO、发现文档/同意页等）、外部 IdP、SQLite 之外数据库、File 业务功能与 AI Knowledge/Python 改动、生产部署与前端测试框架。

### 3.8 已确认事实与假设

已确认事实：

- 用户需求原文与 8 条人工澄清/补充决策（见 §2.2）。
- 仓库当前为脚手架阶段：三个前端应用可构建运行；SSO 仅为开发期 mock 闭环（FUNC-CHG-0001）；`aspnet-core` 无可构建工程；`docs/modules/iam/` 为空；`docs/modules/frontend/features/sso-login/` 有 mock 闭环的当前有效文档与历史变更。
- 既有变更编号：`ARCH-CHG-0001`～`ARCH-CHG-0008`、`FUNC-CHG-0001`；本次分配 `ARCH-CHG-0009`。

假设（待评审/设计确认，不替代用户决策）：

1. 变更层级判定为架构变更：新建后端工程、引入跨栈 OAuth2/OIDC 认证架构并改变模块边界。
2. 用户需求中的「文件系统」指 `apps/file-admin` 前端应用；File 后端业务不在本次范围（当前无 File 后端工程）。
3. SSO 登录页继续由 `apps/sso` 承载，IAM 后端提供认证/授权 API；登录页与后端的具体交互方式由技术设计确定。
4. 三个前端应用保留现有端口（5666/5667/5668）与命令；后端端口与代理配置由技术设计确定。
5. 应用清单与 OAuth2 客户端注册、回跳白名单解耦；应用清单不参与登录授权（与澄清 4、6 一致）。
6. 无历史业务数据迁移；mock 账号不再作为真实账号来源，初始用户账号由初始化数据按配置创建。
7. 用户管理最小字段按用户名、显示名、密码、启用状态设计，最终字段与密码策略由 Spec/技术设计确认；不增设自助注册/找回密码。
8. 业务范围仅覆盖登录认证、用户管理与应用管理；文件业务功能与 AI 知识服务不变。

原 4 项问题已获人工确认并关闭（见 §2.2 第 5～8 条与文末「已确认决议记录」）；上述假设与实现细节由 Spec/技术设计确认。

## 4. 变更范围

### 4.1 涉及范围

- 涉及模块：IAM（新建 .NET/ABP 后端）、前端（`apps/sso`、`apps/iam-admin`、`apps/file-admin`）；受影响既有文档：前端模块设计与 `frontend/sso-login` 功能的当前有效文档（认证链路改造）。
- 涉及功能：真实登录认证与 SSO 会话；OAuth2/OIDC 授权码流程；SSO 回跳白名单；用户管理 CRUD；应用管理 CRUD；三个前端对接真实 IAM；登出与认证失效处理。
- 涉及组件：`aspnet-core` IAM 后端工程与宿主、EF Core + SQLite 数据层、`apps/sso` 登录页、`apps/iam-admin`（认证接入 + 用户/应用管理页面）、`apps/file-admin`（认证接入）、前端环境变量与代理配置。
- 涉及 API：新增 IAM 认证/OAuth2/OIDC（授权、令牌、用户信息、登出）与用户管理/应用管理接口（路径与契约由 Spec/技术设计确认并写入 API 契约）；停用/替代开发期 mock `POST /api/sso/login` 及 Vben mock `/api/user/info`、`/api/auth/codes` 的认证用途。
- 涉及数据库：新增 SQLite 数据库（至少用户表、接入应用表；表结构、索引与迁移由技术设计确定）。
- 涉及基础设施：.NET/ABP 构建与运行环境；前端开发端口与代理配置；初始化数据与回跳白名单配置。

### 4.2 不涉及范围

- 用户注册、自助修改密码/找回密码（已登录用户在用户管理中设置/重置密码除外）、邮箱/短信验证、验证码、MFA、社交登录。
- 多租户、租户选择。
- 角色与权限体系：用户模型不引入管理员标识/角色字段，不实现管理员角色区分、完整 RBAC、菜单权限、数据权限与细粒度授权模型（管理接口仅要求已登录认证）；完整角色/权限体系留待后续需求。
- 将应用管理扩展为 OAuth2 客户端/回跳白名单/登录限制/应用授权关系管理，或实现应用清单与 OAuth2 客户端/白名单自动联动。
- 刷新令牌、跨应用单点登出广播（SLO）、同意页（consent）、OIDC 动态客户端注册、发现文档等 OAuth2/OIDC 扩展（已确认不纳入本期）。
- LDAP/AD/外部 IdP 联邦登录与用户目录同步。
- SQLite 之外的数据库、生产数据迁移、旧 mock 账号/数据迁移或兼容。
- File 模块业务功能（文件上传/标签等）改动、AI Knowledge/Python 服务改动、新增仓库顶层目录。
- 生产部署、HTTPS/证书、网关、容器、CI/CD、监控告警。
- 前端单元测试/E2E 测试框架或浏览器自动化引入；Vben `vendor/vben` 源码改造；删除 Vben 自带本地登录页源码。
- 修改既有历史变更记录（ARCH-CHG-0001～0008、FUNC-CHG-0001）、已批准 ADR-0001 或无关模块/文档。

## 5. 影响分析

- 架构影响：引入 .NET/ABP 后端层与 IAM 认证中心，系统由纯前端 mock 脚手架演进为包含真实前后端认证的架构；新增 OAuth2/OIDC 授权码认证边界与 SQLite 持久化。`docs/architecture/overview.md`、`module-boundaries.md`、`technology-stack.md` 当前为空占位，设计已在 §6.10 明确实施后的同步内容（IAM 后端、边界/依赖方向、.NET 8/ABP/EF Core SQLite 技术栈）。
- 模块依赖影响：前端三个应用依赖 IAM 公开 API 契约（`docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`），属于跨栈 API 依赖而非内部实现依赖；File 模块本身不改动；应用清单（`iam_apps`）与 OAuth2 客户端注册/回跳白名单完全解耦（独立配置 `Iam:OAuth:Clients`/`RedirectWhitelist`，授权代码不读取 `iam_apps`），避免不必要耦合（按 AGENTS.md 模块边界只依赖公开契约）。
- API 兼容性影响：新增 IAM 认证与 CRUD API（OAuth authorize/token/userinfo、auth login/logout、`/api/users*`、`/api/apps*`，契约见配套 OpenAPI 文件）；令牌端点按 Gate 4 裁决返回 HS256 签名的 JWT access token 与 id_token（保留用户信息端点）；开发期 mock `POST /api/sso/login` 与 URL `sso_token` 流程被真实授权码流程替代（不向后兼容，mock 仅开发用途）；前端不再依赖 Vben Nitro mock 的 `/api/user/info`、`/api/auth/codes` 初始化登录态；管理 API 采用 `{code,message,data,errors?}` 包装与 400/401/404/409/500 错误映射；应用前端 URL、端口（5666/5667/5668）与 hash 深链行为保持不变（固定 `redirect_uri` + 前端 `sessionStorage` 恢复深链）。
- 数据结构及数据迁移影响：新增 SQLite 数据库（`iam_users`、`iam_apps`、`iam_sessions`、`iam_authorization_codes`、`iam_revoked_tokens`；JWT 本身不落库，不保留 `iam_access_tokens` 表；`iam_users` 增加 `TokenVersion`，`iam_authorization_codes` 增加 `Nonce`）与 EF Core 迁移/初始化数据；无历史业务数据迁移；设计明确唯一约束（用户名、应用编码、会话令牌哈希、授权码哈希、撤销 jti 哈希）、外键与级联、事务与幂等种子（重复启动不覆盖已有记录）；数据文件路径 `Iam:Database:Path` 默认 `data/nexus-iam.db`（相对宿主内容根，可配置），删除文件可重置。
- 现有功能影响：FUNC-CHG-0001 的 mock SSO 闭环被真实流程取代，`frontend/sso-login` 的当前有效需求/设计/测试计划/API 契约以及前端模块设计、架构占位文档、README 需在实施完成后按 §6.10 同步（本阶段不改写）；`iam-admin` 新增用户管理（`/iam/users`）、应用管理（`/iam/apps`）能力；`file-admin` 仅认证方式变化，既有功能保持；原有测试/联调依赖的 mock 账号不再适用。
- 权限与安全影响：引入真实凭据校验与 PBKDF2-HMAC-SHA256 密码哈希存储；授权码 + PKCE(S256) + 必填 state/nonce 防 CSRF 与重放、固定 `redirect_uri` 精确白名单防开放重定向、授权码一次性短时效原子消费防重放、`return_to` 限定 Issuer 下授权端点；访问令牌与 id_token 为 HS256 签名 JWT，签名密钥仅由后端配置/环境变量提供（不入库、不进前端、不写日志）；无状态 JWT 通过用户 `TokenVersion`（禁用/重置密码递增）、用户启用/存在性检查与 `jti` 撤销表（登出撤销当前令牌）即时生效且保持无 SLO；access token/id_token 不经 URL 传递；管理 API 需有效 JWT Bearer（未认证/失效 401，本期无角色区分，任何已登录用户可访问）；敏感响应 `no-store`、日志脱敏、前端无 client secret/签名密钥；id_token 前端仅做 claims/nonce/at_hash 校验且不作为授权依据（无 JWKS/发现文档、密钥不进前端）；本地开发默认配置（`CookieSecure=false`、开发初始密码/开发签名密钥仅 `appsettings.Development.json`）的安全边界与生产 HTTPS/加固不在本期范围，文档需明确提示。
- 性能影响：面向内部管理场景，SQLite 单文件、单写者数据库与常规分页查询满足需求；JWT 验签后每次受保护请求需查询用户状态/`TokenVersion` 与 `iam_revoked_tokens`（`JtiHash` 唯一索引）；列表默认 20/最大 100 与稳定排序、会话/授权码/撤销哈希唯一索引、事务与条件更新保证并发消费原子性；无缓存/分布式组件，过期记录按逻辑过期判断，不引入后台任务；无显著性能风险，但并发大规模写入受 SQLite 单写者约束。
- 环境/运行影响：需要可用的 .NET SDK（本机已核实 SDK 8.0.101/8.0.303、运行时 8.0.x）与 ABP 8.3.x/EF Core 8.0.8/SQLite 8.0.8/JwtBearer 8.0.7/Microsoft.IdentityModel 7.5.1 依赖（当前 `aspnet-core` 无可构建工程，属本次新建范围）；开发 IAM 宿主默认 `http://localhost:5000`（可由 `Urls`/`ASPNETCORE_URLS` 覆盖），前端经 `/api` Vite 代理访问后端；Gate 4 已批准新增 xUnit 测试工程（Unit/Integration）；前端现有 `typecheck`/`build` 命令保留。

## 6. 设计方案

> 设计状态：已批准（Gate 4 重新评审，2026-12-15）。
> 调用模式：Full 子工作流（承接上游）；设计依据：本记录 §2～§4（Gate 1）、`docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（Gate 2，FS-1～FS-12）、`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（Gate 3，AC-S1～AC-S29）。本设计只响应并实现已批准范围，不新增需求语义。
> Gate 4 修订说明（2026-12-15）：原 ADR-0002 不透明令牌方案未获批准；按人工裁决改为「JWT + id_token（标准 OIDC）」方向，保留授权码 + PKCE(S256) + state + 服务端 SSO 会话，不引入刷新令牌/SLO/发现文档/同意页；同时批准新增后端测试工程、接受前端真实浏览器 UI 验收缺口并确认实现层既定细节（详见 §6.13）。
>
> 配套文件：
> - API 契约（OpenAPI 3.0.3）：`docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`
> - 长期测试计划：`docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`
> - 新增 ADR（按 Gate 4 裁决修订，已批准）：`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`（遵循 ADR-0001，不修改/不取代 ADR-0001；原未批准的不透明令牌草案文件已重命名替换）
> - 工作流 State：`.claude/workflow/state/ARCH-CHG-0009/`

### 6.1 总体流程与组件职责

**组件划分**

| 组件 | 位置 | 职责 |
| --- | --- | --- |
| IAM 后端（.NET/ABP） | `aspnet-core/modules/iam/*` + `aspnet-core/services/Nexus.Iam.HttpApi.Host`（开发默认 `http://localhost:5000`） | 用户/应用 CRUD、真实凭据校验、SSO 会话、OAuth2/OIDC 授权码/PKCE/state/nonce、HS256 JWT access token 与 id_token 签发/校验/撤销、用户信息、登出、SQLite 持久化与初始化 |
| `apps/sso` | `apps/sso`（5668） | 统一登录页：读取后端授权端点传来的 `return_to`，提交用户名/密码到 IAM 登录接口，成功后整页跳转回授权端点；不再提供 mock 登录或写死账号 |
| `apps/iam-admin` | `apps/iam-admin`（5666） | 接入真实授权码流程 + 用户管理/应用管理页面（Ant Design Vue）；保留既有路由与 Vben 约定，不修改 `vendor/vben` |
| `apps/file-admin` | `apps/file-admin`（5667） | 仅替换认证接入为真实授权码流程，保留既有功能与路由行为 |
| OAuth 客户端/白名单配置 | IAM 后端配置/环境变量 | 独立维护 `iam-admin`、`file-admin` 的 `client_id` 与精确 `redirect_uri` 白名单；与 `iam_apps` 应用清单完全解耦 |

**端到端授权码流程（含深链）**

```text
1. 未登录访问 admin 深链（如 http://localhost:5666/#/workspace）
   admin 路由守卫记录 returnTo=/workspace 于前端 sessionStorage，生成 state + PKCE(code_verifier, S256 challenge)
   与 nonce，
   整页导航到 http://localhost:5000/api/oauth/authorize?response_type=code&client_id=iam-admin
     &redirect_uri=http://localhost:5666/&state=...&nonce=...&code_challenge=...&code_challenge_method=S256
2. 授权端点校验 client_id/redirect_uri/state/PKCE/nonce（可选，提供则记录到授权码）：
   - 无有效 SSO 会话 Cookie → 302 到 http://localhost:5668/login?return_to=<原始 authorize URL>
   - 登录页 POST /api/auth/login（经 5668 的 /api 代理）→ 后端校验密码、创建 SSO 会话并 Set-Cookie，
     返回 redirectUrl=return_to；登录页 location.replace(redirectUrl)
   - 授权端点读到会话 Cookie → 生成一次性授权码（含 nonce/会话/用户绑定），302 回 redirect_uri?code=...&state=...
3. admin 启动/回调在挂载路由前消费 code/state：立即用 history.replaceState 从地址栏去除 code/state；
   校验 state 与 sessionStorage 中记录一致；POST /api/oauth/token（form-urlencoded，含 code、code_verifier、
   client_id、redirect_uri）换取 JWT access_token 与 id_token；前端解码校验 id_token 的 claims/nonce/at_hash
   并据此映射用户身份（可选 GET /api/oauth/userinfo（Bearer）回退加载）；id_token 校验失败按回调失败处理。
4. 写入 accessStore token/userInfo（access_codes=[]，无角色），恢复 returnTo 对应深链页面；
   之后业务接口以 Authorization: Bearer <access_token> 访问 /api/*；URL 中不出现 access_token 或 id_token。
5. 401/令牌过期：清理本地 token 后重新进入授权端点（SSO 会话仍有效时无需密码即可重新签码；会话失效则回登录页）；
   登出：调用 POST /api/auth/logout（Bearer + Cookie）将该访问令牌的 jti 写入撤销表并删除 SSO 会话，清理本地状态并回 SSO 登录页（不广播撤销其他应用令牌）。
```

- 公开 SPA 客户端采用固定 `redirect_uri`（客户端配置的应用根地址，如 `http://localhost:5666/`），不把动态 hash/路径放入 `redirect_uri`；深链目标通过客户端 `sessionStorage` 保存与恢复，避免放宽白名单与开放重定向面。`redirect_uri` 仍按白名单完整字符串精确匹配。
- 模块边界：三个前端只通过 `docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml` 定义的 IAM HTTP API 协作，不共享代码、不引用后端内部实现；IAM 后端不依赖 File 业务或 AI Knowledge/Python；应用清单 CRUD（`iam_apps`）不参与任何登录/授权/白名单校验。
- 相关关键架构决策沉淀于新增 ADR-0002（见配套文件）。

### 6.2 后端工程、技术选型与分层

**技术选型（已核实本机工具链与本地 NuGet 缓存可用）**

- .NET 8（`net8.0`；本机已安装 SDK 8.0.101 / 8.0.303，运行时 8.0.x 可用）；
- ABP 8.3.x：`Volo.Abp.Core`、`Volo.Abp.AspNetCore.Mvc`、`Volo.Abp.EntityFrameworkCore`、`Volo.Abp.Ddd.Application` 8.3.1；`Volo.Abp.Autofac` 8.3.0；
- EF Core 8.0.8 + `Microsoft.EntityFrameworkCore.Sqlite` 8.0.8 + `Microsoft.EntityFrameworkCore.Design` 8.0.8（使用 EF Core 官方 SQLite provider；不引入本地缓存不存在且非必要的 `Volo.Abp.EntityFrameworkCore.Sqlite`）；
- JWT：`Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.7、`Microsoft.IdentityModel.Tokens` 7.5.1、`System.IdentityModel.Tokens.Jwt` 7.5.1（ABP JwtBearer 8.3.0 依赖 JwtBearer 8.0.4/IdentityModel 7.5.1，上述版本已在本机 NuGet 缓存核实可用；固定使用 HS256）；
- 测试工程：xUnit 2.9.3、`xunit.runner.visualstudio` 2.8.2、`Microsoft.NET.Test.Sdk` 17.11.1、`Microsoft.AspNetCore.Mvc.Testing` 8.0.7（用于后端 Unit/Integration Test；详见 §6.12 与测试计划）。

**工程布局（不新增仓库顶层目录，不创建无内容的 framework/gateways 工程）**

```text
aspnet-core/
├── Nexus.Iam.sln
├── modules/iam/
│   ├── src/
│   │   ├── Nexus.Iam.Domain/                  # 实体、领域常量、仓储接口
│   │   ├── Nexus.Iam.Application.Contracts/   # DTO、应用服务与认证能力接口、校验抽象
│   │   ├── Nexus.Iam.Application/             # 用户/应用 CRUD、OAuth/会话/令牌/种子服务实现
│   │   ├── Nexus.Iam.EntityFrameworkCore/     # IamDbContext、实体配置、仓储实现、Migrations/
│   │   └── Nexus.Iam.HttpApi/                 # 控制器、认证处理器、统一响应/错误映射
│   └── test/
│       ├── Nexus.Iam.Tests/                   # Unit Test（xUnit）
│       └── Nexus.Iam.IntegrationTests/        # Integration Test（WebApplicationFactory + 临时 SQLite 文件）
└── services/Nexus.Iam.HttpApi.Host/           # 宿主：组合根、配置绑定与校验、迁移+种子、中间件
    ├── Program.cs
    ├── appsettings.json
    └── appsettings.Development.json           # 仅开发默认值（含初始用户开发密码与仅开发签名密钥，明确标注）
```

**分层职责与依赖方向**

| 层 | 职责 | 依赖 |
| --- | --- | --- |
| Domain | 实体 `IamUser`/`IamApp`/`SsoSession`/`AuthorizationCode`/`RevokedToken`、仓储接口、领域常量 | 无 |
| Application.Contracts | 用户/应用 DTO、分页结果、用户/应用/认证/OAuth 应用服务接口、JWT 签发/校验能力接口、校验器接口 | Domain |
| Application | 输入校验与 CRUD、密码哈希（PBKDF2-HMAC-SHA256）、OAuth 授权/令牌/JWT 签发/会话/登出/撤销、配置校验、幂等种子；写操作在事务/UoW 中完成 | Domain、Contracts |
| EntityFrameworkCore | `IamDbContext`、唯一索引/外键/级联、仓储实现、SQLite 迁移（`Database.Migrate()`） | Domain |
| HttpApi | 控制器（`UsersController`、`AppsController`、`OAuthController`、`AuthController`）、Bearer 认证处理器（scheme `IamBearer`，校验 HS256 JWT access token 并检查用户状态/TokenVersion/jti 撤销）、统一包装/错误响应、SSO 会话 Cookie 读写、未认证 401 响应映射 | Application.Contracts、Application |
| Host | ABP/DI 组合、配置绑定与启动校验、`Database.Migrate()`、执行幂等种子、监听地址（默认 `http://localhost:5000`，可由 `ASPNETCORE_URLS`/`Urls` 配置） | 全部模块 |

- 应用服务对 EF 的访问通过 Domain 层仓储接口（EF 层实现），不把 DbContext 泄漏到 Application/HttpApi；控制器只暴露公开 HTTP 契约。
- 不使用 ABP 自动 `WrapResult`/默认错误包装，由 HttpApi 统一输出 API 契约定义的包装结构与错误码；控制器路由显式声明 `/api/...`。
- 不启用 CORS（前端开发经同源 Vite `/api` 代理，生产由网关同源转发）；不引入额外缓存、消息队列或后台服务。

### 6.3 数据模型、迁移与初始化

**数据表（SQLite；所有时间戳以 UTC 存储，Guid 主键）**

| 表 | 字段 | 约束/索引 | 说明 |
| --- | --- | --- | --- |
| `iam_users` | `Id`、`Username`、`DisplayName`、`PasswordHash`、`Enabled`、`TokenVersion`、`CreatedAt`、`UpdatedAt` | `Username` 唯一索引；`Id` 主键 | 无角色/管理员字段；用户名创建后不可修改；`PasswordHash` 不进入任何响应；`TokenVersion` 默认 0，禁用/重置密码时递增（旧 JWT 因 `ver` 不匹配失效） |
| `iam_apps` | `Id`、`Name`、`Code`、`Url`、`Description`（可空）、`CreatedAt`、`UpdatedAt` | `Code` 唯一索引 | 仅平台接入应用台账；不被 OAuth/授权白名单读取 |
| `iam_sessions` | `Id`、`UserId`、`TokenHash`、`ExpiresAt`、`RevokedAt`（可空）、`CreatedAt` | `TokenHash` 唯一索引；`UserId` 外键 → `iam_users`（删除级联）；索引 `ExpiresAt` | 只存 SSO 会话令牌 SHA-256 哈希；绝对有效期默认 480 分钟；授权码/JWT 签发时校验 |
| `iam_authorization_codes` | `Id`、`CodeHash`、`ClientId`、`UserId`、`SessionId`、`RedirectUri`、`CodeChallenge`、`CodeChallengeMethod`、`Scope`、`Nonce`（可空）、`ExpiresAt`、`ConsumedAt`（可空）、`CreatedAt` | `CodeHash` 唯一索引；`UserId` → `iam_users`（级联删除）；`SessionId` → `iam_sessions`（级联删除）；索引 `ExpiresAt` | 只存授权码哈希；默认 60 秒 TTL、一次性；`CodeChallengeMethod` 固定 `S256`；`Nonce` 原样回传 id_token（来自 authorize 可选参数） |
| `iam_revoked_tokens` | `Id`、`JtiHash`、`UserId`、`ClientId`、`ExpiresAt`、`RevokedAt`、`CreatedAt` | `JtiHash` 唯一索引；`UserId` → `iam_users`（删除级联）；索引 `ExpiresAt` | 只存当前有效访问令牌 jti 的 SHA-256 哈希（不存 JWT 原文）；登出时写入，立即阻止该令牌；其他应用已签发令牌不受影响（保持本期无 SLO）；到期记录按逻辑过期/惰性清理，不引入后台任务 |

- 数据模型决策（回答 Gate 4 提问）：不保留 `iam_access_tokens` 表。JWT access token 与 id_token 为自包含签名令牌，不落库；即时撤销所需的登出令牌黑名单由 `iam_revoked_tokens` 承载，用户级失效由 `iam_users.TokenVersion` + `Enabled`/存在性检查承载。`sid` 仅作签发来源/审计绑定，不在每次访问校验会话，以免登出导致其他应用令牌失效而实质变成 SLO。
- 密码存储：PBKDF2-HMAC-SHA256，随机 16 字节盐、100,000 次迭代、32 字节哈希，存储格式 `pbkdf2-sha256$<iterations>$<base64-salt>$<base64-hash>`；校验使用恒定时间比较；任何响应/日志/错误均不包含密码或哈希。新密码与重置密码策略：8～128 位，至少包含一个字母和一个数字（初始种子密码需满足该策略）。
- 用户生命周期与即时失效：创建默认启用；编辑显示名/启用状态；重置密码；删除。
  - 禁用：置 `Enabled=false`、`TokenVersion++`，事务内撤销/删除其所有 SSO 会话与未使用授权码；已签发 access token 因用户禁用及 `ver` 不匹配在下次请求立即 401，id_token 不再被前端/后续登录流程接受；重新启用不恢复旧令牌（版本已递增），需重新授权。
  - 重置密码：更新 `PasswordHash`、`TokenVersion++`，事务内撤销/删除其所有会话与未使用授权码；旧令牌/旧会话立即失效，旧密码不可登录。
  - 删除：删除用户行，外键级联清理会话、授权码、撤销记录；因用户不存在，旧 JWT 访问立即 401。
  - 授权会话校验（authorize/login）同样检查用户存在且启用；`iam_revoked_tokens` 中按 `JtiHash` 查询命中则拒绝（401）。
- 授权码消费：令牌端点先校验绑定、PKCE 与会话/用户状态，再在事务中对未消费授权码执行条件更新（`ConsumedAt IS NULL` 时置为当前时间），受影响行数为 0 视为重放/并发失败并返回 `invalid_grant`，确保一次性与并发安全。
- JWT 不存数据库（仅签名密钥在服务端配置）；`iam_revoked_tokens`/授权码/会话仍只存哈希。迁移：EF Core 迁移文件签入 `Nexus.Iam.EntityFrameworkCore/Migrations/`；Host 启动时调用 `Database.Migrate()` 后再执行种子。SQLite 数据文件路径来自 `Iam:Database:Path`（默认 `data/nexus-iam.db`，相对于 Host 内容根解析，目录不存在时自动创建；测试使用临时绝对路径）。重启后数据保留；重置数据可通过删除该 SQLite 文件后重启（开发运维说明中记录）。
- 幂等种子：
  - 默认应用按配置 `Iam:Seed:DefaultApps`（默认两条）：仅当相同 `Code` 不存在时插入，不覆盖已有记录；重复启动不产生重复应用。
  - 初始用户按 `Iam:Seed:InitialUser`：仅当用户名非空且该用户名不存在时创建（哈希密码）；已存在不重置密码/启用状态；配置缺少用户名或密码时跳过创建并记录非敏感警告。开发默认值位于 `appsettings.Development.json`（例如 `admin` / `Admin@123456`，明确标注仅开发使用，文档说明）；生产环境必须通过环境变量提供，仓库不提交明文生产密钥。
  - 默认应用种子值（可配置）：`{ Name: "IAM 管理后台", Code: "iam-admin", Url: "http://localhost:5666/", Description: "Nexus IAM 管理后台" }`、`{ Name: "文件管理后台", Code: "file-admin", Url: "http://localhost:5667/", Description: "Nexus 文件管理后台" }`。

### 6.4 OAuth2/OIDC 端点、令牌与会话

端点完整请求/响应/错误契约见 API 契约；此处说明行为与安全语义。

| 端点 | 认证 | 关键行为 |
| --- | --- | --- |
| `GET /api/oauth/authorize` | SSO 会话 Cookie（无会话则 302 登录页） | 校验 `response_type=code`、`client_id`、精确白名单 `redirect_uri`、必填 `state`（1～512 字符）、`code_challenge`（43～128 位 base64url）、`code_challenge_method=S256`、可选 `nonce`（1～512 字符）、`scope`（默认 `openid`，允许 `openid`/`profile` 子集）。校验失败返回 400 JSON 标准 OAuth 错误，不跳转、不签发授权码；无有效会话则 302 到配置的 SSO 登录页并携带 `return_to=<原始 authorize 完整 URL>`；有有效会话则生成随机 256-bit 授权码（存哈希，并绑定 `nonce`/session/user 等），302 到登记的 `redirect_uri` 追加 `code` 与 `state`（不返回令牌） |
| `POST /api/oauth/token` | 匿名（公开客户端，无 client secret） | `application/x-www-form-urlencoded`：`grant_type=authorization_code`、`code`、`redirect_uri`、`client_id`、`code_verifier`。校验客户端、授权码存在/未消费/未过期/绑定 client+redirect_uri+用户+nonce、SSO 会话仍有效、用户启用、PKCE `S256(verifier)==challenge`；成功原子消费授权码并签发 HS256 JWT `access_token`（默认 60 分钟）与 HS256 JWT `id_token`（默认 60 分钟），返回 `{access_token, id_token, token_type:"Bearer", expires_in, scope}`；任何校验失败返回 400 `invalid_grant`；非 `authorization_code`（包括 `refresh_token`）返回 400 `unsupported_grant_type` |
| `GET /api/oauth/userinfo` | Bearer JWT access token | 校验 HS256 签名、header `typ=at+jwt`、`iss`/`aud`/`exp`/`nbf`、必需 claims 与 `token_use=access`，并校验用户存在且启用、`TokenVersion==ver`、`jti` 未被撤销；返回 `{sub, username, displayName, enabled}`（明文 JSON，不包装）；无效/过期/撤销/类型不符（如 id_token）返回 401 `{error:"invalid_token"}` + `WWW-Authenticate: Bearer error="invalid_token"` |
| `POST /api/auth/login` | 匿名 | 校验 `username`/`password`/`returnTo`。`returnTo` 必须为配置 `Iam:OAuth:Issuer` 下的 `/api/oauth/authorize` 绝对 URL（拒绝其他 origin/路径/userinfo）。凭据错误、用户不存在、禁用或已删除统一返回 401 通用可读错误「用户名或密码错误」且不建会话。成功创建随机 256-bit SSO 会话（存哈希），设置 `HttpOnly; SameSite=Lax; Path=/` 且 `Secure` 可配置的 Cookie（默认名 `nexus_iam_session`，默认 480 分钟），替换旧 Cookie 会话，返回 `{code:0, data:{redirectUrl: returnTo}}` |
| `POST /api/auth/logout` | 可选 Bearer + Cookie | 幂等：若携带可验签且未过期的 access token，则将其 `jti` 哈希写入 `iam_revoked_tokens`（该令牌立即 401）；若携带会话 Cookie 则删除/撤销当前会话记录并下发过期 Cookie（`Max-Age=0`）。不广播撤销其他应用令牌（无 SLO）；无凭证或失效仍返回 200 成功包装 |

- **JWT 签名算法与密钥**：access token 与 id_token 均固定使用 `HS256`（HMAC-SHA256，不接受 `none` 或其他算法）。签名密钥来自后端配置 `Iam:Jwt:SigningKey`（UTF-8 至少 32 字节；环境变量 `Iam__Jwt__SigningKey`），仅由 IAM 后端持有；**不写入 SQLite/任何数据库、不进入前端环境变量或构建产物、不写入日志/错误响应**。基础 `appsettings.json` 不含密钥；`appsettings.Development.json` 可包含明确标注「仅开发使用」的开发默认密钥；非 Development 环境仍使用该开发默认值、密钥缺失或长度不足时启动失败。`Iam:Jwt:ClockSkewSeconds` 默认 `0`（严格过期）。本期不提供自动密钥轮换：更换密钥会使已签发令牌全部失效，需重启并重新登录。
- **Access token JWT**：header `alg=HS256`、`typ=at+jwt`；claims 为 `iss`（`Iam:OAuth:Issuer`）、`sub`（用户 Id）、`aud`（客户端 `client_id`）、`client_id`、`sid`（SSO 会话 Id，仅作签发绑定/审计）、`jti`（每条令牌唯一随机标识）、`iat`、`nbf`、`exp`（默认 `now + AccessTokenLifetimeMinutes`，默认 60 分钟）、`scope`、`ver`（用户 `TokenVersion`）、`token_use="access"`；不含密码/角色/管理员字段。
- **ID token JWT**：header `alg=HS256`、`typ=JWT`；claims 为 `iss`、`sub`、`aud`、`azp`（客户端 `client_id`）、`iat`、`exp`（默认与 access token 相同有效期）、`auth_time`（SSO 会话创建时间 Unix 秒）、`nonce`（授权请求提供时原样回传）、`at_hash`（access_token 的 SHA-256 左 128 位 base64url）、`sid`、`preferred_username`（用户名）、`name`（显示名）、`token_use="id"`；不含密码、密码哈希、角色/管理员字段或敏感配置。
- **后端 access token 校验（`IamBearer` / ASP.NET Core JwtBearer）**：① 校验签名、固定 `HS256`、header `typ=at+jwt`、`iss` 精确等于配置 Issuer、`aud` 属于已注册客户端且与 `client_id` 一致、`exp`/`nbf`（`ClockSkewSeconds` 默认 0）、必需 claims（`sub`/`sid`/`jti`/`ver`/`token_use=access`）；② 查询 `iam_users`，用户必须存在、`Enabled=true` 且 `TokenVersion == ver`；③ 按 `JtiHash=SHA-256(jti)` 查询 `iam_revoked_tokens`，命中则拒绝；④ 任一失败返回 401（管理 API 统一包装；userinfo 返回 OAuth 错误 + `WWW-Authenticate`）。**不检查会话记录**（避免形成 SLO）。`id_token` 不可作为 Bearer（`typ`/`token_use`/必需 claims 校验拒绝）。
- **前端 id_token 验证与使用**：令牌经同源 `fetch` 的令牌端点响应体获取，不经过 URL；前端 base64url 解码并校验 JSON 结构、`iss==VITE_IAM_ISSUER`、`aud==VITE_IAM_CLIENT_ID`、`exp`/`iat`、`token_use="id"`、`nonce` 与本轮 `sessionStorage` pending 中生成值一致，可用 Web Crypto 校验 `at_hash` 与 `access_token` 匹配；从 `sub`/`preferred_username`/`name` 映射 Vben `UserInfo`（`userId`、`username`、`realName`、`roles: []`）。原始 `id_token` 解码后丢弃、不持久化到 `localStorage`；页面刷新缺少用户信息时用 `GET /api/oauth/userinfo` 重建。**如实限制**：签名密钥不进前端且无发现文档/JWKS，前端无法对 `id_token` 做密码学签名验证，依赖同源受信令牌端点响应与上述 claims 校验；`id_token` 仅用于前端展示身份，不作为任何 API 访问或授权依据，后端始终校验 access token。
- **无状态 JWT 即时撤销**：登出将当前有效 access token 的 `jti` 哈希写入 `iam_revoked_tokens` 并删除当前 SSO 会话，该令牌立即 401 且新授权需重新登录，其他应用令牌不受影响（无 SLO）；禁用/重置密码递增 `TokenVersion` 并撤销会话/删除未使用授权码，旧 access token 立即因 `ver` 不匹配/用户状态拒绝（重新启用也不恢复）；删除用户后校验查无用户立即 401；过期、伪造、篡改、`alg` 非 HS256、`typ`/`token_use` 不符、`aud`/`iss` 不符、缺少必需 claims 均 401。`iam_revoked_tokens` 按 `ExpiresAt` 建索引，过期记录在写路径机会性清理，不引入后台任务。
- **授权码/会话随机值**：SSO 会话令牌与授权码仍为 `RandomNumberGenerator` 生成的 256-bit 随机值（base64url），数据库只存 SHA-256 哈希（`TokenHash`/`CodeHash`），不存明文；JWT 自身不落库，仅撤销 jti 哈希落库。
- SSO 会话 Cookie 绝对有效期，不滑动续期；无效/过期/撤销会话在授权端点视为未登录并 302 SSO 登录页。开发环境三个前端与后端均使用 `localhost`，Cookie 在同 host 跨端口共享（Cookie 不按端口隔离），因此登录 `apps/sso` 后打开两个 admin 无需重复输入密码；生产域名/HTTPS/Cookie 域配置不在本期范围，实施文档需说明 `CookieSecure` 等部署注意事项。
- 所有含令牌/授权码/密码的响应与授权端点响应设置 `Cache-Control: no-store`（令牌端点另设 `Pragma: no-cache`）；SSO 登录页保持 `Referrer-Policy: no-referrer`。服务端日志不得输出密码、密码哈希、Cookie、access token、id_token、授权码或签名密钥；不记录敏感请求体。
- 明确不提供：刷新令牌、跨应用 SLO 广播、发现文档（`/.well-known`，含 JWKS）、同意页（consent）、动态客户端注册；请求对应能力按 API 契约返回错误/404，不提供占位页面或入口。`id_token` 仅在令牌响应中颁发（属 Gate 4 裁决的 OIDC 方向），不代表引入同意页/发现文档/SLO。

### 6.5 管理接口与 API 契约

- 权威契约：`docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`（OpenAPI 3.0.3）。端点清单：
  - OAuth/认证：`GET /api/oauth/authorize`、`POST /api/oauth/token`、`GET /api/oauth/userinfo`、`POST /api/auth/login`、`POST /api/auth/logout`；
  - 用户管理：`GET /api/users`（`page`、`pageSize` 默认 20、最大 100；`keyword` 可选按用户名包含匹配，大小写不敏感）、`POST /api/users`、`GET /api/users/{id}`、`PUT /api/users/{id}`、`POST /api/users/{id}/password`、`DELETE /api/users/{id}`；
  - 应用管理：`GET /api/apps`（分页 + 可选 `keyword` 按名称/编码匹配）、`POST /api/apps`、`GET /api/apps/{id}`、`PUT /api/apps/{id}`、`DELETE /api/apps/{id}`。
- 响应结构：管理接口、登录/登出接口统一 `{ code, message, data, errors? }` 包装，成功 `code=0`；错误 HTTP 状态与稳定业务码：400（40001 校验/参数错误、字段级 `errors`）、401（40101 未认证/令牌失效/登录失败）、404（40401 不存在）、409（40901 唯一冲突）、500（50001 内部错误）；OAuth 端点使用标准 `{ error, error_description }`（400/401）。错误信息可读但不泄露内部原因、密码、令牌、SQL 或堆栈；校验失败不产生部分写入（事务 + 唯一约束）。
- 用户字段与校验：`UserDto {id, username, displayName, enabled, createdAt, updatedAt}`（永不返回密码/哈希）；创建：`username` 3～32 位且匹配 `^[A-Za-z0-9][A-Za-z0-9._-]{2,31}$`（唯一）、`displayName` 1～64、`password` 8～128 且至少一个字母和一个数字、`enabled` 默认 `true`；编辑仅 `displayName`、`enabled`（`username` 不可修改，请求中不提供修改用户名字段）；重置密码 `newPassword` 同密码策略；不存在的用户返回 404。删除/禁用/重置密码的失效语义见 §6.3。
- 应用字段与校验：`AppDto {id, name, code, url, description, createdAt, updatedAt}`；`name` 1～64、`code` 2～32 且唯一（模式 `^[A-Za-z0-9][A-Za-z0-9._-]{1,31}$`）、`url` 必须为绝对 http/https URL（≤512，拒绝 userinfo）、`description` 可空 ≤256；重复编码返回 409，不存在返回 404；应用 CRUD 不读写 OAuth 客户端/白名单/会话/令牌，不改变登录授权。
- 管理 API 访问控制：`/api/users*`、`/api/apps*` 全部要求有效 JWT Bearer 访问令牌（`IamBearer` scheme：校验 HS256 签名、claims/类型、用户存在且启用、`TokenVersion` 与 `ver` 一致、`jti` 未撤销），未带/无效/过期/撤销/用户禁用或删除均返回 401；任何已登录用户均可调用，不返回 403 角色拒绝；用户模型与数据库无角色/管理员字段，访问控制不以 `iam_apps` 记录为依据。登录/授权/令牌端点匿名可访问但完成参数/凭据/令牌校验；userinfo 要求 Bearer（且拒绝 id_token 作为 Bearer）。
- 分页响应 `data: {items, total, page, pageSize}`；列表排序固定按 `createdAt desc, id asc`（保证分页稳定）。输入长度/格式非法均为 400，不执行部分写入。

### 6.6 配置项、客户端注册与回跳白名单

**配置来源**：`appsettings.json` + `appsettings.Development.json` + 环境变量（.NET 约定 `Iam__Section__Key` / 嵌套数组索引如 `Iam__OAuth__Clients__0__ClientId`）。敏感值（初始用户密码、JWT 签名密钥等）仅由环境变量或未入库的本地开发配置提供；仓库不提交明文生产密钥；开发默认值明确标注。JWT 签名密钥 `Iam:Jwt:SigningKey` 仅存于后端配置/环境变量，不入库、不进前端。

**配置键（默认值/示例）**

```json
{
  "Urls": "http://localhost:5000",
  "Iam": {
    "Database": { "Path": "data/nexus-iam.db" },
    "Auth": {
      "SessionLifetimeMinutes": 480,
      "AccessTokenLifetimeMinutes": 60,
      "AuthorizationCodeLifetimeSeconds": 60,
      "CookieName": "nexus_iam_session",
      "CookieSecure": false
    },
    "Jwt": {
      "SigningKey": "<仅 appsettings.Development.json 的开发默认值，至少 32 字节；生产必须由环境变量 Iam__Jwt__SigningKey 提供>",
      "ClockSkewSeconds": 0
    },
    "OAuth": {
      "Issuer": "http://localhost:5000",
      "SsoLoginUrl": "http://localhost:5668/login",
      "Clients": [
        { "ClientId": "iam-admin", "Name": "IAM 管理后台" },
        { "ClientId": "file-admin", "Name": "文件管理后台" }
      ],
      "RedirectWhitelist": {
        "iam-admin": ["http://localhost:5666/"],
        "file-admin": ["http://localhost:5667/"]
      }
    },
    "Seed": {
      "InitialUser": {
        "Username": "admin",
        "DisplayName": "平台管理员",
        "Password": "Admin@123456",
        "Enabled": true
      },
      "DefaultApps": [
        { "Name": "IAM 管理后台", "Code": "iam-admin", "Url": "http://localhost:5666/", "Description": "Nexus IAM 管理后台" },
        { "Name": "文件管理后台", "Code": "file-admin", "Url": "http://localhost:5667/", "Description": "Nexus 文件管理后台" }
      ]
    }
  }
}
```

- 上例中 `Seed.InitialUser.Password` 与 `Jwt.SigningKey` 仅出现在 `appsettings.Development.json` 并明确注释「仅本地开发默认值，生产必须通过环境变量覆盖」；基础 `appsettings.json` 不包含开发密码与签名密钥。`Urls` 亦可用 `ASPNETCORE_URLS` 环境变量设置。生产环境必须提供安全的 `Iam__Jwt__SigningKey`（至少 32 字节），非 Development 环境使用仓库内开发默认密钥或缺失/过短时启动失败。
- 启动配置校验（fail-fast，记录清晰非敏感错误）：`Jwt:SigningKey` 非空且 UTF-8 长度 ≥32 字节；`Jwt:ClockSkewSeconds` 非负；`ClientId` 非空且唯一；`RedirectWhitelist` 的键必须对应已注册客户端；每个白名单 URI 必须为绝对 http/https URL、无 userinfo、无 fragment、无重复；白名单按完整字符串**精确匹配**，不支持通配/前缀；客户端注册与白名单完全独立于应用管理清单，且只由授权端点读取。对无效配置应启动失败而不是放行。
- 配置项变更后的重启/重新初始化行为：SQLite 路径变更会使用新文件（首次启动自动迁移+种子）；客户端/白名单/生命周期/JWT 配置即时在下一次请求生效；更换 JWT 签名密钥会使已签发令牌失效（需重新登录）；重启不破坏已有 SQLite 数据。
- 初始用户默认开发账号：用户名 `admin`，密码 `Admin@123456`（仅 `appsettings.Development.json`，文档与 README 明确标注仅开发使用；无角色）；默认应用见 §6.3。

### 6.7 前端设计：三应用认证接入与管理页面

**通用约束**

- 三个应用保持独立安装/构建、端口（`iam-admin` 5666、`file-admin` 5667、`sso` 5668）与现有脚本 `corepack pnpm typecheck`、`corepack pnpm build`；所有命令在各自 app 根目录执行（ADR-0001）；不新增共享前端 workspace、不修改 `vendor/vben`。
- 前端不持有任何 OAuth client secret 或 JWT 签名密钥；PKCE S256 使用浏览器 Web Crypto（`crypto.getRandomValues`、`crypto.subtle.digest('SHA-256')`）生成 `code_verifier`/`code_challenge`/`state`，并使用 `crypto.getRandomValues` 生成 `nonce`（与 state 同法，每次授权刷新）。Web Crypto 要求安全上下文：`localhost` 或 HTTPS；Chrome/Edge 最新版支持。`id_token` 前端仅做解码与 claims 校验（无签名验证，见 §6.4），不作为 API 访问依据。
- 开发环境每个应用 Vite 增加/调整 `/api` 代理，将带 `/api` 前缀的请求转发到 `http://localhost:5000`（不重写 `/api`，保留后端路径）；代理目标可通过非 `VITE_` 环境变量 `IAM_BACKEND_URL` 覆盖（默认 `http://localhost:5000`，不进入前端产物）。`VITE_NITRO_MOCK=false`，并移除 admin Vite 配置中的 Nitro mock 选项与 mock 端口（不再启动 5321/5322）。

**环境变量（admin 应用）**

| 变量 | iam-admin | file-admin | 说明 |
| --- | --- | --- | --- |
| `VITE_PORT` | `5666` | `5667` | 保持既有开发端口 |
| `VITE_GLOB_API_URL` | `/api` | `/api` | 业务/管理 API 同源前缀 |
| `VITE_ROUTER_HISTORY` | `hash` | `hash` | 保持 hash 路由与深链 |
| `VITE_NITRO_MOCK` | `false` | `false` | 停用 Vben Nitro mock |
| `VITE_SSO_LOGIN_URL` | `http://localhost:5668/login` | 同左 | SSO 登录页地址（登出/错误回退） |
| `VITE_IAM_ISSUER` | `http://localhost:5000` | 同左 | 授权端点 base（生产按部署配置） |
| `VITE_IAM_CLIENT_ID` | `iam-admin` | `file-admin` | 后端配置中的公开客户端标识 |
| `VITE_IAM_REDIRECT_URI` | `http://localhost:5666/` | `http://localhost:5667/` | 固定回调根地址，必须与后端白名单精确匹配 |

- `.env.production` 同样配置 `VITE_IAM_ISSUER`、`VITE_IAM_CLIENT_ID`、`VITE_IAM_REDIRECT_URI`（按部署环境填写；无 secret）；`VITE_GLOB_API_URL=/api` 由网关转发。
- `apps/sso`：删除 `.env.development` 中 `SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST`；新增可选的 `VITE_IAM_API_BASE=/api`（默认向同源 `/api/auth/login` 发请求）；Vite 代理 `/api` → `IAM_BACKEND_URL`（默认 `http://localhost:5000`）；移除 `dev/sso-mock.ts` 及 `jsonwebtoken`/`@types/jsonwebtoken` 依赖与相关构建配置（lockfile 同步更新）。

**apps/sso 登录页**

- 页面读取 `return_to` 查询参数（后端授权端点生成的 authorize URL）与可选错误标记（如回调失败时 admin 跳转带来的 `error=oauth_failed`/`session_expired`）；缺少/空 `return_to` 时显示可读提示并禁用提交（不自行构造授权地址）。清理错误参数避免刷新重复提示（沿用现有 `history.replaceState` 行为）。
- 表单提交 `POST /api/auth/login`（同源 `/api` 代理，`Content-Type: application/json`，`credentials: 'include'`，body `{username, password, returnTo}`）；HTTP 200 且 `code===0` 时读取 `data.redirectUrl`，校验为字符串后 `window.location.replace(redirectUrl)`（只执行服务端返回地址，不在前端拼接 token）；401/400/网络错误/响应异常显示可读错误（优先 `data.message`，否则通用错误），停留在登录页可重试。
- 移除页面中写死 mock 账号提示（admin / 123456 等）与「Mock」页脚；保留 `Referrer-Policy: no-referrer`。不再调用 `/api/sso/login` 或 `sso_token`。

**admin 认证辅助（`apps/iam-admin` 与 `apps/file-admin` 各自 `src/utils/oauth.ts`，替换现有 `src/utils/sso.ts` 职责）**

- `beginAuthorization(returnTo)`：生成 `state`（随机 32 字节 base64url）、`nonce`（随机 32 字节 base64url，1～512 字符）、PKCE `code_verifier`（43～128 位 base64url）及 `code_challenge=BASE64URL(SHA256(verifier))`；将 `{state, nonce, codeVerifier, redirectUri, returnTo, createdAt}` 存入本应用命名空间的 `sessionStorage`（单条 pending，键含应用前缀如 `nexus:iam-admin:oauth-pending`），并返回 `${VITE_IAM_ISSUER}/api/oauth/authorize?...`（`response_type=code&client_id&redirect_uri&state&nonce&code_challenge&code_challenge_method=S256&scope=openid%20profile`）；整页跳转。
- `handleAuthorizationCallback()`（在创建/安装路由前的 bootstrap 调用）：若 URL 查询含 `code`/`state`，立即用 `history.replaceState` 去除这两个参数（保留 hash 与其他查询）；读取 pending 并校验 `state` 完全一致、记录未超过 10 分钟、`redirect_uri` 与当前 `VITE_IAM_REDIRECT_URI` 一致，否则按失败处理；使用 `fetch('/api/oauth/token', {method:'POST', headers:{'Content-Type':'application/x-www-form-urlencoded'}, body})` 以 `grant_type=authorization_code&code&redirect_uri&client_id&code_verifier` 换取 `{access_token, id_token, token_type, expires_in, scope}`（不走 Vben 请求拦截器、不自动携带 401 重定向逻辑）；对 `id_token` 做 base64url 解码与 JSON 结构校验，校验 `iss` 等于 `VITE_IAM_ISSUER`、`aud` 等于 `VITE_IAM_CLIENT_ID`、`exp`/`iat` 有效、`token_use="id"`、`nonce` 与 pending 完全一致，可选/推荐用 Web Crypto 校验 `at_hash` 与 `access_token` 一致；从 `sub`/`preferred_username`/`name` 映射为 Vben `UserInfo`（`userId: sub`、`username`、`realName: name`、`roles: []`，`homePath` 取默认首页/可选配置）；`id_token` 解码后即丢弃、不持久化（页面刷新如需恢复用户信息则调用 `GET /api/oauth/userinfo`（Bearer））。写入 `accessStore.setAccessToken(access_token)`、`accessStore.setAccessCodes([])`、`userStore.setUserInfo`；删除 pending；返回并暂存内部 `returnTo` 供路由就绪后恢复。失败（网络/非 2xx/state 校验失败/token 交换失败/id_token 校验失败/userinfo 回退失败）时清理 pending 与本地登录态，不设置 token，跳转 SSO 登录页并带错误标记（见下），避免白屏与自动循环。
- `returnTo` 仅接受站内路由路径（以 `/` 开头且不以 `//` 开头、不含 scheme/`\\`），恢复时调用 `router.replace(returnTo)`；无有效 `returnTo` 时回退 `preferences.app.defaultHomePath`（`/analytics`）或现有默认首页。深链示例：访问 `/#/workspace` 未登录 → 守卫保存 `returnTo=/workspace` → 授权回调后恢复 `/#/workspace`。
- 路由守卫（`src/router/guard.ts`）：`/auth/*` 认证路由仍统一由 SSO 负责；无 `accessToken` 访问受保护页面/本地登录路径时，以当前 `to.fullPath` 作为 `returnTo` 调用 `beginAuthorization` 整页跳转授权端点（不再用 `redirect_uri` 携带动态深链或 `sso_token`）；有 token 访问 `/auth/*` 时跳首页；`ignoreAccess` 路由保持原行为。访问路由生成沿用 frontend 模式（`generateAccess`），`roles: []` 与空 `accessCodes` 下所有无角色限制的既有路由与新增 IAM 管理路由可访问；不调用 `/api/menu/all`、不再调用 `/api/auth/codes`。
- `request.ts`：移除 `refreshTokenApi` 与刷新令牌调用（`enableRefreshToken` 保持 `false`，后端不提供刷新端点）；错误信息提取更新为 `responseData?.message ?? responseData?.error?.message ?? responseData?.error ?? fallback`（兼容管理 API 包装与 OAuth 结构）；401 处理调用 `handleUnauthorized()`（非 `authStore.logout()`）：标记/清理本地 token 与用户信息，不删除 SSO 会话；若 SSO 会话仍有效则重新走 `beginAuthorization(当前站内路径)` 自动获取新授权码并恢复页面（无需重新输入密码），若会话失效授权端点会 302 到 SSO 登录页；循环保护：记录最近一次 401 重授权时间戳（sessionStorage），同一应用 10 秒内再次 401 时不再自动跳转授权端点，而是清理本地状态并直接跳到 SSO 登录页（带可读错误标记），由用户手动重试；bootstrap 回调初始化阶段用标记抑制并发 401 触发重复跳转（沿用 `isSsoBootstrapping` 思路）。
- 登出（`store/auth.ts` 与布局 `logout`/`clear-preferences-and-logout`）：调用 `POST /api/auth/logout`（`fetch`，带当前 `Authorization: Bearer <access_token>` 与 `credentials: 'include'`；失败不阻塞登出）→ 后端将当前令牌 `jti` 写入撤销表并删除 SSO 会话（仅当前应用令牌失效，不广播其他应用：无 SLO）→ 清除所有本地 store、token、pending/重授权标记 → 通过 `beginAuthorization` 生成新授权地址并整页跳转到 `${VITE_SSO_LOGIN_URL}?return_to=<encoded authorize URL>`（SSO 会话已删除，登录页要求重新输入账号密码；也可直接跳授权端点，但先到登录页确保不出现自动循环并展示表单）；再次访问受保护页面需重新认证。
- 回调失败/登录失败处理：state 不匹配、token 交换失败（如授权码过期/重放）、id_token claims/nonce/at_hash 校验失败、userinfo 回退失败或网络不可用时，清理 pending 与本地登录态，生成新的授权地址（新 state/nonce/PKCE）并以 `error=oauth_failed` 跳转到 SSO 登录页（`return_to=<encoded authorize URL>`）；SSO 页展示可读错误且不自动跳转，用户可手动重试；若后端不可用，登录页提交显示网络错误，不会白屏或循环。
- 移除 mock 依赖：
  - 删除 `apps/sso/dev/sso-mock.ts` 及相关 Vite 插件引用与依赖；
  - `apps/sso/src/App.vue` 移除 mock 账号提示与 mock footer；
  - admin 的 `src/views/_core/authentication/login.vue` 中 `MOCK_USER_OPTIONS` 与写死密码 `123456` 等 mock 登录账号展示/逻辑移除（本地登录路由仍由守卫拦截至 SSO；不改 `vendor/vben` 内同源模板）；检查 `code-login`/`qrcode-login`/`register`/`forget-password` 等 app 级页面无写死 mock 凭据；
  - `src/api/core/auth.ts` 的 `/auth/login`、`/auth/refresh`、`/auth/logout` mock 调用移除/改写（登出改由 `fetch('/api/auth/logout')` 或对应模块调用）；`src/api/core/user.ts` 不再调用 Vben mock `/user/info`（用户信息优先从 id_token claims 解码映射，刷新或回退时由 `oauth.ts` 调 `/api/oauth/userinfo`）；`src/api/core/menu.ts` 的 `/menu/all` 不再调用；`bootstrap.ts` 改为上述回调消费流程。

**iam-admin 用户管理与应用管理页面（FS-10）**

- 路由：新增 `src/router/routes/modules/iam.ts`，注册 `/iam/users`（用户管理）与 `/iam/apps`（应用管理），使用 `BasicLayout` 布局与 `$t` 标题，加入所有已登录用户可见菜单（无 `roles`/权限元数据限制）；不删除既有 dashboard/demos 路由。
- API 模块：`src/api/iam/users.ts`、`src/api/iam/apps.ts`，基于现有 `requestClient`（`baseURL=/api`）封装列表/详情/创建/更新/删除/重置密码调用，类型与 API 契约字段一致；请求成功按现有 `{code:0,data}` 拦截器返回 `data`；错误由统一拦截器提取 `message` 并以 Ant Design Vue `message`/表单错误展示。
- 页面（`src/views/iam/users/index.vue`、`src/views/iam/apps/index.vue`，使用 Ant Design Vue 组件与现有 Vben 风格，不新增 UI 依赖）：
  - 用户管理：关键词（用户名）检索 + 查询/重置；表格列：用户名、显示名、启用状态、创建/更新时间、操作；分页（`page`/`pageSize`）切换与总数展示；新建弹窗（用户名、显示名、密码、启用状态；前端必填/长度/密码策略校验，提交后刷新列表）；编辑弹窗（显示名、启用状态；用户名只读）；重置密码弹窗（新密码确认；成功提示；不显示密码）；删除二次确认；重复用户名（409）与字段错误（400）在弹窗/消息中可读展示；操作后刷新列表；加载中与空状态处理。
  - 应用管理：关键词（名称/编码）检索 + 查询/重置；表格列：名称、编码、地址、描述、创建/更新时间、操作；分页；新建/编辑弹窗（名称、编码、地址、描述，必填与 URL 校验）；删除二次确认；重复编码（409）与非法输入（400）可读展示；操作后刷新列表。页面不提供 OAuth 客户端、白名单或登录开关配置入口（保持解耦与不涉及范围）。
- 国际化：在 `src/locales/langs/zh-CN/page.json`、`en-US/page.json` 增加 `iam` 相关标题/字段/操作文案；错误消息优先展示后端 `message`。
- `apps/file-admin` 不新增管理页面，仅接入 §6.7 的认证改造并保持既有功能/路由。

### 6.8 失败路径、错误处理与兼容性

| 场景 | 后端行为 | 前端行为 |
| --- | --- | --- |
| 用户名/密码错误、不存在、禁用、已删除（登录） | 统一 401 通用消息「用户名或密码错误」，不创建会话/Cookie | SSO 登录页显示可读错误并停留，可重试；URL 无 token |
| `returnTo` 缺失/非法/开放重定向尝试 | 400 包装错误；不创建会话 | 登录页禁用提交或显示错误；admin 不构造非法 `return_to` |
| 非法 client / 未登记或非法 `redirect_uri` / 缺少 state/PKCE / 非 S256 | 400 标准 OAuth 错误 JSON，不跳转、不签发授权码 | 调用方展示可读错误（正常流程不会命中）；不循环 |
| 授权码过期/重放/无效/跨客户端/重定向不匹配/PKCE 失败/会话已退出 | 400 `invalid_grant`，不签发令牌 | 回调失败：清理状态，跳 SSO 登录页带错误，手动重试 |
| state 不匹配/过期 | 不适用（state 由前端生成与校验）；后端校验授权码绑定参数 | 拒绝回调、清除 pending 与本地登录态，跳 SSO 登录页带错误，无自动循环 |
| 令牌过期/撤销/伪造/篡改/类型混淆（如 id_token 当 Bearer）/用户禁用或删除 | 受保护 API 返回 401（包装错误），OAuth userinfo 返回 401 OAuth 错误；JWT 校验失败（签名/alg/typ/iss/aud/exp/必需 claims/TokenVersion/撤销）均不泄露细节 | 清理本地登录态，重建授权（会话有效则自动回跳，否则登录页）；10 秒内重复 401 进入登录页防循环 |
| id_token 校验失败（claims/nonce/at_hash 不合） | 令牌端点已返回响应但前端拒绝使用 | 清理 pending 与本地登录态，不设置 token，跳 SSO 登录页带错误标记，不自动循环 |
| 登出 | 将当前有效 access token 的 `jti` 哈希写入 `iam_revoked_tokens`（该令牌立即 401）；删除当前会话；过期 Cookie；幂等 200；不广播其他应用令牌（无 SLO） | 清理全部本地状态，跳 SSO 登录页（新 `return_to`）；再次访问受保护页需重新登录 |
| 重复用户名/应用编码、非法输入、不存在资源 | 409 / 400 / 404 包装错误与 `message`/`errors`；不部分写入 | 管理页面表单/消息显示可读错误；列表不变 |
| 应用清单 CRUD | 仅操作 `iam_apps`；不读取/修改 OAuth 配置、白名单、会话/令牌；登录与授权不受影响 | 管理页面只展示/操作台账字段 |
| 后端不可用/5xx | 不建立登录态、不部分写入；错误响应不含敏感信息 | SSO/管理页显示可读错误，不白屏、不循环；回调失败按上跳登录页 |

**兼容性**

- 无既有生产 API/数据兼容要求；开发期 `POST /api/sso/login`、`sso_token` URL 传递、Vben mock `/api/user/info`、`/api/auth/codes` 与 mock 账号/密钥被真实流程替代，不再提供（不兼容旧 mock）。`apps/sso` 删除 mock 文件与依赖；admin 停止 Nitro mock 并设置 `VITE_NITRO_MOCK=false`，生产构建不含 mock 实现/写死账号/mock 密钥或 JWT 签名密钥。
- 令牌响应契约：`POST /api/oauth/token` 返回 JWT `access_token`、JWT `id_token`（HS256）、`token_type="Bearer"`、`expires_in`、`scope`；不提供刷新令牌；`id_token` 仅用于前端身份展示，API 仅接受 access token。
- 保留三个应用启动命令、独立安装构建、开发端口 5666/5667/5668、hash 路由深链往返与未登录→SSO→回跳、登出/401→SSO 行为；`file-admin` 既有功能/路由不变；`vendor/vben` 原样；不改历史变更记录与 ADR-0001。
- 数据兼容：新增 SQLite 数据库，无历史业务数据迁移；旧 mock 账号不迁移；SQLite 数据文件删除会重置为初始种子（文档说明）。配置无效时启动失败（fail-fast，含 JWT 密钥缺失/过短/非开发环境使用开发默认值），已有数据路径变更需显式配置。
- 浏览器兼容：Chrome/Edge 最新版；依赖 Web Crypto（`localhost`/HTTPS 安全上下文）用于 PKCE、`at_hash` 等。开发期 Cookie 依赖 `localhost` 跨端口共享；生产 HTTPS/域名/Cookie 域配置属于后续部署范围，文档需给出 `CookieSecure=true`、HTTPS 与安全密钥注入提示。
- 性能/一致性：SQLite 单文件、单写者；受保护请求每次需查询用户状态/`TokenVersion` 与 `iam_revoked_tokens`（`JtiHash` 唯一索引）；在会话/授权码/撤销哈希列与分页查询上建索引，列表默认 20、最大 100；无缓存/分布式组件；写操作事务与唯一约束保证原子性；过期记录无后台清理任务（按逻辑过期判断，登出/令牌签发/启动等写路径机会性清理过期撤销记录），不阻塞功能。

### 6.9 安全与权限影响

- 认证与权限：真实凭据校验 + 密码哈希；SSO 会话 Cookie（HttpOnly、SameSite=Lax、Secure 可配）；授权端点仅在有效 Session + 合法客户端/白名单/PKCE/state（及可选 nonce）下签码；管理 API 一律 Bearer JWT 认证（401），本期无角色/管理员字段，任何已登录用户可 CRUD（已批准边界，风险留给后续需求）。
- 防攻击措施：固定 `redirect_uri` 精确白名单 + 拒绝非法 scheme/userinfo/fragment；`return_to` 仅接受配置 Issuer 下 `/api/oauth/authorize`；`state` 必填且前端一次性校验；`nonce` 可选但前端每次生成并校验；PKCE S256 必选；授权码一次性短时效（60s 可配置）原子消费；JWT 固定 HS256、绝不接受 `alg=none`/其他算法，校验 `typ`/`token_use`/`iss`/`aud`/`exp`/`nbf`/必需 claims，防止 id_token 当作 access token；JWT 签名密钥仅后端配置/环境变量（不入库、不进前端、不进日志/错误），缺失/过短/非开发使用开发默认值启动失败；用户 `TokenVersion` + 用户启用/存在性检查 + `jti` 撤销表实现禁用/删除/重置/登出即时失效；SSO 会话/授权码随机 256-bit 且数据库仅存哈希，JWT 不落库；密码与令牌不进日志/响应错误；敏感响应 `no-store`；输入长度/格式校验与 EF 参数化查询；无 CORS 放宽。
- 已知限制（如实记录）：前端无签名密钥且无发现文档/JWKS，无法对 `id_token` 做密码学签名验证，仅做 claims/nonce/`at_hash` 校验并依赖同源受信令牌端点响应；`id_token` 不作 API 授权依据；无自动密钥轮换；不检查 access token 的 `sid` 会话以避免 SLO；这些边界在 ADR-0002 与测试计划风险中记录。
- 开发默认值（`admin / Admin@123456`、开发 JWT 签名密钥）仅用于本地开发且文档明确标注；仓库不提交明文生产密钥；前端环境无任何 client secret 或签名密钥。未实现刷新令牌/SLO/发现文档/同意页/角色权限，避免超出已批准范围。
- 服务端仅监听开发地址（默认 `http://localhost:5000`）与前沿：本地开发默认 HTTP/CookieSecure=false 属开发便利，生产加固不在本期范围，须在文档中注明上线前必须启用 HTTPS、`CookieSecure=true`、注入安全 `Iam__Jwt__SigningKey` 并替换初始用户密码。

### 6.10 受影响当前有效文档同步方案（实现完成后执行，本设计阶段不改写）

| 文档 | 同步内容（实施完成后） |
| --- | --- |
| `docs/modules/iam/design.md`（当前为空目录，新建） | IAM 模块职责/边界、后端分层与工程落点、数据模型、认证与 OAuth 流程、配置键与开发默认值、运行/迁移/种子说明、测试与验证入口 |
| `aspnet-core/README.md` 或宿主目录 README（新建，具体以 Plan 为准） | .NET/ABP 构建、启动、运行配置说明、SQLite 路径与重置、初始用户（开发默认值仅开发使用）、迁移/种子、端口与代理说明 |
| `docs/modules/frontend/design.md` | 用真实 OAuth2/OIDC 授权码 + PKCE 流程替换 mock SSO 描述；三应用环境变量与 `/api` 代理；`iam-admin` 用户/应用管理页面；`file-admin` 仅认证变化；移除 Nitro mock 说明 |
| `docs/modules/frontend/features/sso-login/requirements.md`、`design.md`、`test-plan.md`、`api-contract.yaml` | 当前有效文档同步为真实 IAM 登录/授权码流程、首次登录/登出/401/深链行为、真实 API 契约（指向/引用本变更 API 契约）与测试策略；历史 `changes/0001-sso-mock-login.md` 保持不改写 |
| `docs/architecture/overview.md`、`module-boundaries.md`、`technology-stack.md` | 补充 IAM 后端、前端与 IAM 的边界/依赖方向（仅公开 API 契约）、.NET 8/ABP 8.3/EF Core SQLite/Vue 技术栈与端口/运行关系 |
| `README.md`、`apps/README.md`、`apps/sso/README.MD` | 更新快速开始（先启动 IAM 后端 5000，再启动前端）、配置与开发账号说明（移除 mock 账号表/Mock 闭环描述，初始开发账号标注仅开发）、真实登录流程与命令 |
| `docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md` | 本设计新建并按 Gate 4 裁决修订；已随 Gate 4 重新评审获批（2026-12-15）；原未批准的不透明令牌草案文件已重命名替换 |
| 不得改写 | 历史变更记录（`ARCH-CHG-0001`～`0008`、`FUNC-CHG-0001`）、已批准 ADR-0001、范围外文档及其他无关文档正文；仅同步上表列出的当前有效文档 |

- 同步触发：FS-12 实施收尾步骤；验证方式见测试计划 Static Analysis（文档存在、链接有效、mock 旧描述/密钥/账号已移除、历史记录未变更）。本设计阶段仅创建本变更的设计/契约/测试计划/ADR 配套文件并更新关联表链接，不改写上述当前有效文档正文。

### 6.11 功能切片设计响应（FS-1～FS-12）

| FS | 设计响应（组件 / 契约 / 数据） | 验收映射与验证 |
| --- | --- | --- |
| FS-1 | §6.2 后端工程布局、.NET 8/ABP 8.3/EF Core SQLite/JwtBearer JWT 依赖、Host 监听 5000；§6.3 迁移 `Database.Migrate()` 与持久化；API 契约全部端点（含 JWT/id_token）；不新增顶层目录/非 SQLite 数据库 | AC-S1：Build Verification（`dotnet build` 计划）+ Integration（启动/HTTP/迁移）+ Static（目录/依赖检查） |
| FS-2 | §6.3 `iam_users`（含 `TokenVersion`）+ 密码策略/哈希；§6.5 用户 API（分页/用户名检索/CRUD/密码重置/启用状态/错误码）；禁用/删除/重置递增 `TokenVersion`、撤销会话/授权码并使旧 JWT 立即失效 | AC-S3、AC-S4、AC-S5、AC-S6：Integration Test（+ Unit 校验器/JWT 版本失效） |
| FS-3 | §6.3 `iam_sessions`；§6.4 `POST /api/auth/login` 与 SSO Cookie；§6.5 通用登录失败；前端登录页调用 `/api/auth/login`（§6.7） | AC-S7、AC-S8、AC-S6：Integration Test；前端静态/构建 |
| FS-4 | §6.6 `Iam:OAuth:Clients` 与 `RedirectWhitelist` 独立配置、启动校验、精确匹配、无管理界面；OAuth 客户端注册与 `iam_apps` 解耦 | AC-S9、AC-S10：Integration Test（配置/非法 redirect 400/解耦）+ Static（无管理入口/独立配置） |
| FS-5 | §6.4 OAuth 端点全流程（authorize/token/userinfo）、PKCE S256、state、可选 nonce、一次性 60s 授权码、HS256 JWT access token + id_token（claims/验签/校验/密钥配置/即时撤销）、无刷新令牌/发现文档（含 JWKS）/同意页/SLO；前端 oauth.ts 回调、令牌交换与 id_token 校验（§6.7） | AC-S11～AC-S14：Integration Test（授权码/令牌端点错误/JWT 与 id_token 校验/401/无扩展）+ Static/Build（前端契约与端点路径） |
| FS-6 | §6.5 管理 API `IamBearer` JWT 认证处理器（签名/claims/用户状态/TokenVersion/jti 撤销）、401 包装；无角色字段；用户模型/API 响应不含角色；不以 `iam_apps` 作授权依据；前端 401 进入重新授权 | AC-S15、AC-S16、AC-S25：Integration Test + Static |
| FS-7 | §6.3 `iam_apps`；§6.5 应用 CRUD 校验/409/404；应用服务不依赖 OAuth 配置/白名单/会话令牌 | AC-S17、AC-S18：Integration Test（含应用 CRUD 不影响授权/白名单）+ Static（解耦依赖检查） |
| FS-8 | §6.3 Seed（初始用户配置化、默认应用种子、幂等、不覆盖已有数据）；§6.6 配置键与开发默认值注释（含 `Iam:Jwt:SigningKey` 仅开发默认、启动校验）；`appsettings.Development.json` 仅开发默认密码与开发签名密钥 | AC-S2、AC-S19：Integration Test（首次/重复/重启/配置）；Static（默认值标注/密钥检查） |
| FS-9 | §6.7 三应用接入（sso 登录页、admin `oauth.ts`/守卫/bootstrap/request/环境变量与 `/api` 代理、移除 Nitro mock/mock 账号/`sso_token`）；`file-admin` 仅认证变化；`vendor/vben` 不改；端口保持；id_token 前端解码校验 claims/nonce/at_hash 并映射 UserInfo | AC-S20～AC-S22：Integration（后端 OAuth 链路模拟）+ Static（源码/配置/产物无 mock、无签名密钥）+ Build（三应用 typecheck/build）；浏览器 UI 缺口见 §6.12/§6.13 |
| FS-10 | §6.7 iam-admin 路由 `/iam/users`、`/iam/apps`、API 模块、Ant Design Vue 页面（列表/分页/检索/新建/编辑/删除/重置密码/启用状态/错误展示），无角色限制；无 OAuth 配置管理入口 | AC-S23、AC-S24、AC-S25：Integration（后端 CRUD/401）+ Static（路由/组件/API 引用）+ Build；浏览器交互缺口见 §6.13 |
| FS-11 | §6.4 登出端点（当前 JWT `jti` 写入 `iam_revoked_tokens` 立即撤销当前令牌 + 删除当前会话 + 清 Cookie，无 SLO）；§6.7 admin `authStore.logout` 调用与清理回 SSO、401 重新授权与循环保护、bootstrap 回调失败处理 | AC-S14、AC-S26、AC-S27：Integration（登出/401/重新授权/无 SLO）+ Static（前端调用/循环保护）；浏览器流程缺口见 §6.13 |
| FS-12 | §6.6 配置键/开发默认值/生产密钥约束（含 JWT 签名密钥不入库/不进前端）；§6.10 文档同步方案；新增 `aspnet-core` README/配置说明；`docs/modules/iam/design.md` 等实施后同步 | AC-S28、AC-S29：Static Analysis（配置/文档/链接/历史未改）+ Build；兼容/端口回归 |

### 6.12 验收标准（AC-S1～AC-S29）验证方式

**验证分类与设施说明**

- **Unit Test**：后端 `Nexus.Iam.Tests`（xUnit，Gate 4 已批准新增工程，当前仓库尚无 aspnet-core 工程/测试工程，现阶段无法执行）。覆盖校验器、密码哈希、PKCE/at_hash、JWT 签发/验签/claims/类型/过期/密钥配置校验、TokenVersion 等纯逻辑。
- **Integration Test**：后端 `Nexus.Iam.IntegrationTests`（Gate 4 已批准新增工程，WebApplicationFactory + 临时 SQLite 文件，当前无可执行工程）。覆盖 HTTP API、持久化、OAuth/JWT/id_token 流程、撤销与权限 401；**当前仓库无 aspnet-core 工程，`dotnet build`/`dotnet test` 现阶段无法执行**，实施并按 Plan 创建工程后执行。
- **Static Analysis**：现有三应用 `corepack pnpm typecheck`（各 app 根目录 CWD）可执行；文档/链接/无 mock 产物/依赖方向/`vendor/vben` 未改/JWT 密钥不入库不进前端等静态检查待测试用例与 Plan 落地具体命令。前端无单元测试框架，本变更不新增。
- **Build Verification**：前端三应用 `corepack pnpm build`（现有可执行命令，各 app 根目录 CWD）；后端 `dotnet build aspnet-core/Nexus.Iam.sln`（计划命令，当前不可执行）。
- **前端浏览器行为缺口**：仓库无前端单元/E2E 框架且本期明确不引入；AC-S20、21、23、24、25、26、27 中涉及真实浏览器渲染、书签深链导航、页面点击与 UI 状态流转的用户可见部分，无法由四类现有设施自动执行。这些 AC 的服务端契约/API 流程由 Integration Test 覆盖，前端接线/无 mock/组件/路由/id_token 解码校验由 Static Analysis + Build 覆盖；Gate 4 已接受该真实浏览器 UI 验收缺口，测试用例阶段按工作流如实处理（返回 `needs_input`/`BLOCKED`，不以人工测试或 `UNVERIFIED` 代替，不伪造证据）。详见测试计划 §8。

| AC-S | 设计响应与验证规划（当前状态如实标注） |
| --- | --- |
| AC-S1 | 后端 §6.2/§6.3：`dotnet build aspnet-core/Nexus.Iam.sln`（Build Verification，实施后可用，当前无工程无法执行）通过；Integration Test 启动 Host 并请求端点；Static Analysis 检查仓库仅新增 `aspnet-core` 允许路径、无 SQLite 之外数据库引用 |
| AC-S2 | Integration Test：临时 SQLite 文件首次启动迁移+种子；同文件重启保留数据；重复执行种子/二次启动无重复、不破坏数据（§6.3） |
| AC-S3 | Integration Test：`GET /api/users` 分页/按用户名检索/非法分页 400；响应无 `password`/哈希；不存在用户 404（§6.5） |
| AC-S4 | Integration Test：创建（默认启用）/查看/编辑显示名与启用状态/重置密码/删除；新用户用用户名密码登录 SSO（§6.4/§6.5）；Unit 密码/字段校验 |
| AC-S5 | Integration Test：重复用户名 409、必填缺失/格式非法 400、失败无部分写入（列表/数据不变）；Unit 校验器（§6.5） |
| AC-S6 | Integration Test：禁用/删除/重置密码后登录 401 且无会话；禁用前签发的 access token/JWT 与 SSO 会话在后续管理 API/userinfo/授权请求中被拒绝；禁用后重新启用旧令牌仍失效（`TokenVersion` 已递增）；删除后 JWT 因用户不存在 401；重置密码后旧令牌 401、旧会话失效、旧密码不可登录（§6.3/§6.4） |
| AC-S7 | Integration Test：登录建会话 Cookie；同会话下对 `iam-admin`、`file-admin` 两客户端经 authorize 获取授权码并换 JWT 令牌无需再次登录（§6.4） |
| AC-S8 | Integration Test：错误密码/不存在/禁用/删除统一 401 可读错误且不建会话；无/过期/撤销会话请求 authorize 302 到 SSO 登录页（§6.4） |
| AC-S9 | Integration Test：配置驱动客户端/白名单、应用 CRUD 前后 authorize 行为不变；Static Analysis：确认无客户端/白名单管理界面、OAuth 代码不引用 `iam_apps`、配置覆盖两个开发地址（§6.6） |
| AC-S10 | Integration Test：未登记/其他客户端/非 http(s)/userinfo/带 fragment/非精确匹配（末尾斜杠/路径差异）redirect_uri 均 400 不跳转不签码（§6.4/§6.6） |
| AC-S11 | Integration Test：authorize（无会话→登录→有会话→302 code+state，含可选 nonce 绑定回传）、token 换取 JWT access_token + id_token（校验 claims/at_hash）、userinfo、logout 端到端流程；Unit 覆盖 JWT 签发/claims（§6.4） |
| AC-S12 | Integration Test：授权码重放/过期/随机无效/跨客户端/redirect_uri 不一致均 `invalid_grant`；非法 client/redirect 不签码（§6.4） |
| AC-S13 | Integration Test：缺少/错误 PKCE 返回 `invalid_grant`；state 必填并原样回传；回调 URL 仅含 code/state 不含 access_token/id_token；JWT 过期/伪造/篡改/错误 alg/错误 typ/token_use/错误 aud/iss/缺 claims 401；id_token 当作 Bearer 被拒绝且 id_token 不可作为 API 凭证；access token 仅经令牌响应体返回、不出现在 URL（§6.4）；Unit 覆盖 JWT 验签与 claims 校验 |
| AC-S14 | Integration Test：`grant_type=refresh_token` 返回 `unsupported_grant_type`；令牌响应无刷新令牌字段；无发现文档（含 JWKS）/同意页端点；令牌过期后经有效 SSO 会话重新 authorize 可取得新令牌；Static 检查无 refresh/发现文档/SLO 实现（§6.4） |
| AC-S15 | Integration Test：未带/无效/过期/撤销 JWT Bearer 访问 `/api/users*`、`/api/apps*` 返回 401；任意普通已登录用户均可 CRUD；响应/DTO/表结构无角色/管理员字段（§6.5） |
| AC-S16 | Integration Test：login/authorize/token 匿名访问并校验参数/凭据；userinfo 无令牌 401；增删改应用后管理 API 认证与授权行为不变（§6.4/§6.5） |
| AC-S17 | Integration Test：应用列表/详情/新增/编辑/删除、必填/格式校验 400、重复编码 409、不存在 404（§6.5） |
| AC-S18 | Integration Test：应用 CRUD 前后 OAuth 客户端/白名单/登录授权（authorize/token）与已有授权流程结果不变（§6.5/§6.6） |
| AC-S19 | Integration Test：配置化初始用户可登录（无角色）、默认应用 `iam-admin`/`file-admin` 存在；重复启动/种子幂等、不覆盖已有记录；开发默认值仅存在 `appsettings.Development.json` 并文档标注（Static 核对，含开发签名密钥仅开发） |
| AC-S20 | Integration Test（后端模拟：authorize→login→code→token（JWT access_token+id_token）→userinfo；固定 redirect_uri 无 hash；回调 URL 仅 code/state 无令牌）；Static Analysis（守卫/oauth.ts 使用 authorize 端点、sessionStorage 保存 state/nonce/PKCE/returnTo、history.replaceState 清 URL、无 `sso_token`、id_token 解码校验 claims/nonce/at_hash、原始 id_token 不持久化、无签名密钥）；Build Verification（三应用 typecheck/build）。**浏览器渲染与深链 UI 存在缺口（Gate 4 已接受）** |
| AC-S21 | Integration Test（同会话先授 `iam-admin` 再授 `file-admin` 免登录；直接无会话访问 file-admin 流程；各自 client_id/aud 正确）；Static Analysis（file-admin 路由/功能未删除、oauth 配置 client_id=file-admin）；Build Verification。**浏览器 UI 缺口（Gate 4 已接受）** |
| AC-S22 | Build Verification（三应用 `corepack pnpm typecheck`/`build`）；Static Analysis（sso 无 mock 插件/jsonwebtoken/账号；admin 无 `/api/sso/login`、`sso_token` 认证、`/api/user/info`、`/api/auth/codes`、`MOCK_USER_OPTIONS`、`123456`、mock secret；dist 无密钥/签名密钥；端口配置保持；vendor 未改） |
| AC-S23 | Integration Test（用户 API 契约路径/字段/错误）；Static Analysis（`/iam/users` 路由、页面、API 模块调用、Ant Design Vue 组件、密码不回显、错误展示逻辑存在）；Build Verification。**浏览器页面交互缺口（Gate 4 已接受）** |
| AC-S24 | Integration Test（应用 API）；Static Analysis（`/iam/apps` 路由、页面、API 模块、表单字段校验与错误展示）；Build Verification。**浏览器页面交互缺口（Gate 4 已接受）** |
| AC-S25 | Static Analysis（页面基于 Ant Design Vue/Vben 结构、`vendor/vben` 无改动 diff、路由无角色限制）；Integration Test（未认证管理 API 401）；Static Analysis（前端 401 触发重新授权/wiring）；**浏览器行为缺口（Gate 4 已接受）** |
| AC-S26 | Integration Test（logout 将当前 JWT `jti` 写入撤销表后该令牌立即 401、删除当前会话、Set-Cookie 清零、再次 authorize 需登录；幂等；无 SLO 广播）；Static Analysis（`authStore.logout` 调用 `/api/auth/logout`、清 store、回 SSO 登录页）；Build Verification。**浏览器流程缺口（Gate 4 已接受）** |
| AC-S27 | Integration Test（过期/伪造/撤销 JWT 401；有效会话重新 authorize 成功；登出后需重新登录；其他应用令牌在无 SLO 下不广播撤销且仍有效至过期）；Static Analysis（401 清理本地态并跳授权/登录页、10 秒循环保护、bootstrap 抑制重复跳转、stub 无 SLO 逻辑）；**浏览器流程缺口（Gate 4 已接受）** |
| AC-S28 | Static Analysis（配置键 `Iam:Database/Auth/Jwt/OAuth/Seed`、开发默认值仅开发并文档标注、仓库无明文生产密钥、签名密钥不入库不进前端/日志、非开发环境使用开发默认密钥启动失败；前端无密钥）；Build Verification（后端构建）；Integration Test 可用自定义配置覆盖默认值并验证 JWT 签名/验签（配置生效） |
| AC-S29 | Static Analysis（实现后检查 `docs/modules/iam/design.md`、`docs/modules/frontend/design.md`、`frontend/sso-login` 当前有效文档、`overview.md`/`module-boundaries.md`/`technology-stack.md`、README/apps README 已同步且链接有效；历史变更记录与 ADR-0001 未改；前端命令/端口保持）；构建回归。**实施前本项为后续步骤，当前文档仍描述 mock 属预期** |

> 结论：后端行为验收可落到 Unit/Integration（Gate 4 已批准新增后端测试工程，当前尚无工程，实施后运行）；前端静态/构建可落到 Static Analysis/Build Verification；前端真实浏览器 UI 行为存在无法由四类现有设施覆盖的缺口，Gate 4 已接受并在测试用例阶段按工作流如实处理（不得虚构通过）。测试计划对本缺口、JWT/id_token 验证项、命令与计划设施有完整说明。

### 6.13 设计决策、开放问题与风险（Gate 4 已确认）

**Gate 4 修订后的设计与实现决策**

1. **ADR-0002 重写为 JWT + id_token 方案（已批准）**：令牌端点同时返回 HS256 签名的 JWT `access_token` 与 JWT `id_token`；保留授权码 + PKCE(S256) + 必填 state + 服务端 SSO 会话；不提供刷新令牌、SLO、发现文档（含 JWKS）、同意页、动态客户端注册；弃用未获批准的不透明访问令牌方案与 `iam_access_tokens` 表，改为 `TokenVersion` + `Enabled`/存在性 + `iam_revoked_tokens`；与 ADR-0001 并存，不修改 ADR-0001。详见 `docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`。
2. **新增后端测试工程（Gate 4 已批准）**：在新建 IAM 后端内增加 `Nexus.Iam.Tests`（Unit）和 `Nexus.Iam.IntegrationTests`（Integration，WebApplicationFactory + 临时 SQLite 文件），使用本地缓存已存在的 xUnit/Mvc.Testing/JwtBearer 包；当前尚无工程，实施后按 Plan 创建并执行。
3. **固定 `redirect_uri` + 前端 `sessionStorage` 恢复深链**：`iam-admin`/`file-admin` 注册根地址（`http://localhost:5666/`、`http://localhost:5667/`），不把 hash/动态路径写入 `redirect_uri`；`returnTo` 仅保存站内路由并在回调后恢复。`return_to` 后端只接受配置 Issuer 下 `/api/oauth/authorize`。
4. **JWT、令牌与会话参数**：
   - 算法固定 **HS256**；签名密钥 `Iam:Jwt:SigningKey`（UTF-8 ≥32 字节）仅后端配置/环境变量提供，**不入库、不进前端、不写日志/错误**；基础 `appsettings.json` 不含密钥，开发默认密钥仅 `appsettings.Development.json` 且非 Development 仍使用该值/缺失/过短时启动失败；`Iam:Jwt:ClockSkewSeconds` 默认 0；本期不做自动密钥轮换。
   - Access token header `alg=HS256`、`typ=at+jwt`，claims `iss`/`sub`/`aud`/`client_id`/`sid`/`jti`/`iat`/`nbf`/`exp`/`scope`/`ver`/`token_use=access`；id_token header `alg=HS256`、`typ=JWT`，claims `iss`/`sub`/`aud`/`azp`/`iat`/`exp`/`auth_time`/`nonce`/`at_hash`/`sid`/`preferred_username`/`name`/`token_use=id`；均不含角色/管理员字段或敏感信息。
   - 访问令牌与 id_token 默认 60 分钟、授权码 60 秒、SSO 会话默认 480 分钟（均可配置）；`expires_in` 以秒计（默认 3600）；Cookie 默认名 `nexus_iam_session`、HttpOnly/SameSite=Lax/Path=/、开发 `CookieSecure=false`；无刷新令牌/发现文档/同意页/SLO 广播。
   - 保留 `GET /api/oauth/userinfo`（Bearer JWT access token）；前端优先从 id_token 解码身份，刷新/回退可调用 userinfo；id_token 不作为 API 访问依据。
5. **无状态 JWT 即时撤销机制**：每次受保护请求校验 JWT 签名、固定 HS256、`typ`/`token_use`、`iss`/`aud`/`exp`/`nbf`、必需 claims，并查询用户存在且 `Enabled=true`、`TokenVersion==ver`、`iam_revoked_tokens` 中 `JtiHash=SHA-256(jti)` 未命中；登出把当前令牌 `jti` 写入撤销表并删除当前 SSO 会话（其他应用令牌到期前仍有效，无 SLO），禁用/重置密码递增 `TokenVersion` 并撤销会话/未使用授权码，删除用户后查无用户即 401；不检查 `sid` 会话以避免事实上的 SLO；`sid` 仅作签发绑定/审计。
6. **id_token 前端验证与已知限制**：前端在同源令牌端点响应中获取，校验 `iss`/`aud`/`exp`/`iat`/`token_use`/`nonce`/`at_hash` 并映射用户身份；原始 id_token 解码后丢弃不持久化；因签名密钥不进前端且无发现文档/JWKS，**前端不做 id_token 密码学签名验证**，依赖同源 HTTPS/受信通道与 claims 校验，仅用于界面身份，不作为 API 授权依据（后端始终验签 access token）。该限制已如实记录，若要求前端验签需另立 ADR/扩大范围引入非对称签名与公钥/JWKS。
7. **用户/应用字段与操作细节（Gate 4 确认）**：用户名创建后不可修改；密码策略 8～128 位含字母和数字；重置密码/禁用/删除撤销用户现有会话与令牌并使旧 JWT 立即失效；密码哈希 PBKDF2-HMAC-SHA256（100k、16 字节盐、32 字节哈希、恒定时间比较）；应用 URL 仅接受绝对 http/https 且拒绝 userinfo；应用清单与 OAuth 配置/白名单完全解耦；错误码 40001/40101/40401/40901/50001；开发初始用户默认 `admin / Admin@123456`（仅 `appsettings.Development.json` 并文档标注，密码需满足策略），默认应用 `iam-admin`/`file-admin` 地址 `http://localhost:5666/`、`http://localhost:5667/`；默认开发账号与种子仅开发使用。
8. **前端浏览器验证缺口处置（Gate 4 已接受）**：不引入前端单元/E2E 测试框架；后端 Integration + 前端 Static/Build 覆盖可自动验证部分；真实浏览器 UI 行为缺口由测试用例阶段按工作流如实标注/`needs_input`/`BLOCKED`，不伪造自动化或人工替代。

**Gate 4 重新评审确认结果（2026-12-15 用户批准）**

- 接受 HS256 单一后端对称密钥方案（不含 RS256/JWKS/发现文档）及「更换密钥即全部令牌失效、无自动轮换」。
- 确认 `TokenVersion` + 用户状态 + `jti` 撤销表（不保留 `iam_access_tokens`、不按 `sid` 校验会话以保持无 SLO）的撤销语义满足 AC-S6/AC-S13/AC-S26/AC-S27。
- 接受前端无法对 id_token 做密码学签名验证（无密钥、无 JWKS）的已知限制；id_token 仅用于前端身份展示，API 认证仅依赖后端校验的 access token。
- Gate 4 已批准技术设计（JWT access token + id_token）并进入 Plan 阶段；无其他阻塞性未决问题（Gate 1/2/3 范围未变，不新增刷新令牌/SLO/发现文档/同意页）。

**风险**

- **JWT 密钥管理风险**：HS256 为单一对称密钥，仅由后端持有；密钥泄露可伪造任意令牌；密钥不得入库/进前端/写日志，开发默认密钥仅限本地，生产必须注入独立安全密钥；无自动轮换，更换密钥会强制所有用户重新登录。
- **id_token 信任边界风险**：前端无法验签（无 JWKS/密钥），依赖同源受信令牌端点与 HTTPS；若令牌端点响应在传输中被篡改或前端受 XSS 影响，id_token 展示身份可能不可信；因此 id_token 绝不用于 API 授权，后端始终验证 access token；部署必须使用 HTTPS。
- **撤销/无 SLO 语义风险**：登出只撤销当前令牌并删除会话（其他应用令牌仍有效至过期），而禁用/重置密码/删除会通过 `TokenVersion`/用户状态使用户全部令牌立即失效（AC-S6 要求）；实现时须严格区分，不得误把会话删除用于 access token 校验（否则形成 SLO）。
- **性能/SQLite 风险**：每个受保护请求都会查询 SQLite 校验用户/`TokenVersion`/撤销表；SQLite 单写者，在授权码一次性消费、登出写撤销表并删除会话、TokenVersion 递增等场景需事务与唯一约束；内部管理规模可接受，不引入缓存/分布式组件。
- **测试基础设施风险**：Gate 4 已批准的后端测试工程与项目当前尚不存在，`dotnet build/test` 现阶段不可执行，需实施阶段按 Plan 创建；前端无单元/E2E 框架，浏览器 UI 验收缺口已获接受，测试用例阶段需按工作流如实处理（可能 `needs_input`/`BLOCKED`，不得伪造证据）。
- **安全/部署边界风险**：`crypto.subtle` 依赖安全上下文（`localhost`/HTTPS）；开发 Cookie 依赖 `localhost` 跨端口共享；生产 HTTPS/域名/Cookie 域、`CookieSecure=true`、安全 `Iam__Jwt__SigningKey` 不在本期范围，若直接以非安全上下文/非同站域名部署会认证失败；文档需明确本地开发与生产差异。
- **范围/解耦风险**：应用管理界面不得变成 OAuth 客户端/白名单/登录开关管理；OAuth 代码不得读取 `iam_apps`；无角色/权限体系（任何已登录用户可管理用户/应用）为已批准边界，后续需求再扩展；实现需以静态检查与测试守护。
- **文档同步风险**：现有 `frontend/sso-login`、前端模块/架构文档仍描述 mock，实施后若未同步将偏离当前有效文档；由 FS-12 与 AC-S29/Static 检查强制收尾。State 与上游关联表需在审批流转时同步 ADR 新路径。
- **版本/依赖风险**：使用本地缓存可用的 .NET 8/ABP 8.3.x/EF Core SQLite 8.0.8、JwtBearer 8.0.7、Microsoft.IdentityModel.Tokens 7.5.1/System.IdentityModel.Tokens.Jwt 7.5.1 与测试包；`Volo.Abp.EntityFrameworkCore.Sqlite` 未缓存故不使用；若实施环境包可获取性变化，需按实际版本校准但不得引入 SQLite 之外数据库或范围外框架。

## 7. 约束与兼容性要求

- 必须保留的现有能力：三个前端应用现有安装/启动/构建命令与开发端口（5666/5667/5668）；hash 路由深链往返；未登录跳转 SSO、登录后回跳、登出/401 回 SSO 的用户行为；`file-admin` 既有功能；`vendor/vben` 源码原样。
- 不允许修改的模块或接口：`vendor/vben` 源码（ADR-0001）；既有历史变更记录与已批准 ADR-0001；File 模块业务、AI Knowledge/Python 服务；范围外模块与文档。
- 向后兼容要求：无既有生产 API/数据需要兼容；开发期 mock 登录接口与 URL `sso_token` 流程由真实 OAuth2/OIDC 流程替代（不要求兼容旧 mock 路径与 mock 凭据）；前端对外 URL/端口与深链行为保持。
- 必须遵循的架构决策：ADR-0001（每应用私有 vendor、不修改 vendor；前端命令必须以 app 根目录为 CWD）；AGENTS.md §5 模块边界（跨模块/跨栈只依赖公开契约）。
- 其他技术约束：
  - 后端采用 .NET/ABP + EF Core + SQLite（用户澄清）；认证采用 OAuth2/OIDC 授权码流程（核心流程 + PKCE + state 防护 + 基本登出；不包含刷新令牌、SLO、发现文档/同意页等扩展）；
  - 应用管理仅维护接入应用清单，不限制登录；OAuth2 客户端注册与 SSO 回跳白名单由后端配置文件/环境变量独立维护，不提供管理界面，与应用清单解耦；
  - 本期不做角色/权限体系（用户模型无管理员标识/角色字段）；用户管理、应用管理 API 仅要求已登录认证，任何已登录用户可访问；完整角色/权限体系留待后续需求；
  - 不新增仓库顶层目录，遵循 `aspnet-core/{framework,gateways,modules,services}` 布局约定；
  - 文档使用中文 Markdown、API 契约沿用 OpenAPI YAML；历史文档不改写，当前有效文档随实现同步更新；
  - 测试仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类，遵循仓库编码工作流与测试证据要求；
  - 不引入范围外的数据库、IdP、前端测试框架、新依赖或无关重构；
  - 技术选型已由技术设计（§6）与 ADR-0002 确认（按 Gate 4 裁决修订）：.NET 8（`net8.0`）+ ABP 8.3.x + EF Core 8.0.8 + `Microsoft.EntityFrameworkCore.Sqlite` 8.0.8 + `Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.7 / `Microsoft.IdentityModel.Tokens` 7.5.1 / `System.IdentityModel.Tokens.Jwt` 7.5.1；IAM 宿主默认 `http://localhost:5000`；令牌端点返回 HS256 签名的 JWT access token 与 id_token（访问令牌与 id_token 默认 60 分钟、授权码 60 秒、SSO 会话默认 480 分钟，均可配置），保留用户信息端点；JWT 撤销采用用户 `TokenVersion` + 用户启用/存在性检查 + 登出 `jti` 撤销表（`iam_revoked_tokens`），不保留 `iam_access_tokens` 表；签名密钥配置 `Iam:Jwt:SigningKey`（≥32 字节）仅后端配置/环境变量，不入库、不进前端，开发默认密钥仅本地开发配置；不提供刷新令牌、SLO、发现文档（含 JWKS）、同意页；回跳白名单独立配置 `Iam:OAuth:RedirectWhitelist` 按 `client_id` 精确字符串匹配，授权端点支持可选 `nonce` 绑定 id_token；管理 API 统一包装 `{code,message,data,errors?}`（错误码 40001/40101/40401/40901/50001）；后端沿用 `aspnet-core/` 布局并新增 `Nexus.Iam.sln` 及 IAM 模块/宿主与测试工程，不新增顶层目录；具体端点、字段与校验以 API 契约与 §6 为准。
  - 后端验收基础设施：Gate 4 已批准新增 `Nexus.Iam.Tests`（Unit Test）与 `Nexus.Iam.IntegrationTests`（Integration Test，WebApplicationFactory + 临时 SQLite 文件），作为后端行为验收的载体；前端不新增测试框架；Gate 4 已接受真实浏览器 UI 行为存在四类测试覆盖缺口，测试用例阶段如实处理。

## 8. 实施任务

本阶段不拆分实施任务。实施契约由 Plan 文档承载：

- Plan：`docs/architecture/changes/0009-iam-sso-login-and-management.plan.md`（已完成；14 个串行步骤 S-1～S-14 全部 done；由 `plan-agent` 在 Gate 4 获批后生成，含产品文件所有权、四类测试预期、验证命令与回滚方案）。
- 上游与设计文档（当前状态）：
  - 功能拆分（Gate 2，已批准）：`docs/architecture/changes/0009-iam-sso-login-and-management.features.md`
  - Spec（Gate 3，已批准）：`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`
  - 技术设计（Gate 4，已批准）：本记录 §6；配套 API 契约 `docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`、长期测试计划 `docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`、新增 ADR `docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`
  - 测试用例与 manifest（Gate 5，已批准，已完成）：`docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`、`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（`manifest_sha256` = `ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`）

任务拆分、步骤依赖、产品文件所有权、禁止修改路径与每步验证要求以 Plan 为准；本阶段不设定任务列表。后端测试工程（`Nexus.Iam.Tests`、`Nexus.Iam.IntegrationTests`）已获 Gate 4 批准，其创建范围与归属以 Plan 为准。

## 9. 验证方案

长期测试策略见 `docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`（含四类测试覆盖范围、AC-S 映射与命令）；具体用例、测试实现映射与执行 profile 由测试用例文档与 manifest 承载（Gate 5 已批准并完成最终验证；Gate 5 前已由 ARCH-CHG-0010 修复 test-evidence 工具缺陷并交付 `trx` adapter，S-1 阶段由 ARCH-CHG-0011 修复 runner 指纹收录构建产物的问题）：

- `docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（Gate 5 已批准，已完成）
- `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（Gate 5 已批准；`manifest_sha256` = `ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`）

最终验证结果见 §10。

测试类型仅限以下四类；后续每条 FR/AC 需至少映射到一个用例，由 `test-case-design-agent` 设计并在 Gate 5 批准：

- Unit Test（`TC-U-*`）：后端认证/用户/应用领域逻辑与校验、JWT 签发/验签/claims/哈希/PKCE（Gate 4 已批准工程 `Nexus.Iam.Tests`，当前待实施创建）。
- Integration Test（`TC-I-*`）：后端 API、SQLite 持久化、OAuth2/OIDC 流程与 JWT/id_token 撤销等（Gate 4 已批准工程 `Nexus.Iam.IntegrationTests`，WebApplicationFactory + 临时 SQLite 文件，当前待实施创建）。
- Static Analysis（`TC-SA-*`）：三个前端 typecheck、文档/链接/范围一致性检查、架构边界/无 mock 残留/配置与历史文档检查等。
- Build Verification（`TC-BV-*`）：.NET 后端构建（`dotnet build aspnet-core/Nexus.Iam.sln`，计划命令）、三个前端 `corepack pnpm build`（现有命令，各 app 根目录 CWD）。

行为验收只能由 Unit Test 或 Integration Test 覆盖，不得用 Static Analysis/Build Verification 替代；实施完成后 `aspnet-core` 后端与测试工程已建立，`dotnet build/test` 已可执行（最终验证 `FINAL_PASS`，见 §10），前端无单元/E2E 框架，真实浏览器 UI 行为（涉及 AC-S20/21/23/24/25/26/27 的用户可见部分）存在四类现有设施无法覆盖的缺口（Gate 4 已接受）；这些限制须由测试设计阶段按工作流如实处理（必要时 `needs_input`/`BLOCKED`），不得以手工测试或 `UNVERIFIED` 替代，不得伪造证据。功能验收以 §3.6 的 AC-1～AC-13 与 Spec §6 的 AC-S1～AC-S29 为准；回归范围包括三个前端可构建运行、`file-admin` 既有功能与 Vben vendor 不受影响。

## 10. 最终实施结果

- 实际变更内容：
  - 新建 .NET 8 / ABP 8.3.x / EF Core + SQLite IAM 后端（`aspnet-core/Nexus.Iam.sln`）：`Nexus.Iam.Domain`、`Nexus.Iam.Application.Contracts`、`Nexus.Iam.Application`、`Nexus.Iam.EntityFrameworkCore`、`Nexus.Iam.HttpApi` 五层模块与 `aspnet-core/services/Nexus.Iam.HttpApi.Host` 宿主；实现 `POST /api/auth/login`、`GET /api/oauth/authorize`、`POST /api/oauth/token`、`GET /api/oauth/userinfo`、`POST /api/auth/logout`、`/api/users*`（含 `{id}/password`）、`/api/apps*`；OAuth2/OIDC 授权码 + PKCE S256 + 必填 state + 可选 nonce + 一次性授权码（60 秒）+ 服务端 SSO 会话（Cookie `nexus_iam_session`，480 分钟）+ HS256 JWT access token/id_token（60 分钟）+ `TokenVersion` 与 `jti` 撤销（不提供刷新令牌、SLO、发现文档、同意页）；SQLite `data/nexus-iam.db` 启动自动迁移（`20261215141134_InitialCreate`）与幂等种子（初始用户与默认应用 `iam-admin`、`file-admin`）；`IamOptionsValidator` 配置 fail-fast；`pbkdf2-sha256` 密码哈希；统一响应包装 `{code,message,data,errors?}` 与 OAuth 错误 `{error,error_description}`。
  - `apps/sso`：移除开发期 mock 登录接口（删除 `dev/sso-mock.ts`）与 URL 携带 token 的流程；登录页读取 `return_to` 与错误标记，提交 `POST /api/auth/login` 后仅执行服务端返回的 `redirectUrl`。
  - `apps/iam-admin`、`apps/file-admin`：新增 `src/utils/oauth.ts`（PKCE S256/state/nonce、授权回调、401 重新授权与 10 秒循环保护、userinfo 回退）并接入 `bootstrap.ts`、`router/guard.ts`、`api/request.ts`、`store/auth.ts`（登出调用 `/api/auth/logout`）；停用 Vben Nitro mock；`iam-admin` 新增 `/iam/users`、`/iam/apps` 管理页面（`src/api/iam/*`、`src/router/routes/modules/iam.ts`、`src/views/iam/*`）与中英文文案；删除旧 `src/utils/sso.ts`。
  - 新增后端测试工程 `Nexus.Iam.Tests`（Unit Test）与 `Nexus.Iam.IntegrationTests`（Integration Test，WebApplicationFactory + 临时 SQLite）。
  - 文档同步：13 份受影响当前有效文档及 `aspnet-core/README.md`（见 §11）。
- 修改涉及的模块和文件：
  - IAM 后端：`aspnet-core/Nexus.Iam.sln`、`aspnet-core/modules/iam/src/*`（5 个工程）、`aspnet-core/modules/iam/test/*`（2 个测试工程）、`aspnet-core/services/Nexus.Iam.HttpApi.Host/*`、`aspnet-core/README.md`。
  - 前端：`apps/sso/{src/App.vue,vite.config.ts,.env.development,package.json,pnpm-lock.yaml,README.MD}`（删除 `dev/sso-mock.ts`）；`apps/iam-admin` 与 `apps/file-admin` 的 `src/utils/{oauth.ts,sso.ts}`（`sso.ts` 删除、`oauth.ts` 新增）、`src/bootstrap.ts`、`src/router/guard.ts`、`src/api/{request.ts,core/*,index.ts}`、`src/store/auth.ts`、`src/views/_core/authentication/login.vue`、`.env.development`、`.env.production`、`vite.config.ts`，以及 `iam-admin` 的 `src/api/iam/*`、`src/router/routes/modules/iam.ts`、`src/views/iam/*`、`src/locales/langs/*/page.json`；`apps/README.md`。
  - 文档：`docs/modules/iam/design.md`（新建）、`docs/architecture/{overview,module-boundaries,technology-stack}.md`、`docs/modules/frontend/design.md`、`docs/modules/frontend/features/sso-login/{requirements.md,design.md,test-plan.md,api-contract.yaml}`、`README.md`、`apps/sso/README.MD`；变更级 `docs/architecture/changes/0009-iam-sso-login-and-management.{md,features.md,spec.md,plan.md,test-cases.md,test-manifest.json,api-contract.yaml,test-plan.md}`、`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`。
  - 关联工具链（ARCH-CHG-0010/0011，不属于本变更实现范围）：`.claude/workflow/tools/test-evidence/*`、`docs/development/workflow.md`、`docs/development/plan-contract.md` 及相关 schema/模板/Agent/Skill 定义。
- 测试结果：
  - 证据目录：`.claude/workflow/evidence/ARCH-CHG-0009/`；manifest：`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`；`manifest_sha256` = `ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`（Gate 5 批准哈希）；测试用例文档 SHA-256 `6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac`（编码期冻结）。
  - 14 个步骤（S-1～S-14）每步 red `RED_OK`、green `GREEN_OK`；最终验证 `evidence-summary.json` SHA-256 `4559048594c546a874b84e86dc20f713abec79db31e4c0ee3807d0b5de9faa7d`，`final_verdict: FINAL_PASS`，`latest_attempt_complete: true`，`final_errors: []`，`blockers: []`，`final_run_id` `01305c218bcb465bbdc3e8d6ba51e5b7`（`final:S-14:sa10`），`final_result_sha256` `586d9d361f378d5be9fd25b4b29310ddc85752595f2f494f05656ec3eb3f0508`；`progress`: required 59 / observed 59 / passed 59 / failed 0 / skipped 0 / missing 0 / unverified 0 / blocked 0。
  - 28/28 final profile PASS：Unit Test 11（`TC-U-1`～`TC-U-11`）、Integration Test 29（`TC-I-1`～`TC-I-29`）、Static Analysis 10（`TC-SA-1`～`TC-SA-10`）、Build Verification 9（`TC-BV-1`～`TC-BV-9`）；覆盖 AC-S1～AC-S29、AC-1～AC-13、FS-1～FS-12、Plan S-1～S-14。
  - summary 历史：S-14 green 后为 `825e4d5daae76fdeac62776fe23c343ee28701039709eed9797b2ff651c326df`，final 后为 `45590485…`；State 位于 `.claude/workflow/state/ARCH-CHG-0009/`（六阶段 State 均为 `done`，`plan` 与 `test-cases` 的受保护 `TEST-EVIDENCE` 区块经 `state_evidence.py --verify` 校验通过）。
- 与原计划的差异：
  - 文档状态行冻结：编码期间测试用例文档保持 Gate 5 冻结字节（文档状态「待批准」），final 通过后于收尾阶段改为「已完成」。
  - 测试基础设施：Gate 5 前由关联变更 ARCH-CHG-0010 修复 test-evidence 工具缺陷（manifest 指纹路径匹配、reducer checks-only 空指纹）并新增 `trx` adapter，S-2～S-9 的 case profile 使用 `trx`；S-1 green 时发现 runner `collect_file_hashes` 收录构建产物，由 ARCH-CHG-0011 修复（忽略构建产物/依赖/隐藏目录）并同步测试；未使用被拒绝的 `junit_evidence.py` 夹具。
  - 测试用例修订：Gate 5 前修订 TC-SA-1/TC-SA-6 并重新 freeze/lint/hash 与 Gate 5 复审批准（批准哈希 `ae70…`）；未修改已批准 Plan 的步骤、命令或验收映射。
  - 实现细节偏差（均在已批准 Plan 文件所有权内）：S-3 TC-I-4 语义说明；S-5 TC-I-11 禁用用户会话断言从宽处理；S-8 TC-I-25 测试顺序断言缺陷（由测试实现代理修正测试后重跑 red，产品回退后重新应用）；S-9 `OAuthAuthorizeService.cs` 注释措辞跨步骤偏差（注释含 `iam_apps` 触发 TC-SA-5，已修正为不引用应用表的表述）；S-11、S-12 `vite.config.ts` 采用 `application.injectMetadata: false` + 精简 `__VBEN_ADMIN_METADATA__`，避免 vendor 依赖信息进入构建产物。
  - 浏览器 UI 验收边界（Gate 4 已接受）：AC-S20/AC-S21/AC-S23/AC-S24/AC-S25/AC-S26/AC-S27 的浏览器交互行为仅由后端 Integration Test + Static Analysis + Build Verification/typecheck 间接覆盖。
- 遗留问题：
  - 无阻塞遗留项。已知边界：前端无单元测试/E2E 框架（浏览器 UI 行为未直接自动化验证）；id_token 前端仅校验结构/claims/nonce/at_hash，无密码学验签（无 JWKS/发现文档，仅用于展示）；不提供刷新令牌、SLO、发现文档、同意页；无角色/权限模型（RBAC）；生产部署加固（HTTPS、网关、Cookie 域、独立签名密钥与初始密码）不在本期范围，开发默认账号与开发密钥仅限开发环境。
  - 本次变更保留在本地 `main` 分支工作区，未创建 Git 提交或 Pull Request。

## 11. 文档更新记录

- 受影响当前有效文档同步（S-14，2026-12-16；TC-SA-10 验证）：
  - 新建：`docs/modules/iam/design.md`、`aspnet-core/README.md`。
  - 更新：`docs/architecture/overview.md`（原空占位）、`docs/architecture/module-boundaries.md`（原空占位）、`docs/architecture/technology-stack.md`（原空占位）、`docs/modules/frontend/design.md`、`docs/modules/frontend/features/sso-login/requirements.md`、`docs/modules/frontend/features/sso-login/design.md`、`docs/modules/frontend/features/sso-login/test-plan.md`、`docs/modules/frontend/features/sso-login/api-contract.yaml`、`README.md`、`apps/README.md`、`apps/sso/README.MD`。
  - 验证：`red:S-14:sa10` `RED_OK`（基线失败）→ `green:S-14:sa10` `GREEN_OK`（exit 0，`OK`）→ `final:S-14:sa10` `PASS`；受保护历史变更记录与已批准 ADR 未被修改。
- 变更级文档与决策：`docs/architecture/changes/0009-iam-sso-login-and-management.{md,features.md,spec.md,plan.md,test-cases.md,test-manifest.json,api-contract.yaml,test-plan.md}`、`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`；收尾阶段回填本记录 §8～§12 并更新 Plan/测试用例文档状态为「已完成」。
- 关联工具链文档（ARCH-CHG-0010 / ARCH-CHG-0011）：`docs/development/workflow.md`、`docs/development/plan-contract.md`、`.claude/workflow/tools/test-evidence/` 及相关 schema/模板/Agent/Skill 定义，由对应关联变更维护，不属本变更文档同步范围。
- 未修改：`docs/modules/frontend/features/sso-login/changes/` 下历史变更记录、ADR-0001、`docs/architecture/changes/0001-frontend-apps-scaffold.md` 等历史文档及 `AGENTS.md` 规范正文。

## 12. 关联信息

- 相关需求：用户需求原文与人工澄清意见（见 §2.2，2026-12-15 提供）
- 相关架构决策：ADR-0001（遵循，不改写）；ADR-0002（新增，按 Gate 4 裁决修订为 JWT + id_token 方案，已批准）
- 技术设计配套：本记录 §6、`docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`、`docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`、`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`
- Git 分支：main（变更保留在工作区，未提交）
- Pull Request：未创建
- Git Commit：未提交（工作区变更）
- 工作流 State：`.claude/workflow/state/ARCH-CHG-0009/`
- 关联变更：FUNC-CHG-0001、ARCH-CHG-0001、ARCH-CHG-0010（test-evidence Gate 5 缺陷修复与 `trx` adapter；Gate 5 前置工具链变更，已完成）、ARCH-CHG-0011（test-evidence 指纹忽略构建产物/依赖/隐藏目录；S-1 green 发现的工具缺陷修复，已完成）
- 关联文档：见下节「关联文档」

## 关联文档

- 变更记录（本文件）：`docs/architecture/changes/0009-iam-sso-login-and-management.md`
- 需求与范围：本记录 §2、§3、§4（架构变更无独立 `requirements.md`）
- 下游：
  - 功能拆分：[0009-iam-sso-login-and-management.features.md](0009-iam-sso-login-and-management.features.md)（已批准，Gate 2）
  - Spec：[0009-iam-sso-login-and-management.spec.md](0009-iam-sso-login-and-management.spec.md)（已批准，Gate 3）
  - 技术设计：本记录 §6（已批准，Gate 4 重新评审）；配套 [API 契约](0009-iam-sso-login-and-management.api-contract.yaml)（OpenAPI 3.0.3）、[长期测试计划](0009-iam-sso-login-and-management.test-plan.md)、[ADR-0002](../decisions/0002-iam-oauth-pkce-jwt-tokens.md)（按 Gate 4 裁决修订，已批准）
  - Plan：[0009-iam-sso-login-and-management.plan.md](0009-iam-sso-login-and-management.plan.md)（已完成）
  - 测试用例：[0009-iam-sso-login-and-management.test-cases.md](0009-iam-sso-login-and-management.test-cases.md)（Gate 5 已批准，已完成）
  - 测试 manifest：[0009-iam-sso-login-and-management.test-manifest.json](0009-iam-sso-login-and-management.test-manifest.json)（Gate 5 已批准）
- 受影响现状文档（当前有效，已按 §6.10 于 S-14 同步完成，见 §11）：
  - [前端模块设计](../../modules/frontend/design.md)
  - [SSO 登录跳转需求](../../modules/frontend/features/sso-login/requirements.md)
  - [SSO 登录跳转设计](../../modules/frontend/features/sso-login/design.md)
  - [SSO 登录跳转测试计划](../../modules/frontend/features/sso-login/test-plan.md)
  - [SSO 登录跳转 API 契约](../../modules/frontend/features/sso-login/api-contract.yaml)
  - [系统架构概览](../overview.md)、[模块边界](../module-boundaries.md)、[技术栈](../technology-stack.md)（已由空占位补充为当前有效内容）
  - [IAM 模块设计](../../modules/iam/design.md)（已新建）
  - `README.md`、`apps/README.md`、`apps/sso/README.MD`（已同步开发启动、代理、初始开发账号与真实登录流程）；`aspnet-core/README.md`（已新建构建/启动/迁移/配置说明）
- 关联架构决策：
  - [ADR-0001：每个前端应用私有 vendor 一份 Vben 框架](../decisions/0001-per-app-vben-vendoring.md)（遵循，不改写）
  - [ADR-0002：IAM 认证采用授权码 + PKCE + 服务端会话与 JWT/id_token](../decisions/0002-iam-oauth-pkce-jwt-tokens.md)（按 Gate 4 裁决修订，已批准）
- 关联变更：
  - [FUNC-CHG-0001：mock SSO 登录跳转闭环](../../modules/frontend/features/sso-login/changes/0001-sso-mock-login.md)
  - [ARCH-CHG-0001：前端应用工程搭建与 Vben 框架独立集成](0001-frontend-apps-scaffold.md)

## 已确认决议记录（2026-12-15，Gate 1 前人工澄清）

1. **管理接口权限模型**：本期不做角色相关能力——用户模型不引入管理员标识/角色字段；用户管理、应用管理 API 仅要求已登录认证（未认证返回 401），任何已登录用户可访问；完整角色/权限体系（含管理员角色区分）明确不涉及，留待下一个需求。
2. **OAuth2/OIDC 客户端注册与 SSO 回跳白名单配置方式**：采用后端配置文件/环境变量独立维护，不提供管理界面，与应用管理清单完全解耦。
3. **初始用户账号与默认种子数据**：采用可配置初始化——首次初始化按配置/环境变量创建初始用户账号（用户名为配置项，密码可由配置/环境变量提供，开发默认值在文档说明；本期无角色区分），并预置 `iam-admin`、`file-admin` 两条默认应用记录；重复初始化幂等。
4. **OAuth2/OIDC 扩展范围**：核心授权码流程 + PKCE + state 防护 + 基本登出；令牌过期后重新授权；不包含刷新令牌、跨应用单点登出广播（SLO）、发现文档/同意页等扩展。

上述决议已同步写入 §2.2、§3.2～§3.8、§4.2、§5～§7；原「待确认问题」已全部关闭，无遗留待确认项。
