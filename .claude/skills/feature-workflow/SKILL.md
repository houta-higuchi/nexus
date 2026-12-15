---
name: feature-workflow
description: 功能拆分阶段独立工作流 Skill（Full Gate 2）。可由用户直接调用，也可由 coding-workflow-full 作为子工作流引入。支持两种执行方式：承接上游（选择已批准需求文档，沿关联链读取，目标文档已存在时经确认覆盖）与不承接上游（基于已有变更记录与用户上下文直接输出功能拆分文档）。调用 feature-agent 产出 <NNNN-slug>.features.md，校验、维护关联、由 state-agent 创建 feature State、执行 Gate 2 人工审批并返回统一交接摘要。
---

# 功能拆分阶段工作流（feature-workflow）

## 用途与边界

本 Skill 封装 Full **功能拆分阶段**的完整生命周期：入口/模式判定 → 上游或上下文校验 → 覆盖检查 → 调用 `feature-agent` → 产出校验 → 文档关联 → `state-agent` 创建 State → Gate 2 人工审批 → 审批记录 → 统一交接摘要。

- 可由用户以 `/feature-workflow` 直接调用（`caller: user`），也可由 `coding-workflow-full` 作为子工作流调用（`caller: full`，固定 `invocation_mode: chained`）。
- 本 Skill 不写 Spec、技术设计、Plan、测试用例或代码；不调用其他阶段 Skill；不用于 Lite；独立调用审批完成后停止，不自动串联下游。
- 子代理不能提问、审批或派生代理；`AskUserQuestion` 与人工审批只在主对话执行；State 只由 `state-agent` 写入。
- 规则依据：`AGENTS.md`、`docs/development/workflow.md`、模板 `.claude/workflow/templates/features.md` 与 `.claude/workflow/templates/state-file.md`。

## 输入

- `invocation_mode`: `chained | standalone`（Full 调用必为 `chained`；用户直接调用时可由用户显式指定，否则启动时询问）
- `caller`: `full | user`
- 仓库根、`change_id`（承接上游时从上游文档/变更记录推导，独立模式由已有变更记录推导）、变更层级、模块/Feature、用户上下文/需求原文、上游文档路径、变更记录路径、已有 State 路径、人工/修改意见（如有）

## 流程

### 1. 入口与模式判定

- `caller: full`：必须 `invocation_mode: chained`；若缺失模式或上游文档，返回 `needs_input`。不询问模式。
- `caller: user` 且未提供 `invocation_mode`：用 `AskUserQuestion` 选择：
  - 「承接上游（选择已批准上游文档）」
  - 「不承接上游（直接输出功能拆分文档）」

### 2a. `chained`（承接上游）

1. **上游选择**：用 `AskUserQuestion` 或用户在请求中显式给出的路径，确定直接上游产出文档（需求文档 `requirements.md` 或架构变更记录的需求章节）。可从仓库中已存在的候选文档列出选项；有歧义时必须确认。沿上游文档「关联文档」读取更上游链（功能拆分只需需求层；架构变更确认需求章节锚点与「功能影响」预期）。
2. **前置校验**：
   - 上游文档存在、非空、状态「已批准」：功能/模块变更检查需求文档状态；架构变更检查架构变更记录「当前状态：已批准」及需求章节完整。
   - 对应上游 State `.claude/workflow/state/<change-id>/requirements.state.md` 存在且在「审批记录」中有有效批准；缺失或未批准返回 `needs_input` / `blocked`，提示先完成 `requirements-workflow` 的 Gate 1，不在本 Skill 内绕过门禁。
   - 变更记录存在（从上游/变更记录推导 `change_id`、变更层级、模块/Feature）；目标目录已存在。缺失时返回 `needs_input` / `blocked`，不创建目录、不猜测编号。
3. **目标路径**：与变更记录同目录的 `<NNNN-slug>.features.md`（架构变更同为 `docs/architecture/changes/<NNNN-slug>.features.md`）。
4. **覆盖检查**（见第 3 步）后，以 `invocation_mode: chained` 调用 `feature-agent`。

