# 模块边界与依赖约束

Nexus 按业务能力划分模块（IAM、File、AI Knowledge），前端应用位于 `apps/`，各技术栈相互隔离。本文件约定模块职责、允许的依赖方向与禁止事项。

## 1. 模块划分

| 模块 / 单元 | 位置 | 职责 | 技术栈 |
| --- | --- | --- | --- |
| IAM | `aspnet-core/modules/iam/`、宿主 `aspnet-core/services/Nexus.Iam.HttpApi.Host/` | 身份认证（OAuth2/OIDC 授权码 + PKCE）、SSO 会话、令牌签发与撤销、用户管理、应用管理 | .NET 8 / ABP 8.3.x / EF Core + SQLite |
| File | `aspnet-core/modules/file/`（待建） | 文件存储、文件管理与文档处理 | .NET |
| AI Knowledge | `fast-api/knowledgebase/`（待建） | 知识检索、RAG 与 AI 问答 | Python / FastAPI |
| 前端应用 | `apps/iam-admin`、`apps/file-admin`、`apps/sso` | 管理后台与统一 SSO 登录页 | Vue 3 + TypeScript |

## 2. 允许的依赖方向

- **前端应用 → IAM 后端**：只通过公开 HTTP API 契约协作，接口前缀 `/api`，包括 `/api/auth/login`、`/api/oauth/authorize`、`/api/oauth/token`、`/api/oauth/userinfo`、`/api/auth/logout`、`/api/users`、`/api/apps`。开发环境通过 Vite `/api` 代理（目标 `IAM_BACKEND_URL`，默认 `http://localhost:5000`）访问；生产由网关同源转发。
- **前端应用之间**：不共享代码、不共享依赖、不共享 pnpm workspace；协作仅通过浏览器 URL 跳转与 IAM 公开契约。`apps/sso` 只与 IAM 后端交互（`POST /api/auth/login` 与授权端点跳转）。
- **IAM 后端内部各层**：Domain（无依赖）← Application.Contracts ← Application ← HttpApi ← Host；EntityFrameworkCore 实现 Domain 仓储接口。跨层只依赖接口/DTO，不把 `DbContext` 泄漏到 Application/HttpApi。
- **IAM 与应用清单**：应用管理（`iam_apps`，`/api/apps`）仅维护平台接入应用台账；OAuth 客户端注册（`Iam:OAuth:Clients`）与回跳白名单（`Iam:OAuth:RedirectWhitelist`）由后端配置独立维护，二者完全解耦，应用 CRUD 不改变登录授权。
- **其他模块 → IAM**：后续模块如需认证，应只依赖 IAM 公开 API 契约（Bearer access token 校验、用户信息接口），不得直接访问 IAM 数据库或内部实现。

## 3. 数据边界

- 每个模块拥有自己的数据：IAM 独占 SQLite 数据库 `data/nexus-iam.db`（表 `iam_users`、`iam_apps`、`iam_sessions`、`iam_authorization_codes`、`iam_revoked_tokens`），其他模块不得直接读写该库。
- 跨模块数据交换通过 API 契约与 DTO（如 `UserDto`、`AppDto`、`OAuthUserInfoResponse`）完成。
- 前端本地存储只保存本应用的临时 OAuth pending（`sessionStorage`）与 access token / 用户展示信息；不持久化 `id_token`，不保存密码或任何签名密钥。

## 4. 安全边界

- JWT 签名密钥 `Iam:Jwt:SigningKey`、初始用户密码等敏感配置只存在于 IAM 后端配置/环境变量，不入库、不进前端环境变量或构建产物、不写入日志。
- 前端不持有 OAuth client secret（公开客户端 + PKCE S256）；`redirect_uri` 白名单由后端精确匹配校验。
- 仅 `IamBearer` scheme 认可的 access token 可用于管理 API 与 `/api/oauth/userinfo`；`id_token` 不可作为 Bearer，仅用于前端身份展示。
- 用户模型无角色/管理员字段；管理 API 任意已登录用户可调用（本期无 RBAC，后续需求再引入）。

## 5. 禁止事项

- 直接引用其他模块的内部实现（包括跨模块引用 .NET 内部类型、跨应用复制前端代码、跨模块直连数据库）。
- 绕过公开 API 契约调用后端内部端点或依赖未文档化字段。
- 前端持有签名密钥、client secret 或把令牌放入 URL 查询参数。
- 修改 `vendor/vben/` 公共框架源码（遵循 ADR-0001；确有必要时按 `vendor/vben/VENDOR.md` 流程记录）。
- 在 `apps/` 根目录或仓库根目录创建共享 pnpm workspace / lockfile。
- 为方便引入新的模块间耦合；新增依赖必须在变更记录「影响分析」中说明。

## 6. 验证方式

- 架构约束通过代码审查与静态检查验证（如 `docs/modules/frontend/features/sso-login/test-plan.md` 中列出的 Static Analysis 检查：禁止残留的 mock 接口/密钥、前端产物不包含签名密钥、受保护历史文档未修改）。
- 模块边界由各模块 design 文档与 ADR 约束：[ADR-0001](decisions/0001-per-app-vben-vendoring.md)（前端 vendor）、[ADR-0002](decisions/0002-iam-oauth-pkce-jwt-tokens.md)（IAM 认证与令牌）。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [系统架构概览](overview.md) | 组件、运行关系与认证链路 |
| [技术栈](technology-stack.md) | 技术选型与版本 |
| [IAM 模块设计](../modules/iam/design.md) | IAM 模块职责、接口与配置 |
| [前端模块设计](../modules/frontend/design.md) | 三个前端应用与认证接入 |
| [SSO 登录设计](../modules/frontend/features/sso-login/design.md) | 前端授权码 + PKCE 流程 |
| [变更记录 ARCH-CHG-0009](changes/0009-iam-sso-login-and-management.md) | 需求、设计与实施记录 |
