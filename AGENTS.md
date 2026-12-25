# AGENTS.md

本文件是 Nexus 仓库的 AI 编码与开发规范入口，适用于仓库内所有目录的 Agent 与开发者。子目录中的 AGENTS.md（如 `aspnet-core/AGENTS.md`）可在不违背本文件原则的前提下补充该技术栈的具体规则；发生冲突时，优先遵循离被修改文件更近的那份，但不得突破本文件规定的模块边界与变更流程。

## 1. 项目背景

Nexus 是面向企业应用场景的模块化技术平台，采用 Monorepo 组织 .NET、Node.js、Python 与 Vue 各技术栈，按业务能力划分模块（IAM、File、AI 等），目标是提供可复用、可扩展的企业级基础能力。

- 使用 Matt Pocock Skills 时，按需查阅 [本地工单](docs/agents/issue-tracker.md)、[分类标签](docs/agents/triage-labels.md)和[领域文档](docs/agents/domain.md)规则。
- 项目介绍与技术栈：[README.md](README.md)
- 工作流与架构图：[Excalidraw 源文件](docs/excalidraw/)

## 2. 仓库结构

```text
apps/           # Vue 前端应用（iam-admin / file-admin / sso / ai-assistant / ai-admin）
aspnet-core/    # .NET (ABP) 后端：framework / gateways / modules / services
nodejs/         # 企业 AI 平台工作区
fast-api/       # 按需接入的 Python 专业服务
docs/<module>/<feature>/ # 按业务模块和功能组织的文档
docs/excalidraw/         # 工作流与架构图
```

前端应用的运行方式见 [apps/README.md](apps/README.md)。新增代码时遵循 README 中约定的目录划分，不要随意新增顶层目录。

### Git 工作树

在主仓库同级的 `nexus-worktrees/` 下创建工作树。功能集成使用 `<feature>/`，临时工单使用 `<feature>-<NN>/`，例如 `iam-login/` 和 `iam-login-01/`。禁止将工作树放在系统临时目录。工单合入后，确认工作树干净再清理，保留功能集成工作树供验收。

## 3. 开始工作前

1. 阅读本文件与目标目录下已有的 AGENTS.md。
2. 阅读 [README.md](README.md) 了解模块划分。
3. 阅读目标模块已有的设计文档、变更记录与架构决策（如有）。
4. 判断本次工作是功能变更、模块设计变更还是架构变更，再按第 4 节创建变更记录。
5. 原 Full / Lite 工作流已停用，等待重新设计。变更管理、人工评审和验证要求仍按下文执行。

需求不明确或涉及重要设计/架构决策时，先向人工确认，不要臆测实现。

## 4. 变更管理（强制）

任何对系统的实质变更，都不得跳过变更记录直接开始修改。

### 4.1 判断变更层级并创建记录

按影响范围区分功能变更、模块设计变更和架构变更。围绕单个功能的变更记录与该功能文档一起存放在 `docs/<module>/<feature>/changes/`，例如 [IAM 统一登录变更记录](docs/iam/login/changes/0001-login.md)。模块级和跨功能架构变更的独立记录位置待定。

### 4.2 记录要求

- 变更记录须包含变更背景、变更内容、变更范围、影响分析和最终实施结果。
- 记录中必须写明「不涉及范围」，防止实施时扩大修改面。
- 完成后回填实际实施结果；若与原计划不一致，必须记录差异及原因。
- 未完成验证的变更不得标记为已完成。

### 4.3 实施约束

- 涉及重要设计或架构决策时，先提交人工评审，批准后再实施。
- 严格按批准的变更范围执行，不得擅自扩大范围。
- 不得无理由推翻现有实现或进行无关重构。
- 不得擅自修改已批准的架构决策（ADR）。

## 5. 模块边界与依赖

- 模块按业务能力划分（IAM、File、AI 等），职责边界必须清晰；各模块内部可按实际情况选择架构模式。
- 跨模块协作只依赖公开契约（接口、DTO、领域事件等），禁止直接引用其他模块的内部实现。
- 不得为图方便引入新的模块间耦合；新增依赖必须在变更记录的「影响分析」中说明。
- 技术栈相互隔离：.NET、Node.js、Python、Vue 各自独立演进，跨栈协作通过 API 契约完成。
- 业务模块与部署单元解耦，不假设每个模块都独立部署。
- 优先选择简单、可维护的实现，避免过度设计。

## 6. 文档约定

- 新增功能文档时，先确定所属业务模块和功能，查找并复用 `docs/<module>/<feature>/`。功能目录不存在时先创建。模块根目录 `docs/<module>/` 仅用于模块级共享文档，禁止将单个功能的文档直接放在此处。
- 例如 [IAM 统一登录](docs/iam/login/) 使用 `docs/iam/login/`，按需在该目录维护 `requirements.md`、`design.md`、`domain-model.md`、`GLOSSARY.md`、`tasks.md` 和 `changes/`。同一模块的其他功能使用各自的同级目录。
- 工作流与架构图保存在 `docs/excalidraw/`。
- 当前有效文档描述系统最新状态；历史过程保留在 `changes/` 与 ADR 中，不得因新版本发布而删除。
- 代码变更必须同步更新受影响的当前有效文档。
- 文档与 API 契约沿用现有语言与格式：中文文档、Markdown、OpenAPI YAML。

## 7. 各技术栈约定

- **.NET（aspnet-core/）**：C# / .NET / ABP / EF Core / RabbitMQ。遵循 ABP 模块化约定，模块保持独立可测试。栈内具体规则以 `aspnet-core/AGENTS.md` 为准（该文件完善前，先遵循本文件）。
- **Node.js（nodejs/）** 企业 AI 平台使用 TypeScript、NestJS、Fastify 和独立 pnpm workspace。遵循 [Node.js 规范](nodejs/AGENTS.md) 和 [AI 架构](docs/ai/architecture.md)。
- **Python（fast-api/）** 专业文档解析、OCR 等按需依照 [Python 规范](fast-api/AGENTS.md) 接入。动态分析代码仅在隔离的 Sandbox 执行。
- **前端（apps/）**：Vue 3 + TypeScript，独立应用包括 `iam-admin`、`file-admin`、`sso`、`ai-assistant` 和 `ai-admin`。各 admin 基于 Vben Admin v5（各自私有 `vendor/vben/`）并使用 Ant Design Vue。运行方式与目录约定以 [apps/README.md](apps/README.md) 与各应用 README 为准。

## 8. 构建、测试与验证

- 前端应用的安装、启动、类型检查与构建命令见 [apps/README.md](apps/README.md)，且必须在各应用根目录执行；后端尚无统一构建/测试命令。各模块的标准构建、测试命令应写入对应目录的 README 或子目录 AGENTS.md，并以此为准。
- 提交变更前，必须通过受影响模块的构建与自动化测试；测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类，必需验收无法由四类覆盖时须在测试设计阶段返回 `needs_input`，不得以人工项或 `UNVERIFIED` 结论替代。架构约束（模块边界）应通过代码审查或架构测试验证。
- 仅修改文档的变更，至少检查链接有效、目录结构符合第 6 节约定。
- 无法执行某项验证时，必须如实说明原因，不得默认为通过；缺少工程 时记为 `BLOCKED`，不得伪造证据。

## 9. 禁止事项

- 未经变更记录直接修改系统。
- 擅自扩大变更范围或修改范围外的模块。
- 删除、改写历史变更记录或已批准的架构决策。
- 绕过模块边界直接引用其他模块的内部实现。
- 在未验证的情况下宣称变更已完成。
