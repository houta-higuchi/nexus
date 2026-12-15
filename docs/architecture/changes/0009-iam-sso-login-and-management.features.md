# IAM 真实登录与用户/应用管理（SSO OIDC 授权码） · 功能拆分文档

> 本文件是完整流程（Full）的**变更级功能拆分文档**，由 `feature-agent` 在 `feature-workflow` 中编写，编码前必须经人工确认（Gate 2）。它把已批准架构变更需求拆成可评审、可追踪的 `FS-*` 功能切片，作为 Spec、技术设计、Plan 与测试用例的上游基线；不是长期 Feature 文档，也不是产品/测试实施契约。规则见 [workflow.md](../../../docs/development/workflow.md)。

## 头部

- 变更编号：ARCH-CHG-0009
- 变更名称：IAM 真实登录与用户/应用管理（SSO OIDC 授权码）
- 工作流模式：Full
- 调用模式：Full 子工作流（承接上游）
- 关联上游：`docs/architecture/changes/0009-iam-sso-login-and-management.md` 需求章节（§2～§4）
- 变更层级：架构
- 所属模块 / Feature：architecture/iam-sso-login-and-management（架构变更标记）
- 关联需求：`docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4（架构变更需求章节）
- 关联变更记录：`docs/architecture/changes/0009-iam-sso-login-and-management.md`
- 文档状态：已批准
- 审批记录：见 State `.claude/workflow/state/ARCH-CHG-0009/feature.state.md`「审批记录」区

## 1. 目标与来源

- 拆分目标：把已批准 IAM 真实登录与用户/应用管理架构变更需求拆成可独立评审、可分别映射到后续 Spec / 技术设计 / Plan / 测试用例的功能切片，覆盖 IAM 后端基础、认证与 OAuth2/OIDC 授权码流程、用户管理、应用管理、管理接口访问控制、初始数据与配置、三个前端对接真实 IAM、登出与文档同步。
- 来源需求：已批准架构变更记录 `docs/architecture/changes/0009-iam-sso-login-and-management.md` 的需求章节（§2 背景/目标与人工澄清，含 §2.2 第 5～8 条已确认决策；§3.2 用户角色；§3.3 US-1～US-7；§3.4 FR-1～FR-10；§3.5 非功能需求；§3.6 AC-1～AC-13；§3.7 非目标；§4.1 涉及范围；§4.2 不涉及范围）。变更记录当前状态「已批准」，Gate 1 已于 2026-12-15 通过（`requirements.state.md` 有批准记录）。
- 用户 / 角色：平台用户（已登录用户，本期不做角色区分）、未登录用户、开发者/运维（初始化、配置与启动 IAM 后端及独立回跳白名单）。
- 本次范围：新建 `aspnet-core` IAM 后端工程与 EF Core + SQLite 持久化；真实登录认证与 SSO 会话；OAuth2/OIDC 授权码流程（核心流程 + PKCE + state 防护 + 基本登出，不含刷新令牌/SLO/发现文档/同意页）；独立配置的 OAuth 客户端与 SSO 回跳白名单；用户管理 CRUD；应用管理 CRUD；初始用户与默认应用初始化；`apps/sso`、`apps/iam-admin`、`apps/file-admin` 对接真实 IAM；`iam-admin` 用户管理与应用管理页面；登出与认证失效处理；相关配置/运行说明与当前有效文档同步。
- 不涉及范围：用户注册/找回密码、多租户、角色与权限体系（含管理员角色区分/RBAC）、应用清单与 OAuth 客户端/白名单联动、OAuth2/OIDC 扩展（刷新令牌、SLO、发现文档/同意页等）、外部 IdP、SQLite 之外数据库、File 业务功能、AI Knowledge/Python 服务、生产部署与 HTTPS/网关/CI/CD、前端单元测试/E2E 框架、`vendor/vben` 源码改造等（完整清单见 §8 与变更记录 §4.2）。

> 只引用已批准需求，不在本文件新增需求或改变验收语义。

## 2. 功能切片

| FS ID | 名称 | 目标 / 可观察行为 | 来源 FR/AC | 目标模块 / Feature | 类型 | 优先级 | 依赖 FS |
| --- | --- | --- | --- | --- | --- | --- | --- |
| FS-1 | IAM 后端工程与 SQLite 持久化基础 | 建立可构建（`dotnet build` 通过）、可启动并提供 HTTP API 的 .NET/ABP IAM 后端工程；使用 EF Core + SQLite 持久化 IAM 数据；具备数据库初始化/迁移机制；服务重启后数据保留，重复初始化不破坏已有数据、不产生重复记录；不新增仓库顶层目录、不引入 SQLite 之外数据库 | FR-1、AC-1 | IAM / 建议新建 IAM 模块（见 §3） | 新增 | P0 | - |
| FS-2 | 用户管理后端能力 | 提供用户 CRUD：列表查询（至少分页与按用户名检索）、新增、查看/编辑、删除；核心字段包含唯一用户名、显示名、可设置/重置的密码、启用状态；新增用户可登录 SSO；重复用户名、必填缺失、格式非法返回明确错误且不产生部分写入；禁用或删除用户不能登录且其已有令牌/会话在后续受保护请求中被拒绝；密码非明文存储且不在响应中返回；对不存在用户的操作返回明确错误 | FR-5、AC-5、AC-6 | IAM / 建议新建用户管理 Feature | 新增 | P0 | FS-1 |
| FS-3 | 真实登录认证与 SSO 会话 | 以持久化用户数据校验用户名/密码登录，不再使用写死 mock 账号、前端签名或开发期 mock 登录接口作为认证来源；登录成功后在 SSO 侧建立真实登录会话，有效期内打开 `iam-admin` 与 `file-admin` 无需重复输入账号密码；密码错误、用户不存在/禁用/已删除不建立会话，返回可读错误且不泄露敏感信息；SSO 会话失效或不存在时需重新登录 | FR-2、AC-3、AC-5 | IAM（认证/会话）/ 建议新建认证 Feature | 新增 | P0 | FS-1、FS-2 |
| FS-4 | SSO 回跳白名单与 OAuth 客户端独立配置 | OAuth2/OIDC 客户端注册与 SSO 回跳白名单由后端配置文件/环境变量独立维护，不提供管理界面，与应用管理清单完全解耦；授权端点仅接受白名单中精确匹配的 `redirect_uri`（协议限 http/https，拒绝含 userinfo 等混淆形式的 URL），未登记或非法时返回 4xx、不签发授权码、不执行跳转；配置至少覆盖 `iam-admin`、`file-admin` 开发访问地址；应用清单增删改不影响白名单校验与登录能力 | FR-3、FR-4、AC-8 | IAM / 建议新建认证配置 Feature | 新增 | P0 | FS-1 |
| FS-5 | OAuth2/OIDC 授权码流程 | 实现核心 OAuth2/OIDC 授权码流程：授权端点（未登录引导至 SSO 登录页）、授权码签发与回调、令牌端点（授权码换取令牌）、用户信息端点与基本登出接口；授权码一次性且短时效，重放/无效/过期/不属于该客户端的授权码换取令牌必须失败；非法 client 或 `redirect_uri` 不签发授权码；包含 state 防 CSRF 与 SPA 客户端 PKCE；access token 不通过 URL 查询参数传递；令牌过期或失效后受保护业务请求返回 401；不包含刷新令牌、跨应用单点登出广播（SLO）、发现文档、同意页等扩展 | FR-3、AC-3、AC-4、AC-8、AC-9 | IAM（OAuth2/OIDC）/ 建议新建认证 Feature | 新增 | P0 | FS-3、FS-4 |
| FS-6 | 管理接口访问控制 | 用户管理、应用管理 API 要求已认证的 IAM 用户身份，未认证请求返回 401；本期不引入管理员标识/角色字段，任何已登录用户均可访问用户管理、应用管理 API 与页面；登录/授权/令牌/用户信息端点按 OAuth2/OIDC 规范允许匿名或按令牌访问，但完成凭据、参数与令牌校验；访问控制不以应用清单记录为授权依据 | FR-3、FR-9、AC-10 | IAM / 建议新建认证与访问控制 Feature | 新增 | P0 | FS-2、FS-5、FS-7 |
| FS-7 | 应用管理后端能力 | 提供平台接入应用清单 CRUD：列表查询、新增、查看/编辑、删除；核心字段至少包含名称、唯一编码、地址（URL），具备必填与格式校验，重复编码返回明确错误；对不存在应用的操作返回明确错误；应用清单仅作为平台接入台账，新增、修改、删除应用不限制或开通用户登录，不改变 OAuth2/OIDC 客户端、授权关系、回跳白名单与已有授权流程 | FR-6、AC-7 | IAM / 建议新建应用管理 Feature | 新增 | P0 | FS-1 |
| FS-8 | 初始用户与默认应用初始化 | 提供可重复执行的初始化/种子机制：首次初始化按配置/环境变量创建可登录的初始用户账号（用户名为配置项，密码可由配置/环境变量提供，开发默认值在文档说明；本期无角色区分），并预置默认接入应用 `iam-admin`、`file-admin`；重复初始化幂等，不产生重复账号或应用记录，不破坏已有数据 | FR-1、FR-10、AC-1、AC-2 | IAM / 建议新建初始化与配置 Feature | 新增 | P0 | FS-1、FS-2、FS-7 |
| FS-9 | 三个前端对接真实 IAM 认证 | `apps/sso` 保留统一登录页角色并对接 IAM 真实认证/授权接口，不再以开发期 `POST /api/sso/login` mock 为认证来源；`apps/iam-admin`、`apps/file-admin` 接入真实 OAuth2/OIDC 授权码流程与用户信息接口，移除对 Vben Nitro mock（`/api/user/info`、`/api/auth/codes`）与 URL `sso_token` 的认证依赖；保留未登录跳转 SSO、登录后回跳原地址（含 hash 深链）、登出/401 回 SSO 的用户行为；`apps/file-admin` 在真实登录后可正常打开且既有功能与路由行为保持；环境变量与代理配置指向真实 IAM，客户端密钥等秘密不进入前端产物，生产构建不含 mock 登录实现、写死账号或 mock 密钥；三个应用 `corepack pnpm typecheck`、`corepack pnpm build` 通过，开发端口 5666/5667/5668 保持 | FR-2、FR-3、FR-7、AC-3、AC-4、AC-12 | 前端 / `frontend/sso-login`（现有；`iam-admin`、`file-admin` 认证接入） | 修改 | P0 | FS-3、FS-4、FS-5 |
| FS-10 | iam-admin 用户管理与应用管理界面 | `iam-admin` 新增用户管理、应用管理入口与页面：用户列表（分页/按用户名检索）、新增、编辑、删除及密码设置/重置、启用状态交互；应用列表、新增、编辑、删除及名称/编码/地址维护；重复用户名/编码与非法输入展示明确错误；调用真实 IAM 管理 API；遵循 Vben Admin v5 + Ant Design Vue 约定，不修改 `vendor/vben` 源码；未登录访问按访问控制被拒绝（401）并进入重新认证流程 | FR-5、FR-6、FR-7、AC-6、AC-7、AC-12 | 前端 / 建议新建 `iam-admin` 用户与应用管理 Feature | 新增 | P0 | FS-2、FS-6、FS-7、FS-9 |
| FS-11 | 登出与认证失效处理 | 用户从 admin 登出时调用 IAM 后端登出/撤销接口，清理当前应用登录态并回到 SSO 登录页，再次访问受保护页面需重新认证；接口返回 401 或令牌过期时，应用清理本地登录态并重新进入授权/登录流程，不出现白屏或跳转循环；SSO 登录会话退出后，新授权请求需要重新输入账号密码；不包含跨应用单点登出广播（SLO） | FR-3、FR-8、AC-11 | IAM + 前端 / `frontend/sso-login`（现有） | 修改 | P0 | FS-3、FS-5、FS-9 |
| FS-12 | 配置、运行说明与文档同步 | 补充后端构建、启动、数据库初始化、初始用户账号与前端配置说明；支持配置 SQLite 数据文件路径、OAuth2/OIDC 客户端配置、回跳白名单、服务监听地址；敏感配置不写入前端，仓库不提交明文生产密钥（开发默认值/示例配置明确标注）；实现完成后同步更新受影响的当前有效文档（`docs/modules/iam/design.md`、`docs/modules/frontend/design.md`、`frontend/sso-login` 当前有效文档、`docs/architecture/overview.md`、`module-boundaries.md`、`technology-stack.md` 等），API 契约与测试计划按仓库约定补齐；不改写历史变更记录与已批准 ADR；现有前端命令与端口约定保持可用 | FR-10、AC-13 | IAM + 前端 + 架构文档 / 跨模块文档同步 | 修改 | P0 | FS-1、FS-8、FS-9、FS-10、FS-11 |

规则说明：

- `FS-*` 在本次变更内唯一；多个 `FR-*`/验收标准可共同支撑一个切片，一个 `FR-*` 也可对应多个切片。
- 「目标 / 可观察行为」只描述功能结果，不写技术方案、接口字段、类名、表结构或实施步骤；具体端点路径、字段、令牌格式与数据模型由 Spec / 技术设计确认。
- 「依赖 FS」只表示功能切片之间的依赖，不表示代码或部署依赖。
- 本次非粗粒度单切片：共 12 个功能切片，按可独立评审与后续映射拆分。

## 3. 模块 / Feature 映射

### 3.1 映射表

| FS ID | 模块 | Feature | 现有文档路径（只读） | 变更类型 | 边界 / 契约说明 |
| --- | --- | --- | --- | --- | --- |
| FS-1 | IAM（新建 .NET/ABP 后端） | 无现有 Feature（建议后续建立 IAM 模块文档） | 无（`docs/modules/iam/` 当前为空目录，无现有文档） | 内部 | 新建后端工程落点按仓库 `aspnet-core/{framework,modules,services}` 布局由技术设计确定；不新增仓库顶层目录 |
| FS-2 | IAM | 建议新建用户管理 Feature（待确认） | 无（`docs/modules/iam/` 当前为空目录） | 新契约（建议） | 用户 CRUD 公开 API 供 `iam-admin` 调用；契约由 Spec / 技术设计定义；密码等敏感信息不返回；管理 API 认证见 FS-6 |
| FS-3 | IAM | 建议新建认证/SSO 会话 Feature（待确认） | 无（`docs/modules/iam/` 当前为空目录） | 新契约（建议） | 供 `apps/sso` 登录交互调用的认证/会话能力；公开 API 契约待定义；前端登录页接入见 FS-9 |
| FS-4 | IAM | 建议新建认证配置 Feature（待确认） | 无（`docs/modules/iam/` 当前为空目录） | 内部 | OAuth 客户端注册与回跳白名单由后端配置/环境变量独立维护，不提供管理界面，与应用管理清单解耦 |
| FS-5 | IAM | 建议新建 OAuth2/OIDC 认证 Feature（待确认） | 无（`docs/modules/iam/` 当前为空目录） | 新契约（建议） | 授权/令牌/用户信息/登出端点作为 IAM 公开 API，三前端与后续模块仅依赖公开契约；不含刷新令牌、SLO、发现文档、同意页 |
| FS-6 | IAM | 建议新建认证与访问控制 Feature（待确认） | 无（`docs/modules/iam/` 当前为空目录） | 内部 | 约束用户/应用管理 API 与页面访问；本期无角色/管理员字段，任何已登录用户可访问；不以应用清单为授权依据 |
| FS-7 | IAM | 建议新建应用管理 Feature（待确认） | 无（`docs/modules/iam/` 当前为空目录） | 新契约（建议） | 应用清单 CRUD 公开 API 供 `iam-admin` 调用；应用清单仅台账，与 OAuth 客户端、回跳白名单、登录授权完全解耦 |
| FS-8 | IAM | 建议新建初始化与配置 Feature（待确认） | 无（`docs/modules/iam/` 当前为空目录） | 内部 | 可配置初始化初始用户与默认应用；重复初始化幂等；依赖数据唯一约束 |
| FS-9 | 前端 | `frontend/sso-login`（现有；含 `iam-admin`、`file-admin` 认证接入） | `docs/modules/frontend/design.md`；`docs/modules/frontend/features/sso-login/requirements.md`、`design.md`、`test-plan.md`、`api-contract.yaml` | 跨模块 | 三个前端仅通过 IAM 公开 OAuth2/OIDC API 协作；替代 mock `/api/sso/login`、URL `sso_token` 与 Vben mock 认证用途；不修改 `vendor/vben`；当前有效文档待实现后同步（本阶段只读） |
| FS-10 | 前端 | 建议新建 `iam-admin` 用户与应用管理 Feature（待确认） | `docs/modules/frontend/design.md` | 跨模块 | 页面调用 IAM 用户/应用管理公开 API；遵循 Vben Admin v5 + Ant Design Vue，不修改 `vendor/vben` |
| FS-11 | 前端 + IAM | `frontend/sso-login`（现有）+ 建议新建认证 Feature（待确认） | `docs/modules/frontend/design.md`；`docs/modules/frontend/features/sso-login/design.md`、`requirements.md` | 跨模块 | 前端登出/401 回 SSO 与 IAM 登出/撤销端点协作；不包含跨应用 SLO |
| FS-12 | IAM + 前端 + 架构文档 | 跨模块文档同步 | `docs/modules/frontend/design.md`；`docs/architecture/overview.md`、`module-boundaries.md`、`technology-stack.md`（当前为空占位，只读引用）；`docs/modules/iam/` 当前为空目录 | 跨模块 | 配置/运行说明与当前有效文档同步；建议新建 `docs/modules/iam/design.md`、API 契约与测试计划路径由技术设计确认；不改写历史变更记录与已批准 ADR |

> **待人工确认的建议（本阶段未创建任何目录或文档）**
> 1. 建议新建 IAM 模块文档 `docs/modules/iam/design.md` 及对应 Feature 文档（当前 `docs/modules/iam/` 为空目录）。
> 2. 建议按仓库 `aspnet-core/{framework,modules,services}` 布局新建 IAM 后端工程，具体落点与版本由技术设计确定。
> 3. 建议新增 IAM 公开 API 契约（OAuth2/OIDC 授权/令牌/用户信息/登出 + 用户管理/应用管理 CRUD），具体路径、字段与令牌格式由 Spec / 技术设计定义并写入 API 契约。
> 4. 是否新增 ADR 由技术设计阶段评估；已批准 ADR-0001 不改写。
> 5. 建议新建 `iam-admin` 用户管理/应用管理 Feature 文档与 `frontend/sso-login` 后续同步方向由 Spec / 技术设计确认。

### 3.2 架构变更：功能影响 / 不做拆分

- 是否有功能切片：是
- 功能切片：FS-1、FS-2、FS-3、FS-4、FS-5、FS-6、FS-7、FS-8、FS-9、FS-10、FS-11、FS-12
- 受影响模块 / Feature：
  - IAM 模块（新建 .NET/ABP 后端，当前 `docs/modules/iam/` 为空目录、无现有文档）；
  - 前端模块：`docs/modules/frontend/design.md`；`docs/modules/frontend/features/sso-login/`（当前有效文档只读，后续同步）；涉及应用 `apps/sso`、`apps/iam-admin`、`apps/file-admin`；
  - 架构文档：`docs/architecture/overview.md`、`module-boundaries.md`、`technology-stack.md`（当前为空占位，后续阶段补充）；
  - File 模块业务与 AI Knowledge/Python 不受影响。
- 不做功能拆分的理由：不适用（已有 12 个功能切片；变更具备明确功能影响面）。
- 需要人工确认的边界 / 契约：IAM 模块文档与后端工程落点建议；IAM 公开 API 契约（OAuth2/OIDC 与用户/应用管理）新建建议；应用清单与 OAuth 客户端/回跳白名单完全解耦；本期无角色/权限体系（管理接口仅要求已登录认证）；开发期 mock 认证路径（`POST /api/sso/login`、URL `sso_token`、Vben mock 登录态接口）由真实流程替代；是否新增 ADR 待技术设计评估。

## 4. 边界与依赖

- 模块边界：涉及 IAM（新建 .NET/ABP 后端）与前端（`apps/sso`、`apps/iam-admin`、`apps/file-admin`）两个模块，属于跨模块/跨技术栈变更；不涉及 File 业务功能与 AI Knowledge/Python 服务。跨模块协作只依赖公开 API 契约，不直接引用其他模块内部实现；不得新增范围外模块耦合。
- 公开契约：依赖既有前端应用 URL/端口/深链行为约定与 ADR-0001；提出新的 IAM 公开 API 契约建议（OAuth2/OIDC 授权/令牌/用户信息/登出端点 + 用户管理/应用管理 CRUD；路径、字段、令牌格式与错误响应由 Spec / 技术设计定义）。OAuth2/OIDC 客户端注册与 SSO 回跳白名单由后端配置/环境变量独立维护，与应用管理清单解耦，不形成授权依赖。
- FS 间依赖：FS-1 → FS-2、FS-3、FS-4、FS-7、FS-8、FS-12；FS-2 → FS-3、FS-6、FS-8、FS-10；FS-3 → FS-5、FS-6、FS-9、FS-11；FS-4 → FS-5；FS-5 → FS-6、FS-9、FS-11；FS-6 → FS-10；FS-7 → FS-6、FS-8、FS-10；FS-8 → FS-12；FS-9 → FS-10、FS-11、FS-12；FS-10 → FS-12；FS-11 → FS-12（详见 §2「依赖 FS」列）。
- 外部 / 技术栈依赖（仅需求层面）：.NET/ABP 构建与运行环境（`aspnet-core` 当前无可构建工程，属本次新建范围）；EF Core + SQLite；Chrome/Edge 最新版本浏览器；三个前端既有 Node/pnpm 环境与开发端口 5666/5667/5668；不引入外部 IdP、SQLite 之外数据库、前端测试框架或其他范围外依赖。
- 安全 / 权限 / 数据影响：引入真实凭据校验与密码哈希存储；要求 state 防 CSRF、PKCE、授权码一次性且短时效、`redirect_uri` 白名单精确匹配（协议限 http/https，拒绝 userinfo 混淆）、access token 不经 URL 传递、令牌与密钥不写入日志、不暴露在前端产物或 URL；管理 API 要求已登录认证（未认证 401），本期无角色/管理员标识，任何已登录用户可访问；应用清单不参与授权；数据持久化于 SQLite，无历史业务数据迁移，初始化重复执行幂等。
- 相关 ADR：`docs/architecture/decisions/0001-per-app-vben-vendoring.md`（遵循，不修改）；是否新增 ADR 由技术设计阶段评估。`docs/architecture/overview.md`、`module-boundaries.md`、`technology-stack.md` 当前为空占位，后续设计/实施阶段同步。

## 5. 覆盖矩阵（FR/AC → FS）

| 来源编号 | 来源类型 | 覆盖 FS | 说明 |
| --- | --- | --- | --- |
| FR-1 | 功能需求 | FS-1、FS-8 | 后端工程/持久化基础在 FS-1；初始化与幂等机制在 FS-8 |
| FR-2 | 功能需求 | FS-3 | 真实凭据校验与 SSO 会话；账号禁用/删除与登录失败语义关联 FS-2 |
| FR-3 | 功能需求 | FS-4、FS-5 | OAuth 客户端注册配置在 FS-4；授权码流程、令牌/用户信息/登出端点在 FS-5 |
| FR-4 | 功能需求 | FS-4 | 白名单独立配置与校验；与 FS-7 的解耦约束对应 |
| FR-5 | 功能需求 | FS-2、FS-10 | 后端 CRUD 与用户生命周期行为在 FS-2；`iam-admin` 页面交互在 FS-10 |
| FR-6 | 功能需求 | FS-7、FS-10 | 后端应用清单 CRUD 在 FS-7；页面交互在 FS-10；默认应用记录见 FS-8 |
| FR-7 | 功能需求 | FS-9、FS-10 | 三前端真实认证接入在 FS-9；`iam-admin` 管理页面在 FS-10；配置/运行说明见 FS-12 |
| FR-8 | 功能需求 | FS-11 | 前后端登出/撤销与认证失效处理 |
| FR-9 | 功能需求 | FS-6 | 管理接口已认证要求与无角色约束；登录/授权端点校验对应 FS-5 |
| FR-10 | 功能需求 | FS-8、FS-12 | 初始用户与默认应用初始化在 FS-8；配置项、运行说明与文档同步在 FS-12 |
| AC-1 | 验收标准 | FS-1、FS-8 | 后端可构建/启动、SQLite 初始化、重启数据保留、重复初始化幂等 |
| AC-2 | 验收标准 | FS-8 | 初始用户（无角色）与默认应用 `iam-admin`、`file-admin`，重复初始化不重复 |
| AC-3 | 验收标准 | FS-3、FS-5、FS-9 | 未登录跳 SSO、真实用户登录回深链、URL 不含 access token |
| AC-4 | 验收标准 | FS-5、FS-9 | 已登录 SSO 会话下打开 `file-admin` 授权进入；直接未登录访问同样跳 SSO 并回跳 |
| AC-5 | 验收标准 | FS-2、FS-3 | 错误密码/不存在/禁用/删除用户无法登录，返回可读错误且不建立会话 |
| AC-6 | 验收标准 | FS-2、FS-10 | 用户管理 CRUD、新增可登录、禁用/删除不可登录、错误与无密码明文 |
| AC-7 | 验收标准 | FS-7、FS-10 | 应用管理 CRUD、校验与错误；应用增删改不影响登录授权与回跳白名单 |
| AC-8 | 验收标准 | FS-4、FS-5 | 非白名单、非 http/https、userinfo 混淆等非法 `redirect_uri` 被拒绝且不签发授权码 |
| AC-9 | 验收标准 | FS-5、FS-6 | 授权码一次性且短时效，重放/过期/无效失败；伪造/过期令牌访问受保护接口 401 |
| AC-10 | 验收标准 | FS-6 | 未认证访问用户/应用管理 API 返回 401；任何已登录用户可访问并完成 CRUD；登录/授权端点可匿名访问并校验 |
| AC-11 | 验收标准 | FS-11、FS-5 | 登出回 SSO、本地登录态清除、401/令牌失效可重新认证，无白屏与跳转循环 |
| AC-12 | 验收标准 | FS-9、FS-10 | 三前端 typecheck/build 通过；真实 IAM 为认证来源；生产构建不含 mock 实现/写死账号/密钥；端口保持 |
| AC-13 | 验收标准 | FS-12 | 受影响当前有效文档、API 契约与测试计划同步更新；历史记录与已批准 ADR 不改写 |
| US-1 | 用户故事 | FS-3、FS-5、FS-9 | 未登录访问受保护页面（含深链）引导至 SSO，真实登录后回到目标页面 |
| US-2 | 用户故事 | FS-3、FS-5、FS-9 | 已登录 SSO 会话打开 `iam-admin` 与 `file-admin` 无需重复输入账号密码 |
| US-3 | 用户故事 | FS-2、FS-10 | 已登录用户在 `iam-admin` 查看、检索、新增、编辑、删除用户并管理密码与启用状态 |
| US-4 | 用户故事 | FS-7、FS-10 | 已登录用户在 `iam-admin` 查看、检索、新增、编辑、删除接入应用 |
| US-5 | 用户故事 | FS-4、FS-7 | 运维独立配置 SSO 回跳白名单；应用清单增删改不影响登录授权与白名单 |
| US-6 | 用户故事 | FS-3、FS-11 | 登录失败可读提示；登出或凭证失效后回 SSO 重新认证，无白屏或跳转循环 |
| US-7 | 用户故事 | FS-1、FS-2、FS-3、FS-5、FS-7、FS-9、FS-12 | 通过真实 IAM 接口联调与自动化验证，不依赖开发期 mock 账号或 mock 登录接口 |
| §3.5 安全（非功能，未编号） | 非功能要求 | FS-2、FS-4、FS-5、FS-6、FS-11 | 功能切片覆盖行为性要求（密码哈希/不返回密码、白名单精确匹配、state/PKCE、授权码一次性、管理 API 认证、token 不经 URL 等）；日志/产物脱敏与输入校验实现细节由 Spec / 技术设计 / Plan 承载 |
| §3.5 兼容性（非功能，未编号） | 非功能要求 | FS-9、FS-10、FS-12 | hash 深链、端口/命令与前端接入行为覆盖；浏览器兼容与构建约束由 Spec / 设计 / Plan / 测试用例验证 |
| §3.5 可维护与模块边界（非功能，未编号） | 非功能要求 | FS-1、FS-12 | 后端布局/模块边界与文档同步覆盖；架构边界验证由设计 / Plan / 测试用例承载 |
| §3.5 数据一致性与可用性（非功能，未编号） | 非功能要求 | FS-1、FS-2、FS-7 | 唯一约束、CRUD 原子性、重启持久化与分页覆盖 |
| §3.5 可测试性（非功能，未编号） | 非功能要求 | - | 由后续 Spec / 技术设计 / Plan / 测试用例承载；原因：可区分状态码/错误响应及自动化验证设施需后续阶段定义（当前 `aspnet-core` 无可构建工程、前端无单元测试框架），不新增范围外测试框架 |
| §3.5 性能（非功能，未编号） | 非功能要求 | - | 由后续技术设计 / Plan 承载；原因：面向内部管理场景、不引入额外缓存或分布式组件，无需独立功能切片 |
| §3.5 文档同步（非功能，未编号） | 非功能要求 | FS-12 | 对应 AC-13 文档同步与运行说明 |

规则说明：

- 承接上游：上述每条 `FR-*` 与 `AC-*` 至少映射一个 `FS-*`；每个 `FS-*` 均有来源（§2 来源列与上表反向对应），无无来源切片。
- §3.5 中未映射到 `FS-*` 的非功能要求已写明原因与后续承载阶段，未静默遗漏。
- §3.7 非目标与 §4.2 不涉及范围不产生功能切片，统一列入 §8「不涉及范围」。

## 6. 风险与待确认

| 风险 / 问题 | 类型 | 影响 | 处理建议 | 是否阻塞 Gate 2 |
| --- | --- | --- | --- | --- |
| IAM 为新建模块，`docs/modules/iam/` 为空目录且 `aspnet-core/` 无可构建工程；模块文档与后端工程落点尚未建立 | `module_boundary` | 模块设计与工程落点不明确可能影响后续 Spec / 技术设计 / Plan 的映射 | 按已批准范围在 Spec / 技术设计中确定落点并同步模块文档；本阶段仅列为建议，不创建目录或文档 | 否 |
| 三个前端应用依赖 IAM 认证/管理 API，属跨模块/跨技术栈协作 | `cross_module` | 若不遵守公开契约会造成内部实现耦合，违反 AGENTS.md 模块边界 | 只依赖 IAM 公开 API 契约；由 Spec / 技术设计定义契约并写入 API 契约 | 否 |
| IAM OAuth2/OIDC 端点与用户/应用管理公开契约（路径、字段、令牌格式、错误响应）尚未定义 | `new_contract` | 契约不明确可能造成前端与后端理解偏差或返工 | 由 Spec / 技术设计定义并固化到 API 契约；本阶段不预填 schema | 否 |
| 真实认证流程替代开发期 mock 闭环，与 `frontend/sso-login` 当前有效文档/契约不一致 | `scope` | 现有需求/设计/测试计划/API 契约仍描述 mock 路径，未同步前存在文档偏差 | 按 AC-13 在实现完成后同步当前有效文档；历史变更记录与 ADR 不改写；本阶段仅只读引用 | 否 |
| 应用清单、OAuth 客户端注册与回跳白名单解耦边界若被突破，可能误联动登录授权或新增白名单管理界面 | `scope` | 引入不必要耦合或实现已明确不涉及的管理界面 | 在 Spec / 设计 / Plan 中明确解耦边界与非目标；后续测试覆盖「应用增删改不影响授权与白名单」 | 否 |
| 本期无角色/权限体系，管理接口任何已登录用户可访问；用户模型不引入角色/管理员字段 | `scope` | 可能被误解为需要管理员角色区分或越界实现 RBAC | 已由 Gate 1 人工澄清；在 Spec / 设计中明确 401 认证要求与无角色约束，并写入不涉及范围 | 否 |
| 测试基础设施限制：当前 `aspnet-core` 无可构建工程、前端无单元测试框架，行为验收依赖新建工程与四类测试适配 | `scope` | 若四类测试无法覆盖必需行为验收，后续测试用例阶段需返回 `needs_input` 或记 `BLOCKED` | 在技术设计 / 测试用例阶段按工作流评估四类测试覆盖，不引入范围外测试框架；本阶段不承诺验证方式 | 否 |
| 架构变更功能拆分（已拆分为 FS-1～FS-12，非不做拆分） | `no_decomposition` | 无（已存在功能切片） | 无需人工裁决；后续按切片映射 Spec / 设计 / Plan / 测试用例 | 否 |

- 未解决阻塞：无
- 需要人工裁决的问题：无（4 项人工澄清已于 Gate 1 确认并写入变更记录 §2.2 第 5～8 条；IAM 模块文档/工程落点与新公开契约为后续 Spec / 技术设计的待确认建议，不阻塞 Gate 2）
- 是否为粗粒度单切片：否（共 12 个功能切片，按可独立评审与后续映射拆分）

## 7. 关联文档

| 关系 | 路径 |
| --- | --- |
| 需求 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4（架构变更需求章节） |
| 变更记录 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` |
| Spec | `docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（已批准，Gate 3） |
| 技术设计 | 变更记录 §6（已批准，Gate 4 重新评审）；API 契约 `docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`；长期测试计划 `docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`；新增 ADR-0002 `docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`（已批准） |
| Plan | `docs/architecture/changes/0009-iam-sso-login-and-management.plan.md`（待创建） |
| 测试用例 | `docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（待创建） |
| 模块 / Feature 文档（只读引用） | `docs/modules/frontend/design.md`；`docs/modules/frontend/features/sso-login/requirements.md`、`design.md`、`test-plan.md`、`api-contract.yaml`；`docs/modules/file/design.md`（空占位，只读）；`docs/modules/iam/` 当前为空目录（无现有文档，新建 IAM 模块文档为待确认建议）；`docs/architecture/overview.md`、`module-boundaries.md`、`technology-stack.md`（当前为空占位，后续阶段同步） |
| 相关 ADR | `docs/architecture/decisions/0001-per-app-vben-vendoring.md`（遵循，不修改）；`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`（已批准，Gate 4 重新评审） |

