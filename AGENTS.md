# AGENTS.md

本文件是 Nexus 仓库的 AI 编码与开发规范入口，适用于仓库内所有目录的 Agent 与开发者。子目录中的 AGENTS.md（如 `aspnet-core/AGENTS.md`）可在不违背本文件原则的前提下补充该技术栈的具体规则；发生冲突时，优先遵循离被修改文件更近的那份，但不得突破本文件规定的模块边界与变更流程。

## 1. 项目背景

Nexus 是面向企业应用场景的模块化技术平台，采用 Monorepo 组织 .NET 后端、Python AI 服务与 Vue 前端，按业务能力划分模块（IAM、File、AI Knowledge），目标是提供可复用、可扩展的企业级基础能力。

- 项目介绍与技术栈：[README.md](README.md)
- 系统架构：[docs/architecture/overview.md](docs/architecture/overview.md)（建设中）
- 模块边界：[docs/architecture/module-boundaries.md](docs/architecture/module-boundaries.md)（建设中）

## 2. 仓库结构

```text
apps/           # Vue 前端应用（iam-admin / file-admin / sso）
aspnet-core/    # .NET (ABP) 后端：framework / gateways / modules / services
fast-api/       # Python (FastAPI) AI 知识服务（knowledgebase）
docs/           # 架构、模块设计、变更记录、架构决策
```

当前仓库处于脚手架阶段：`docs/` 已建立文档体系，`apps/` 下三个前端应用已可构建运行（见 [apps/README.md](apps/README.md)），后端目录尚未包含可构建工程。新增代码时遵循 README 与 docs 中约定的目录划分，不要随意新增顶层目录。

## 3. 开始工作前

1. 阅读本文件与目标目录下已有的 AGENTS.md。
2. 阅读 [README.md](README.md) 了解模块划分。
3. 阅读目标模块/功能的设计文档，以及相关的 `changes/` 记录与架构决策（ADR）。
4. 判断本次工作是功能变更、模块设计变更还是架构变更，再按第 4 节创建变更记录。
5. 编码类任务按编码工作流执行：完整流程使用 `coding-workflow-full`（需求 → 功能拆分 → Spec → 技术设计 → Plan → 测试用例；需求、功能拆分、Spec、技术设计、测试用例五类文档按 Gate 1～5 人工确认，Plan 无人工门禁），其中需求/Gate 1、功能拆分/Gate 2、Spec/Gate 3、技术设计/Gate 4 四个上游阶段由独立工作流 Skill（`requirements-workflow`、`feature-workflow`、`spec-workflow`、`design-workflow`）封装，`coding-workflow-full` 以子工作流方式引入执行；用户也可直接调用这些 Skill，并选择承接上游（选择已存在的上游产出文档）或不承接上游（基于已有变更记录与用户上下文直接产出，文档如实标注独立模式、不编造上游编号/路径），目标文档已存在时须经人工确认才能覆盖并重置本阶段审批/State 且报告 `stale_downstream`。限定范围的 bug 修复使用 `coding-workflow-lightweight`（无 Spec 与功能拆分、不调用上游工作流 Skill、不创建上游 State/审批，仅测试用例一个人工门禁）；Lite 在适用性预检后询问用户是否选择上游文件（0～N 个仓库内已有文档，只读传入 Plan 并记入 `plan.state.md` 的 `source_docs`，不修改/不回写、不作为已批准上游，所选文件显示越界仍硬停止升级 Full）。流程见 [docs/development/workflow.md](docs/development/workflow.md)，Plan 契约见 [docs/development/plan-contract.md](docs/development/plan-contract.md)。Gate 5（Lite 为唯一人工门禁）同时批准测试用例与冻结的 `test-manifest.json`；测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类（`TC-U-*` / `TC-I-*` / `TC-SA-*` / `TC-BV-*`），不存在手工用例或四类之外的测试。其后每个 Plan 步骤按「测试实现→runner 红测→产品实现→runner 绿测」串行执行，测试代码只由 `test-case-impl-agent` 编写。测试只能通过 `.claude/workflow/tools/test-evidence/runner.py` 执行，green/final 裁决只能来自 `reducer.py` 生成的 `evidence-summary.json`，最终由 `test-case-execution-agent` 独立验证。进度 State 位于 `.claude/workflow/state/`，是从文档、审批与机器验证证据派生的视图，不替代变更记录。

需求不明确或涉及重要设计/架构决策时，先向人工确认，不要臆测实现。

## 4. 变更管理（强制）

任何对系统的实质变更，都不得跳过变更记录直接开始修改。详细规则见 [docs/development/change-management.md](docs/development/change-management.md)，执行时使用 change-management skill 的流程与模板。

### 4.1 判断变更层级并创建记录

| 变更类型 | 变更记录位置 |
| --- | --- |
| 功能变更 | `docs/modules/<module>/features/<feature>/changes/` |
| 模块设计变更 | `docs/modules/<module>/changes/`；涉及多个 Feature 时建立专门的变更 Feature |
| 架构变更 | `docs/architecture/changes/` |

