---
name: design-workflow
description: 技术设计阶段独立工作流 Skill（Full Gate 4）。可由用户直接调用，也可由 coding-workflow-full 作为子工作流引入。支持两种执行方式：承接上游（选择已批准 Spec 文档，沿关联链读取功能拆分与需求，目标文档已存在时经确认覆盖）与不承接上游（基于已有变更记录与用户上下文直接输出设计文档）。调用 tech-agent 产出 Feature design.md/架构设计章节、api-contract.yaml、test-plan.md 与必要 ADR，校验、维护关联、由 state-agent 创建 design State、执行 Gate 4 人工审批并返回统一交接摘要。
---

# 技术设计阶段工作流（design-workflow）

## 用途与边界

本 Skill 封装 Full **技术设计阶段**的完整生命周期：入口/模式判定 → 上游或上下文校验 → 覆盖检查 → 调用 `tech-agent` → 产出校验 → 文档关联 → `state-agent` 创建 State → Gate 4 人工审批 → 审批记录 → 统一交接摘要。

- 可由用户以 `/design-workflow` 直接调用（`caller: user`），也可由 `coding-workflow-full` 作为子工作流调用（`caller: full`，固定 `invocation_mode: chained`）。
- 本 Skill 不写功能拆分、Spec、Plan、测试用例或代码；不调用其他阶段 Skill；不用于 Lite；独立调用审批完成后停止，不自动串联下游。
- 子代理不能提问、审批或派生代理；`AskUserQuestion` 与人工审批只在主对话执行；State 只由 `state-agent` 写入。既有 ADR 不得修改，只能新建 ADR 并在设计中说明取代关系。
- 规则依据：`AGENTS.md`、`docs/development/workflow.md`、模板 `.claude/workflow/templates/state-file.md`、`.claude/workflow/templates/spec.md`、`.claude/workflow/templates/plan.md`。

## 输入

- `invocation_mode`: `chained | standalone`（Full 调用必为 `chained`；用户直接调用时可由用户显式指定，否则启动时询问）
- `caller`: `full | user`
- 仓库根、`change_id`、变更层级、模块/Feature、用户上下文、上游文档路径、变更记录路径、已有 State 路径、人工/修改意见（如有）

## 流程

### 1. 入口与模式判定

- `caller: full`：必须 `invocation_mode: chained`；缺失模式或上游文档返回 `needs_input`。
- `caller: user` 且未提供 `invocation_mode`：用 `AskUserQuestion` 选择：
  - 「承接上游（选择已批准 Spec 文档）」
  - 「不承接上游（直接输出设计文档）」

### 2a. `chained`（承接上游）

1. **上游选择**：用 `AskUserQuestion` 或用户显式提供路径，确定直接上游产出文档（Spec 文档 `<NNNN-slug>.spec.md`）。有歧义时确认。沿 Spec 文档「关联文档」读取更上游链：功能拆分文档 `<NNNN-slug>.features.md` 与需求文档/架构变更记录需求章节；架构变更还需读取功能影响章节。
2. **前置校验**：
   - Spec 文档存在、非空、状态「已批准」；链上功能拆分文档与需求/架构变更记录存在且状态「已批准」。
   - 对应上游 State `.claude/workflow/state/<change-id>/spec.state.md`（以及更上游 `feature.state.md` / `requirements.state.md`）存在且有有效批准记录；缺失/未批准返回 `needs_input`/`blocked`，提示先完成 `spec-workflow` 的 Gate 3，不绕过门禁。
   - 变更记录存在；推导 `change_id`、变更层级、模块/Feature；目标目录已存在。缺失时返回 `needs_input` / `blocked`，不创建目录、不猜测编号。
3. **目标文档**：
   - 功能/模块变更：Feature `design.md`（`docs/modules/<module>/features/<feature>/design.md`），配套 `api-contract.yaml`、`test-plan.md`，必要 ADR 新建于 `docs/architecture/decisions/`。
   - 架构变更：设计章节写入 `docs/architecture/changes/<NNNN-slug>.md`（与需求同一记录的不同章节）；State 的 `document` 指向该变更记录路径；必要 ADR 新建。
   - 目标路径有歧义时向用户确认。
4. **覆盖检查**（见第 3 步）后，以 `invocation_mode: chained` 调用 `tech-agent`。