### 2b. `standalone`（不承接上游）

1. **上下文收集**：用 `AskUserQuestion`（最多 4 问）或使用用户已提供信息，收集最小必要上下文：
   - 已有变更记录路径（**必须已存在**；可来自 `requirements-workflow` 或用户提供）；
   - 模块/Feature（或架构变更标记）、变更目标与约束的自然语言说明；
   - 目标文档路径（默认按变更记录同目录 `<NNNN-slug>.features.md` 推导，需向用户确认）。
   变更记录不存在、非空校验失败或上下文不足时返回 `needs_input`，建议先运行 `requirements-workflow` 或提供已有变更记录；**不自行创建变更记录、不猜测编号**。
2. **不要求上游文档**：不读取、不链接、不验证上游阶段文档，不检查上游 State 审批。
3. **覆盖检查**（见第 3 步）后，以 `invocation_mode: standalone` 调用 `feature-agent`。

### 3. 目标文档已存在则覆盖

1. 生成前检测目标路径是否已存在；若存在，用 `AskUserQuestion` 明确提示「将覆盖已有文档并重置本阶段审批/State；旧内容不保留（仓库未初始化 Git 时请自行备份）；下游文档/State 可能失效」，选项「确认覆盖」/「取消」。
2. 取消：结束流程，不改写任何文件、不创建/重置 State，返回原状态与路径。
3. 确认：允许 `feature-agent` 覆盖，记录 `overwritten: true`；文档状态为「待批准」；调用 `state-agent create` 将本阶段 State 重置为 `waiting_approval` 且保留历史审批与状态历史（旧批准视为历史无效）。
4. 不自动删除或改写下游文档；检测同一变更已有下游文档/State（`spec → design → plan → test-cases` 顺序），列入 `stale_downstream` 并提示必须重新运行下游 Skill；`caller: full` 时由 Full 按失效链处理，`caller: user` 时仅报告并提示重跑。

### 4. 调用 `feature-agent`

使用 Agent 工具（`subagent_type: feature-agent`），传入：

```text
仓库根：<repo-root>
模式：full
invocation_mode：<chained | standalone>
caller：<full | user>
change_id：<CHANGE-ID>
变更层级：<功能 / 模块设计 / 架构>
module/feature：<...>
已批准需求：<chained：requirements.md 路径或架构变更记录及需求章节；standalone：未承接（独立模式）>
变更记录：<路径>
State：<feature state 路径（如已存在）>
人工审批/修改意见：<如有>
overwrite_confirmed：<true | false>
任务：按 feature-agent 定义完成功能拆分文档（<NNNN-slug>.features.md），返回统一交接摘要与审批摘要。
```

### 5. 处理返回值与校验

- `needs_input`：
  - 若缺口属于需求范围/验收语义：`caller: full` 时返回 `needs_input` 并附上游缺口与建议回退 `requirements-workflow`；`caller: user` 时 `AskUserQuestion` 澄清，或提示先重跑 `/requirements-workflow`，不自动调用其他 Skill。
  - 其他澄清问题：`AskUserQuestion` 后重调 `feature-agent`（最多 2 次修订）。
- `blocked` / `failed`：报告并结束，不创建/更新 State。
- `success`：校验功能拆分文档：
  - `chained`：每个 `FR-*`/验收标准至少映射一个 `FS-*`，每个 `FS-*` 有来源；`FS-*` 唯一，切片边界、模块/Feature 映射、依赖与不涉及范围清晰；架构变更有「功能影响 / 不做拆分」结论。
  - `standalone`：文档头部/关联区明确标注「调用模式：独立（未承接上游）」「关联上游：未承接（独立模式）」；`来源 FR/AC` 与覆盖矩阵如实写「不适用（独立模式，来源：用户输入）」并给出用户输入摘要；不得编造 `FR-*`/`AC-*` 或上游路径；`FS-*` 唯一且来源可追溯至用户输入。
  - 两种模式均：无技术设计、API schema、数据模型、Plan 步骤、测试用例或代码；新模块/新目录/新公开契约仅为待确认建议，未创建任何目录；文档状态「待批准」。
  - 新模块/新契约/跨模块依赖风险在 Gate 2 向用户披露，由用户裁决；本 Skill 不创建目录、不修改当前有效文档。
  - 不合格时把缺口反馈给 `feature-agent` 修订，最多 2 次；仍不合格则暂停并报告。

