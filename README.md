# Nexus

**Nexus 是一个面向企业应用场景的技术平台，采用模块化架构，旨在提供可复用、可扩展的企业级基础能力。**

项目采用 Monorepo 组织方式，整合 .NET 后端、Python AI 服务以及 Vue 前端应用，探索企业应用的模块化设计、系统架构与 AI 工程实践。

## 1. 项目介绍

Nexus 致力于构建可复用的企业应用基础能力，降低不同业务系统在身份认证、文件管理及 AI 知识服务等方面的重复建设成本。

当前主要包含以下能力：

- **IAM（身份与访问管理）**：提供统一身份管理、认证、授权及应用权限管理能力；当前已实现 OAuth2/OIDC 授权码 + PKCE 登录、SSO 会话、用户管理与应用管理后端。
- **File（文件管理）**：提供统一文件存储、虚拟路径、文件管理及文档处理能力。
- **AI Knowledge（企业 AI 知识服务）**：基于企业文档构建知识检索与 AI 问答能力，实现结合用户权限的知识访问。

平台采用可扩展的模块化设计，未来可根据需要引入生产管理、质量管理等业务能力。

## 2. 系统架构

Nexus 采用 Monorepo 组织多个技术栈和业务能力，通过模块化设计组织系统功能，并保持各模块之间清晰的职责边界。

整体设计关注以下方面：

模块化组织：按照业务能力划分模块，明确各模块的职责与边界。

技术栈隔离：根据不同场景选择合适的技术栈，支持 .NET、Python 和 Vue 等技术体系协同开发。

依赖管理：明确模块之间的依赖关系，通过公开接口和契约进行协作，避免不必要的实现耦合。

部署灵活性：业务能力与具体部署单元解耦，根据实际需求组合和部署。

工程一致性：统一代码规范、开发流程、自动化测试及 AI Coding 工程实践。

各技术栈内部可以根据实际需要采用适合的架构模式。当前认证链路为：三个前端应用（`apps/iam-admin` 5666、`apps/file-admin` 5667、`apps/sso` 5668）统一接入 IAM 后端（`http://localhost:5000`，OAuth2/OIDC 授权码 + PKCE `S256` + 服务端 SSO 会话 + `HS256` JWT），详见 [系统架构](docs/architecture/overview.md)。

## 3. 业务模块

| 模块           | 职责               | 技术栈    |
| ------------ | ---------------- | ------ |
| IAM          | 身份管理、认证与授权       | .NET   |
| File         | 文件存储、文件管理与文档处理   | .NET   |
| AI Knowledge | 知识检索、RAG 与 AI 问答 | Python |
| 前端应用         | 管理后台与 AI 助手      | Vue    |

以上模块代表业务能力划分，并不意味着每个模块都需要独立部署。

## 4. 仓库结构

```text
Nexus/
├── apps/                   # 前端应用
│   ├── iam-admin/          # IAM 管理后台（Vben Admin v5 + Ant Design Vue）
│   ├── file-admin/         # 文件管理后台（Vben Admin v5 + Ant Design Vue）
│   └── sso/                # 通用 SSO 登录页
│
├── aspnet-core/            # .NET 后端
│   ├── Nexus.Iam.sln       # IAM 解决方案
│   ├── framework/          # 通用技术组件（待建）
│   ├── gateways/           # 网关（待建）
│   ├── modules/            # 业务模块
│   │   └── iam/            # IAM 模块（Domain / Application.Contracts / Application / EntityFrameworkCore / HttpApi + 测试）
│   ├── services/           # 部署宿主
│   │   └── Nexus.Iam.HttpApi.Host/
│   └── README.md           # 后端构建、运行与配置说明
│
├── fast-api/               # Python AI 后端（待建）
│   └── knowledgebase/
│
├── docs/                   # 项目文档
```

## 5. 技术栈

**后端**

- C# / .NET 8
- ABP 8.3.x
- Entity Framework Core 8 + SQLite（`data/nexus-iam.db`）
- JWT Bearer（`HS256`）、xUnit 测试
- RabbitMQ（暂未使用）

**AI 服务**

- Python
- FastAPI
- LLM / Embedding
- 向量检索

**前端**

- Vue 3
- TypeScript
- Vben Admin v5
- Ant Design Vue
- Node `^24` + pnpm `10.33.4`（corepack）

## 6. 快速开始

### 6.1 环境准备

- .NET SDK 8（后端构建、测试与运行）；
- Node `^24.0.0`（推荐 24.19.0）与 pnpm `10.33.4`（经 corepack 启用）；
- 本机 5000、5666、5667、5668 端口空闲。

### 6.2 启动 IAM 后端（先启动）

