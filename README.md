# Nexus

**Nexus 是一个面向企业应用场景的技术平台，采用模块化架构，旨在提供可复用、可扩展的企业级基础能力。**

项目采用 Monorepo 组织方式，整合 .NET 业务后端、Vue 前端与可在隔离环境运行的 Node.js AI 平台，按需接入 Python 专业计算服务，探索企业应用的模块化设计、系统架构与 AI 工程实践。

## 1. 项目介绍

Nexus 致力于构建可复用的企业应用基础能力，降低不同业务系统在身份认证、文件管理及 AI 知识服务等方面的重复建设成本。

主要能力与规划如下。

- **IAM（身份与访问管理）**：提供统一身份管理、认证、授权及应用权限管理能力。
- **File（文件管理）**：提供统一文件存储、虚拟路径、文件管理及文档处理能力。
- **[企业 AI 助手](docs/ai/architecture.md)** 可用合成资料验证个人会话、文件问答、原版引用、受控工具与隔离计算。[指定文件问答](docs/ai/assistant/changes/0099-integration.md)已使用真实 SSO、IAM、File 和隔离手册通过首批验收。[本人私有 TXT 问答与受控目录 CSV 统计](docs/ai/assistant/tasks.md#各专项的适用范围)已分别在隔离站点联调。尚未接入企业资料或切换生产。

平台采用可扩展的模块化设计，未来可根据需要引入生产管理、质量管理等业务能力。

## 2. 系统架构

Nexus 采用 Monorepo 组织多个技术栈和业务能力，通过模块化设计组织系统功能，并保持各模块之间清晰的职责边界。

整体设计关注以下方面：

模块化组织：按照业务能力划分模块，明确各模块的职责与边界。

技术栈隔离：根据不同场景选择合适的技术栈，支持 .NET、Node.js、Python 和 Vue 等技术体系协同开发。

依赖管理：明确模块之间的依赖关系，通过公开接口和契约进行协作，避免不必要的实现耦合。

部署灵活性：业务能力与具体部署单元解耦，根据实际需求组合和部署。

工程一致性：统一代码规范、开发流程、自动化测试及 AI Coding 工程实践。

各技术栈内部可以根据实际需要采用适合的架构模式。

## 3. 业务模块

| 模块           | 职责               | 技术栈    |
| ------------ | ---------------- | ------ |
| IAM          | 身份管理、认证与授权       | .NET   |
| File         | 文件存储、文件管理与文档处理   | .NET   |
| 企业 AI 平台（隔离验证） | Agent 执行、知识检索、记忆、工具、技能、模型和评测 | Node.js / TypeScript |
| 前端应用         | 管理后台与 AI 助手      | Vue    |

以上模块代表业务能力划分，并不意味着每个模块都需要独立部署。

## 4. 仓库结构

```text
Nexus/
├── apps/                   # 前端应用
│   ├── iam-admin/          # IAM 管理后台（Vben Admin v5 + Ant Design Vue）
│   ├── file-admin/         # 文件管理后台（Vben Admin v5 + Ant Design Vue）
│   ├── sso/                # 通用 SSO 登录页
│   ├── ai-assistant/       # 企业 AI 助手
│   └── ai-admin/           # AI 管理后台
│
├── aspnet-core/            # .NET 后端
│   ├── framework/          # 通用技术组件
│   ├── gateways/           # 网关
│   ├── modules/            # 业务模块
│   │   ├── iam/
│   │   └── file/
│   └── services/           # 部署宿主
│
├── nodejs/                 # 企业 AI 平台工作区
├── fast-api/               # Python 文档解析与隔离计算实验
│
├── deploy/                 # 全仓交付清单与上海双机安装计划
└── docs/                   # 使用指南与 Excalidraw 图纸
```

运行 `./deploy/nexus plan` 可在本地核对工程归属与节点安排。详见[部署计划说明](deploy/README.md)。

## 5. 技术栈

**后端**

- C#
- .NET
- ABP
- Entity Framework Core
- RabbitMQ

**AI 平台（隔离验证）**

- TypeScript / NestJS / Fastify / Pi Agent Core
- Python 专业解析服务与隔离计算按需接入
- LLM / Embedding
- PostgreSQL / pgvector / 混合检索

**前端**

- Vue 3
- TypeScript
- Vben Admin v5
- Ant Design Vue

## 6. 快速开始

开发环境配置及运行说明将在此逐步完善。

- 开发环境准备
- 项目配置
- 数据库初始化
- 后端服务启动
- 前端应用启动
- 自动化测试

五个 Vue 应用分别安装和启动，见[前端应用说明](apps/README.md)。本地验证 AI 时先构建 [Node.js 后端](nodejs/README.md)，再按[助手](apps/ai-assistant/README.md)或[管理后台](apps/ai-admin/README.md)说明启动对应的回环服务和前端。仅使用隔离合成资料。

## 7. 项目文档

| 文档 | 说明 |
| --- | --- |
| [IAM 统一登录与应用授权](docs/iam/login/requirements.md) | 已确认的需求、设计和分阶段验收计划 |
| [IAM 统一授权与数据权限](docs/iam/authorization/design.md) | 九阶段已在隔离环境实施，尚未切换生产。参见[验证结果与接入限制](docs/iam/authorization/changes/0002-implementation.md) |
| [企业 AI 助手](docs/ai/architecture.md) | [需求与决策](docs/ai/assistant/requirements.md) · [阶段与验收](docs/ai/assistant/tasks.md) · [Node.js 规范](nodejs/AGENTS.md) |
| [Matt Pocock Skills 使用指南](docs/mattpocock-skills.md) | Codex 提示词示例和技能速查 |
| [工作流与架构图](docs/excalidraw/) | Excalidraw 源文件 |
| [开发规范](AGENTS.md) | 仓库级开发与 AI 编码指令 |
| [.NET 后端开发规范](aspnet-core/AGENTS.md) | [目录与类型速查](aspnet-core/docs/project-structure.md)、[编码约定](aspnet-core/docs/coding-conventions.md)、[测试与架构检查](aspnet-core/docs/testing.md) |

## 8. 开发原则

- 明确模块职责，保持模块边界清晰。
- 跨模块通信优先依赖公开契约。
- 避免业务模块之间不必要的耦合。
- 优先选择简单、可维护的实现，避免过度设计。
- 通过构建、自动化测试和代码审查验证变更。