## 8. 不涉及范围

- 不编写 Spec、技术设计、API 契约、Plan、测试用例、测试代码或产品代码。
- 不修改当前模块/Feature 文档、历史变更记录（ARCH-CHG-0001～0008、FUNC-CHG-0001）或已批准 ADR-0001。
- 不创建模块、Feature、目录、工程、测试框架或依赖；本阶段不创建 `docs/modules/iam/` 文档或后端工程，新建建议均待人工/后续阶段确认。
- 不扩大已批准需求范围；不把「顺手优化」写入切片：用户注册/自助修改或找回密码、多租户、角色与权限体系（含管理员角色区分、RBAC、菜单/数据权限）、应用清单扩展为 OAuth 客户端/白名单/登录限制/应用授权关系管理、刷新令牌、跨应用单点登出广播（SLO）、同意页、OIDC 动态客户端注册、发现文档、LDAP/AD/外部 IdP 联邦登录、SQLite 之外数据库、旧 mock 数据迁移、File 业务功能、AI Knowledge/Python 服务、生产部署/HTTPS/网关/容器/CI/CD/监控、前端单元测试/E2E 框架、`vendor/vben` 源码改造、删除 Vben 自带本地登录页均不涉及。
- 不在本文件预填实施步骤、文件所有权、测试命令或验证结果。

## 9. 草稿自检

- [x] （承接上游）每条 `FR-*`/验收标准至少映射一个 `FS-*`，且每个 `FS-*` 有来源
- [x] （独立模式）不适用：本次为承接上游（chained），未使用独立模式，已如实标注调用模式与关联上游
- [x] `FS-*` 唯一，切片边界与依赖清晰
- [x] 模块/Feature 映射只引用现有文档；新目录/新契约仅为建议
- [x] 架构变更已填写「功能影响 / 不做拆分」
- [x] 无技术设计、API schema、数据模型、Plan 步骤、测试用例或代码
- [x] 未修改当前 Feature/模块文档、变更记录或 ADR
- [x] 文档状态为「待批准」，未自行批准
