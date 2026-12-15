---
name: requirements-workflow
description: 需求阶段独立工作流 Skill（Full Gate 1）。可由用户直接调用，也可由 coding-workflow-full 作为子工作流引入；从自然语言需求开始，调用 manage-agent 产出需求文档（架构变更为变更记录需求章节）与变更记录草案，校验产出、建立文档关联、由 state-agent 创建 requirements State、执行 Gate 1 人工审批并记录审批，返回统一交接摘要。不做功能拆分、不做上游文档承接选择。
---

# 需求阶段工作流（requirements-workflow）

## 用途与边界

本 Skill 封装完整流程（Full）**需求阶段**的完整生命周期：调用 `manage-agent` → 校验产出 → 文档关联 → `state-agent` 创建 State → Gate 1 人工审批 → 审批记录 → 统一交接摘要。

- 可直接由用户以 `/requirements-workflow` 调用（`caller: user`），也可由 `coding-workflow-full` 引入为子工作流（`caller: full`）。
- 需求阶段**没有上游产出文档**，不提供「承接上游／不承接上游」选择：无论哪种调用方式都从自然语言需求开始；`manage-agent` 负责定位模块/Feature、分配编号并创建变更记录草案。
- 本 Skill 不调用 `feature-agent` / `spec-agent` / `tech-agent` / `plan-agent` / 测试代理，不做功能拆分、Spec、设计、Plan、测试或编码；独立调用审批完成后停止，不自动串联下游 Skill。
- 子代理不能向用户提问、不能审批、不能再派生代理；`AskUserQuestion` 与人工审批只在主对话执行。State 只由 `state-agent` 写入。
- 规则依据：`AGENTS.md`、`docs/development/workflow.md`、`docs/development/change-management.md`、`change-management` Skill 与模板。

## 输入

Skill 接收：

- `invocation_mode`: `chained | standalone`（由 Full 传入为 `chained`；用户直接调用为 `standalone`；两者需求流程相同，无上游文档）
- `caller`: `full | user`
- 仓库根（默认当前仓库根）、用户需求原文、关联模块/Feature 线索（未知时由 `manage-agent` 定位）、建议变更编号（如有）、已有 State 路径（如有）、人工澄清意见（如有）、反馈/修改意见（如有）
- 升级信息（如有，Full 或用户提供）：从轻量流程升级时的原 Plan 与被拒绝的轻量变更记录路径（仅引用，新建变更编号，不复用）

缺少用户需求原文时，先用 `AskUserQuestion` 收集，不得臆造需求。

## 流程

### 1. 入口与调用 `manage-agent`

使用 Agent 工具（`subagent_type: manage-agent`），传入：

```text
仓库根：<repo-root>
模式：full
invocation_mode：<chained | standalone>
caller：<full | user>
用户需求原文："""<完整原文>"""
关联模块/Feature 线索：<已知线索，或「未知，请定位」>
建议变更编号：<如无则「请扫描后分配」>
已有 State：<无 / 路径>
人工澄清意见：<如有>
升级信息：<无 / 路径；新建变更编号并引用，不复用>
overwrite_confirmed：<目标需求文档已存在时是否已获用户覆盖确认；默认 false>
任务：按 manage-agent 定义完成需求与变更记录草案，返回统一交接摘要。
```

返回值处理：

- `needs_input`：
  - 若原因是**目标需求文档已存在、需确认覆盖**：用 `AskUserQuestion` 明确提示「将覆盖已有文档并重置本阶段审批/State，旧内容不保留（仓库未初始化 Git 时请自行备份）」，选项「确认覆盖」/「取消」。确认后以 `overwrite_confirmed: true` 重新调用 `manage-agent` 并记录 `overwritten: true`；取消则不改写任何文件并结束。
  - 其他问题：整理 `questions`，用 `AskUserQuestion` 一次最多问 4 个关键问题（提供候选与推荐），把回答作为「人工澄清意见」重新调用。
- `blocked` / `failed`：向用户报告阻塞原因并结束，不写 State。
- `success`：校验产出：
  - 需求文档存在、非空，含背景/目标、功能需求编号（`FR-*`）、验收标准、非目标、关联文档；架构变更的需求章节完整。
  - 变更记录使用强制模板，含 §2-§5、§7、§8、§9 与明确的「不涉及范围」；§10/§11 未被填写成结果；状态为「待评审」。
  - 下游功能拆分、Spec/设计/Plan/测试用例链接已建立或标注「待创建」。
  - 不合格时把具体缺口反馈给 `manage-agent` 修订，最多 2 次；仍不合格则暂停并报告。