```bash
# 仓库根目录
dotnet build aspnet-core/Nexus.Iam.sln
dotnet run --project aspnet-core/services/Nexus.Iam.HttpApi.Host
```

- 默认监听 `http://localhost:5000`（`Urls` 或 `ASPNETCORE_URLS` 可覆盖）；
- 首次启动自动执行 EF Core 迁移并写入种子数据（SQLite 文件 `data/nexus-iam.db`，含预置默认应用 `iam-admin`、`file-admin` 与初始用户）；删除该文件后可重新初始化；
- **仅开发环境默认账号**：`admin / Admin@123456`（仅开发环境使用，配置位于 `aspnet-core/services/Nexus.Iam.HttpApi.Host/appsettings.Development.json`，含开发用 HS256 签名密钥）；生产环境必须通过环境变量覆盖 `Iam__Jwt__SigningKey` 与 `Iam__Seed__InitialUser__Password`；
- 更多配置、迁移、种子与测试说明见 [后端 README](aspnet-core/README.md)。

### 6.3 启动三个前端应用

每个应用在各自根目录安装依赖并启动（`/api` 由 Vite 代理到 `IAM_BACKEND_URL`，默认 `http://localhost:5000`，保留 `/api` 前缀不重写）：

```bash
cd apps/iam-admin && corepack pnpm install && corepack pnpm dev    # http://localhost:5666
cd apps/file-admin && corepack pnpm install && corepack pnpm dev   # http://localhost:5667
cd apps/sso && corepack pnpm install && corepack pnpm dev          # http://localhost:5668
```

### 6.4 登录流程

1. 打开 `http://localhost:5666` 或 `http://localhost:5667`，未登录时经授权端点 `GET http://localhost:5000/api/oauth/authorize`（授权码 + PKCE `S256`）被重定向到 SSO 登录页 `http://localhost:5668/login`；
2. 在 SSO 登录页提交账号密码 → `POST /api/auth/login` 校验凭据并创建 SSO 会话（HttpOnly Cookie）→ 回到授权端点换发一次性授权码 → 回跳目标应用；
3. 前端以授权码调用 `POST /api/oauth/token` 换取 `access_token` 与 `id_token`，并调用 `GET /api/oauth/userinfo` 获取用户信息；令牌不出现在 URL 中；
4. SSO 会话有效期内打开另一个后台无需重复输入账号密码；登出调用 `POST /api/auth/logout`，`iam-admin` 提供 `/iam/users`（`/api/users`）与 `/iam/apps`（`/api/apps`）管理页面；
5. 当前**明确不提供**：刷新令牌（refresh token / `refresh_token`）、跨应用单点登出广播（SLO）、发现文档（Discovery / JWKS）、同意页（consent）。

### 6.5 自动化测试

```bash
# 后端（仓库根目录；含 Unit Test 与 Integration Test）
dotnet test aspnet-core/Nexus.Iam.sln
```

前端验证为各自应用根目录执行 `corepack pnpm typecheck` 与 `corepack pnpm build`（无前端单元测试框架）。完整命令与环境说明见 [前端应用说明](apps/README.md)。

## 7. 项目文档

| 文档 | 说明 |
| --- | --- |
| [系统架构](docs/architecture/overview.md) | 系统整体架构、组件与认证链路 |
| [模块边界](docs/architecture/module-boundaries.md) | 模块职责与依赖约束 |
| [技术栈](docs/architecture/technology-stack.md) | 技术选型、安全原语与运行端口 |
| [IAM 模块设计](docs/modules/iam/design.md) | IAM 后端分层、数据模型、接口与配置 |
| [前端模块设计](docs/modules/frontend/design.md) | 前端应用、vendor 与 SSO 集成 |
| [SSO 登录设计](docs/modules/frontend/features/sso-login/design.md) | 授权码 + PKCE 前端与后端交互设计 |
| [后端 README](aspnet-core/README.md) | 后端构建、运行、数据库与配置 |
| [前端应用说明](apps/README.md) | 安装、启动、环境变量与常见问题 |
| [开发规范](AGENTS.md) | 仓库级开发与 AI 编码指令 |
| [架构决策记录](docs/architecture/decisions/) | 重要架构决策及其背景（ADR-0001、ADR-0002） |
| [变更记录 ARCH-CHG-0009](docs/architecture/changes/0009-iam-sso-login-and-management.md) | IAM 后端与 SSO 登录实现 |

## 8. 开发原则

- 明确模块职责，保持模块边界清晰。
- 跨模块通信优先依赖公开契约。
- 避免业务模块之间不必要的耦合。
- 优先选择简单、可维护的实现，避免过度设计。
- 通过构建、自动化测试和代码审查验证变更。