### 6. 文档关联与变更记录

- 新文档「关联文档」：`chained` 指向上游需求/变更记录/下游（待创建）；`standalone` 上游写「未承接（独立模式）」，仅关联变更记录、模块/Feature 文档与下游占位，不虚构上游链接。
- `chained`：仅在上游文档的「关联文档」表补回功能拆分链接（由本 Skill 用 Edit 完成，不改写上游规范性内容）。
- 在变更记录 §12（或约定关联节）记录功能拆分文档路径与「工作流 State：`.claude/workflow/state/<change-id>/`」；不改写 §10/§11，不伪造审批。

### 7. State 与 Gate 2

1. 调用 `state-agent`：

```text
action: create
mode: full
invocation_mode: <chained | standalone>
change_id: <CHANGE-ID>
feature: <module/feature 或架构变更标记>
stage: feature
status: waiting_approval
approval_required: true
document: <features 路径>
source_docs: chained 为 [<需求路径/链上文档>]；standalone 为 []
depends_on: chained 保持默认 [requirements]；standalone 明确传 []
change_record: <变更记录路径>
备注：功能拆分草案已完成，等待人工审批；<standalone：独立模式：未承接上游>
```

2. 展示 `approval_summary`（切片列表、FR/AC 覆盖或独立模式来源、模块/Feature 落点、边界风险、不涉及范围），用 `AskUserQuestion`：
   - `caller: full`：「批准功能拆分，进入 Spec（推荐）」/「需要修改」/「暂停流程」。
   - `caller: user`：「批准本阶段文档（推荐）」/「需要修改」/「暂停」。
3. 批准：`state-agent record-approval`（时间、审批人、结论「批准」、意见）；用 Edit 将功能拆分文档状态改为「已批准」；变更记录保持当前状态（不改为已批准/进行中，除非原状态规则要求）；补充变更记录 §12 与上游文档关联表链接。
4. 修改：回传 `feature-agent` 修订并重新校验，State 保持/更新 `waiting_approval` 并追加历史，再次 Gate 2；若涉及需求实质变化，`caller: full` 返回 `needs_input` 由 Full 回退 `requirements-workflow` 重走 Gate 1，`caller: user` 提示先重跑需求 Skill。
5. 暂停：State 保持 `waiting_approval`，报告文档与 State 路径并结束。

### 8. 返回统一交接摘要

- `status`: `success | waiting_approval | needs_input | blocked | failed`（`success` 仅表示文档已产出、已获人工批准且审批记录已写入 State；用户暂停返回 `waiting_approval`）
- `invocation_mode`、`caller`、`change_id`、`stage: feature`、`gate: Gate 2`
- `files_written / files_modified`、`document_path`、`document_paths`、`document_status`
- `state_path`、`state_status`、`approval`
- `overwritten`、`stale_downstream`
- `feature_slices`、`coverage`、`module_mapping`、`boundary_risks`
- `questions`、`risks`、`next_actions`、`approval_summary`

## 禁止事项

- 不绕过 Gate 1 / Gate 2，不自行批准、不伪造审批/State/覆盖确认。
- 不写 Spec、设计、Plan、测试用例、代码或下游 State；不调用其他阶段 Skill。
- `standalone` 不读取/验证上游文档或 State，不编造 `FR-*`/`AC-*`/`FS-*` 来源，不自行创建变更记录或目录。
- 不修改上游已批准文档的规范性内容（仅允许在「关联文档」表补回链接）；不修改历史变更记录、ADR 或当前有效 Feature 文档正文。
- 不自动重置/改写下游文档；不创建目录、新模块/Feature 目录或工程脚手架。