### 2b. `standalone`（不承接上游）

1. **上下文收集**：用 `AskUserQuestion`（最多 4 问）或使用用户已提供信息，收集：
   - 已有变更记录路径（**必须已存在**；可由 `requirements-workflow` 生成或用户提供）；
   - 模块/Feature（或架构变更标记）、设计目标、约束与技术上下文说明、目标技术栈；
   - 目标设计文档路径（Feature `design.md` 或架构变更记录设计章节，需向用户确认）。
   变更记录缺失/非空校验失败/上下文不足时返回 `needs_input`，建议先运行 `requirements-workflow` 或提供已有变更记录；不自行创建变更记录、不猜测编号。
2. **不要求上游文档**：不读取、不链接、不验证上游阶段文档，不检查上游 State 审批。
3. **覆盖检查**（见第 3 步）后，以 `invocation_mode: standalone` 调用 `tech-agent`。

### 3. 目标文档已存在则覆盖

1. 生成前检测目标设计文档是否已存在；若存在，用 `AskUserQuestion` 明确提示「将覆盖已有设计文档（并可能更新配套 api-contract/test-plan）并重置本阶段审批/State；旧内容不保留（仓库未初始化 Git 时请自行备份）；下游文档/State 可能失效」，选项「确认覆盖」/「取消」。
2. 取消：结束流程，不改写任何文件、不创建/重置 State，返回原状态与路径。
3. 确认：允许 `tech-agent` 覆盖，记录 `overwritten: true`；文档状态为「待批准」；调用 `state-agent create` 将本阶段 State 重置为 `waiting_approval`，保留历史审批与状态历史（旧批准视为历史无效）。
4. 不自动删除或改写下游文档；检测同一变更已有下游文档/State（`plan → test-cases` 如已存在），列入 `stale_downstream` 并提示必须重新运行下游阶段/Skill；`caller: full` 由 Full 按失效链处理（Plan 重做、测试用例旧批准失效），`caller: user` 仅报告并提示重跑。

### 4. 调用 `tech-agent`

使用 Agent 工具（`subagent_type: tech-agent`），传入：

```text
仓库根：<repo-root>
模式：full
invocation_mode：<chained | standalone>
caller：<full | user>
change_id：<CHANGE-ID>
变更层级：<功能 / 模块设计 / 架构>
module/feature：<...>
已批准需求：<chained：路径或架构记录章节；standalone：未承接（独立模式）>
已批准功能拆分：<chained：features 路径；standalone：未承接（独立模式）>
已批准 Spec：<chained：spec 路径；standalone：未承接（独立模式）>
变更记录：<路径>
State：<design state 路径（如已存在）>
上游审批摘要：<chained：Gate 1 / Gate 2 / Gate 3>
人工/修改意见：<如有>
overwrite_confirmed：<true | false>
任务：按 tech-agent 定义完成设计、API 契约/test-plan/ADR，返回统一交接摘要。
```

### 5. 处理返回值与校验

- `needs_input`：
  - 需求/功能拆分/Spec 缺口：`caller: full` 返回 `needs_input` 并附缺口与建议回退的对应子工作流；`caller: user` 提示先重跑对应上游 Skill。不自动调用其他 Skill。
  - 其他澄清问题：`AskUserQuestion` 后重调 `tech-agent`（最多 2 次修订）。
- `blocked` / `failed`：报告并结束，不创建/更新 State。
- `success`：校验设计文档：
  - 两种模式均：职责与数据流、失败路径、错误处理、模块边界、兼容性、安全/权限、配置、验证方式；按 Unit Test、Integration Test、Static Analysis、Build Verification 四类说明验证（行为验收可落到 Unit/Integration；当前无可用设施时如实说明，不虚构命令）；API 变更必须有契约，行为变更必须有 test-plan；文档关联与变更记录 §5-§7 已更新，§8 指向待创建 Plan，§9 引用待创建测试用例，§10/§11 未伪造。
  - `chained`：每个 `FS-*` 与 `AC-S*` 都有设计响应；设计响应 `FS-*` 与 Spec 验收标准；若发现模块边界或 ADR 冲突，暂停并让用户决策，不静默绕过。
  - `standalone`：设计头部/关联区明确标注「调用模式：独立（未承接上游）」「关联上游：未承接（独立模式）」；功能切片/上游追踪响应区如实写「不适用（独立模式，来源：用户输入）」并记录用户输入来源；不得编造 `FR-*`/`AC-*`/`FS-*` 或上游路径；设计仍需覆盖影响范围、模块边界、失败路径、兼容性与四类测试验证方式。
  - 两种模式均：文档状态「待批准」（架构变更为变更记录内设计章节，由变更记录状态体现）；不合格反馈 `tech-agent` 修订，最多 2 次；仍不合格暂停并报告。