### 2. 覆盖检查

- 若本次写入覆盖了已存在的需求文档或更新已有文档：确认已按第 1 步完成覆盖确认，`overwritten: true`。
- 扫描同一变更目录与 `.claude/workflow/state/<change-id>/` 中已存在的下游文档与 State（按 `feature → spec → design → plan → test-cases` 顺序），列入 `stale_downstream` 并在摘要返回；本 Skill 不自动重置或改写下游文档/State（Full 调用由 Full 按失效链处理；用户直接调用时提示用户必须重新运行下游 Skill）。

### 3. 关联与变更记录

- 需求文档 / 架构变更记录的「关联文档」指向变更记录及下游（待创建占位）；架构变更记录同时注明 `.features.md` / `.spec.md` / `.plan.md` / `.test-cases.md` 后续路径。
- 在变更记录 §12 关联信息追加「工作流 State：`.claude/workflow/state/<change-id>/`」（State 创建后写入）。不改写 §10/§11，不伪造审批。

### 4. 创建 State 并 Gate 1

1. 调用 `state-agent`：

```text
action: create
mode: full
invocation_mode: <chained | standalone>
change_id: <CHANGE-ID>
feature: <module/feature 或架构变更标记>
stage: requirements
status: waiting_approval
approval_required: true
document: <requirements 文件路径；架构变更时填写同一变更记录文件路径>
source_docs: []
depends_on: []
change_record: <变更记录路径>
备注：需求与变更记录草案已完成，等待人工审批；调用来源：<Full 子工作流 / 用户独立调用>。
```

2. 向用户展示 `approval_summary`（需求范围、影响、不涉及范围、风险、待确认问题），用 `AskUserQuestion`：
   - `caller: full`：选项「批准需求，进入功能拆分（推荐）」/「需要修改」/「暂停流程」。
   - `caller: user`：选项「批准本阶段文档（推荐）」/「需要修改」/「暂停」。
3. 批准后：
   - 调用 `state-agent`，`action: record-approval`，写入时间、审批人（用户未提供则「用户」）、结论「批准」、意见。
   - 功能/模块变更：用 Edit 将需求文档状态改为「已批准」；架构变更：以变更记录「当前状态」为准。
   - 用 Edit 把变更记录「当前状态」改为「已批准」。
4. 需要修改：把意见传给 `manage-agent` 修订；修订后重新校验并再次走 Gate 1（State 保持/更新 `waiting_approval`，追加历史）；若需求实质变化，返回 `stale_downstream` 提示下游旧批准失效（Full 由 Full 重置下游；独立调用提示用户重跑下游 Skill）。
5. 暂停：State 保持 `waiting_approval`，报告文档与 State 路径并结束。

### 5. 返回统一交接摘要

审批完成（或暂停/阻塞）后停止并返回：

- `status`: `success | waiting_approval | needs_input | blocked | failed`（`success` 仅表示文档已产出、已获人工批准且审批记录已写入 State；用户暂停返回 `waiting_approval`）
- `invocation_mode`、`caller`、`change_id`、`stage: requirements`、`gate: Gate 1`
- `files_written / files_modified`、`document_path`、`document_paths`（含变更记录）、`document_status`
- `state_path`、`state_status`、`approval`（批准/修改/暂停结论与审批人）
- `overwritten`、`stale_downstream`
- `questions`、`risks`、`next_actions`、`approval_summary`
- `change_level`、`module/feature`

## 禁止事项

- 不做功能拆分、Spec、技术设计、Plan、测试用例或编码；不创建下游文档或下游 State。
- 不自行批准、不伪造审批人/审批结论/State；审批只写入 `state-agent` 记录的审批结果。
- 不跳过 `manage-agent` 直接写需求文档或变更记录；不修改历史变更记录、已批准 ADR 或当前有效模块/Feature 文档的规范性内容。
- 不自动调用其他上游 Skill；不删除或改写已存在的下游文档内容；不创建目录或工程脚手架。