### 4.2 记录要求

- 必须使用模板 [.claude/skills/change-management/templates/change-record.md](.claude/skills/change-management/templates/change-record.md)，不得省略变更背景、变更内容、变更范围、影响分析和最终实施结果。
- 记录中必须写明「不涉及范围」，防止实施时扩大修改面。
- 完成后回填实际实施结果；若与原计划不一致，必须记录差异及原因。
- 未完成验证的变更不得标记为已完成。

### 4.3 实施约束

- 涉及重要设计或架构决策时，先提交人工评审，批准后再实施。
- 严格按批准的变更范围执行，不得擅自扩大范围。
- 不得无理由推翻现有实现或进行无关重构。
- 不得擅自修改已批准的架构决策（ADR）。

## 5. 模块边界与依赖

- 模块按业务能力划分（IAM、File、AI Knowledge），职责边界必须清晰；各模块内部可按实际情况选择架构模式。
- 跨模块协作只依赖公开契约（接口、DTO、领域事件等），禁止直接引用其他模块的内部实现。
- 不得为图方便引入新的模块间耦合；新增依赖必须在变更记录的「影响分析」中说明。
- 技术栈相互隔离：.NET、Python、Vue 各自独立演进，跨栈协作通过 API 契约完成。
- 业务模块与部署单元解耦，不假设每个模块都独立部署。
- 优先选择简单、可维护的实现，避免过度设计。

## 6. 文档约定

- 模块文档：`docs/modules/<module>/design.md`
- 功能文档：`docs/modules/<module>/features/<feature>/`，包含 `requirements.md`、`design.md`、`test-plan.md`、`api-contract.yaml`
- 变更级功能拆分（Full）：与变更记录同目录的 `<NNNN-slug>.features.md`（功能变更为 `docs/modules/<module>/features/<feature>/changes/`，架构变更为 `docs/architecture/changes/`）。它是 Gate 2 批准的上游拆分基线，用于 `FR/AC → FS → Spec/设计/Plan/TC` 追踪，不是长期 Feature 文档；模板见 [.claude/workflow/templates/features.md](.claude/workflow/templates/features.md)
- 架构决策：`docs/architecture/decisions/`（ADR）
- 当前有效文档描述系统最新状态；历史过程保留在 `changes/` 与 ADR 中，不得因新版本发布而删除。
- 代码变更必须同步更新受影响的当前有效文档。
- 文档与 API 契约沿用现有语言与格式：中文文档、Markdown、OpenAPI YAML。
- `docs/` 下部分文件目前为空占位，按上述结构补全，不要另起目录或格式。

## 7. 各技术栈约定

- **.NET（aspnet-core/）**：C# / .NET / ABP / EF Core / RabbitMQ。遵循 ABP 模块化约定，模块保持独立可测试。栈内具体规则以 `aspnet-core/AGENTS.md` 为准（该文件完善前，先遵循本文件）。
- **Python（fast-api/）**：FastAPI；AI 能力涉及 LLM、Embedding、向量检索。代码组织在 `fast-api/knowledgebase/` 内。
- **前端（apps/）**：Vue 3 + TypeScript，应用按 `iam-admin`、`file-admin`、`sso` 划分；两个 admin 基于 Vben Admin v5（各自私有 `vendor/vben/`）并使用 Ant Design Vue。运行方式与目录约定以 [apps/README.md](apps/README.md) 与各应用 README 为准。

## 8. 构建、测试与验证

- 前端应用的安装、启动、类型检查与构建命令见 [apps/README.md](apps/README.md)，且必须在各应用根目录执行；后端尚无统一构建/测试命令。各模块的标准构建、测试命令应写入对应目录的 README 或子目录 AGENTS.md，并以此为准。
- 提交变更前，必须通过受影响模块的构建与自动化测试；测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类，必需验收无法由四类覆盖时须在测试设计阶段返回 `needs_input`（Lite 硬停止并建议升级完整流程），不得以人工项或 `UNVERIFIED` 结论替代。测试执行与裁决以 `.claude/workflow/tools/test-evidence/` 的 runner/reducer 为准（见 [工具说明](.claude/workflow/tools/test-evidence/README.md)），不接受直接命令、手写哈希或口头 PASS。架构约束（模块边界）应通过代码审查或架构测试验证。
- 仅修改文档的变更，至少检查链接有效、目录结构符合第 6 节约定。
- 无法执行某项验证时，必须如实说明原因，不得默认为通过；缺少工程、adapter 或可验证 profile 时记为 `BLOCKED`，不得伪造证据。

## 9. 禁止事项

- 未经变更记录直接修改系统。
- 擅自扩大变更范围或修改范围外的模块。
- 删除、改写历史变更记录或已批准的架构决策。
- 绕过模块边界直接引用其他模块的内部实现。
- 在未验证的情况下宣称变更已完成。