### 6. 文档关联与变更记录

- 新文档「关联文档」：`chained` 指向上游需求、功能拆分、Spec、变更记录与下游（待创建）；`standalone` 上游写「未承接（独立模式）」，仅关联变更记录、模块/Feature 文档与下游占位。
- `chained`：仅在上游文档（Spec / 功能拆分 / 需求如有）的「关联文档」表补回设计链接（由本 Skill 用 Edit 完成，不改写上游规范性内容）。
- 在变更记录 §12（或约定关联节）记录设计文档/契约/test-plan/ADR 路径与「工作流 State：`.claude/workflow/state/<change-id>/`」；不改写 §10/§11，不伪造审批。架构变更设计章节写入同一变更记录的既有设计章节，不覆盖需求章节。

### 7. State 与 Gate 4

1. 调用 `state-agent`：

```text
action: create
mode: full
invocation_mode: <chained | standalone>
change_id: <CHANGE-ID>
feature: <module/feature 或架构变更标记>
stage: design
status: waiting_approval
approval_required: true
document: <design.md 路径；架构变更时填写同一变更记录文件路径>
source_docs: chained 为 [<需求路径>, <功能拆分路径>, <Spec 路径>]（含链上文档）；standalone 为 []
depends_on: chained 保持默认 [spec]；standalone 明确传 []
change_record: <变更记录路径>
备注：技术设计草案已完成，等待人工审批；<standalone：独立模式：未承接上游>
```

2. 展示 `approval_summary`（设计要点、影响范围、`FS-*` 响应或独立模式来源、边界/兼容/风险、不涉及范围），用 `AskUserQuestion`：
   - `caller: full`：「批准技术设计，进入 Plan（推荐）」/「需要修改」/「暂停流程」。
   - `caller: user`：「批准本阶段文档（推荐）」/「需要修改」/「暂停」。
3. 批准：`state-agent record-approval`；用 Edit 将设计文档状态改为「已批准」（架构变更以变更记录为准），并把变更记录「当前状态」改为「进行中」；补充变更记录 §12 与上游文档关联表链接。
4. 修改：回传 `tech-agent` 修订并重新校验，再次 Gate 4；若涉及 Spec 语义变化或功能拆分/需求变化，`caller: full` 返回 `needs_input` 由 Full 回退对应上游子工作流重走对应 Gate，`caller: user` 提示先重跑对应上游 Skill。
5. 暂停：State 保持 `waiting_approval`，报告并结束。

### 8. 返回统一交接摘要

- `status`: `success | waiting_approval | needs_input | blocked | failed`（`success` 仅表示文档已产出、已获人工批准且审批记录已写入 State）
- `invocation_mode`、`caller`、`change_id`、`stage: design`、`gate: Gate 4`
- `files_written / files_modified`、`document_path`、`document_paths`（含 api-contract/test-plan/ADR）、`document_status`
- `state_path`、`state_status`、`approval`
- `overwritten`、`stale_downstream`
- `questions`、`risks`、`next_actions`、`approval_summary`

## 禁止事项

- 不绕过 Gate 1–4，不自行批准、不伪造审批/State/覆盖确认。
- 不做功能拆分、不重写 Spec 语义、不写 Plan/测试用例/代码或下游 State；不调用其他阶段 Skill。
- `standalone` 不读取/验证上游文档或 State，不编造 `FR-*`/`AC-*`/`FS-*` 来源或验收映射，不自行创建变更记录或目录。
- 不修改上游已批准文档的规范性内容（仅允许在「关联文档」表补回链接）；不修改历史变更记录、已批准 ADR 或当前有效 Feature 文档正文（设计目标文档按确认覆盖除外）。
- 不自动重置/改写下游文档；不创建目录、新模块/Feature 目录或工程脚手架。
