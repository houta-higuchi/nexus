---
name: coding-workflow-lightweight
description: Nexus 轻量编码流程（Lightweight Mode，fix bug）：自然语言缺陷在适用性预检后可询问用户是否选择上游文件（只读、可选）再进入 Plan（复现、根因、范围与风险分析）→ 变更级测试用例与测试实现映射/runner manifest（唯一人工门禁）→ 每步串行执行测试实现/红测 → 单一技术栈产品实现 → 绿测 → 最终独立验证（runner + reducer 证据）→ State 完成。无 Spec、无 Plan 风险审批；不调用上游工作流 Skill；越界即硬停止并建议完整流程。
disable-model-invocation: true
---

# 轻量编码流程（Lightweight Mode）

## 用途与适用性

用于 Nexus 中**限定范围的缺陷修复**：现有行为与预期不符，修复可在单一模块/应用、单一技术栈内完成，可通过现有测试、类型检查、构建或明确的复现检查验证（测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类）。

**不适用于**：新功能、需要功能拆分或功能扩张、跨模块或跨应用改动、公开 API/数据结构/权限行为变更、架构或 ADR 变更、数据库迁移、需要改变当前有效需求/设计/test-plan 语义、需要引入新依赖/测试框架/工程，或无法复现且根因不明的问题。出现这些情况必须硬停止，建议 `coding-workflow-full`。

- 无 Spec 文档与 Spec State；由 `plan-agent` 在 Plan 中吸收复现、根因、影响范围与风险分析。
- **不读取、不创建变更级功能拆分文档**（`<NNNN-slug>.features.md`），也没有 feature State 或 Gate 2；不调用 `requirements-workflow` / `feature-workflow` / `spec-workflow` / `design-workflow` 等上游子工作流，不创建上游阶段 State、不引入 Gate 1～4。若缺陷修复需要功能切片、新功能或跨 Feature 扩张，硬停止并升级 Full。
- **可选上游文件**：适用性预检通过后、调用 `plan-agent` 前，用 `AskUserQuestion` 询问是否选择仓库内已存在的上游文件（0～N 个，只读参考）；所选文件写入 Plan「关联上游」与 `plan.state.md` 的 `source_docs`，仅作参考、不修改/不回写所选文档、不要求上游审批、不使其成为已批准上游阶段的替身。所选文件显示越界时仍硬停止并建议升级 Full。
- **唯一人工门禁（唯一 HITL）**是编码前的测试用例确认；不设 Plan 风险审批。
- 越出轻量范围的变更只能停止并转 Full，不得以人工审批「接受风险」的方式继续。

流程权威说明见 `docs/development/workflow.md`；Plan 契约见 `docs/development/plan-contract.md`；变更管理规则见 `docs/development/change-management.md` 与 `change-management` Skill。

## 编排原则

1. Skill 在主对话编排；子代理不能提问、审批或再派生代理。
2. **无 Spec、无 Plan 门禁**；Plan State 初始 `in_progress`。唯一人工门禁是测试用例（Gate）。
3. State 只由 `state-agent` 写入 `.claude/workflow/state/<change-id>/`；Lite 只有 `plan` 与 `test-cases` 两个 State。
4. 变更记录强制存在（由 `plan-agent` 在适用性检查通过后创建）。
5. 产品实现代理只按已批准 Plan 的产品文件所有权修改；不得夹带重构、依赖升级、跨栈改动或修改已批准文档语义；不得写/改测试。
6. 验证不得伪造；测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类，只能通过 `.claude/workflow/tools/test-evidence/runner.py` 执行，裁决只能来自 `reducer.py` 生成的 `evidence-summary.json`；四类无法覆盖必需验收或需要新增测试设施时硬停止并建议 Full，不得用人工项、`UNVERIFIED` 或口头结论通过。
7. 测试用例与测试实现映射/manifest 只能由 `test-case-design-agent` 设计，测试代码只能由 `test-case-impl-agent` 编写；缺陷或覆盖不足必须回退并重新人工确认，产品实现代理不得修改用例、manifest 或测试。
8. 每步绿测与最终验证由 `test-case-execution-agent` 只读执行；步骤 `GREEN_OK` 与最终 `FINAL_PASS` 只能来自 summary。

## 流程总览

| 阶段 | 代理 | 产出 | State | 人工门禁 |
| --- | --- | --- | --- | --- |
| 1. plan | `plan-agent` | `changes/NNNN-slug.plan.md` + 变更记录草案（含复现/根因/范围/风险） | `plan.state.md` | 无 |
| 2. test-cases | `test-case-design-agent` | `changes/NNNN-slug.test-cases.md`（含测试实现映射）+ `NNNN-slug.test-manifest.json` | `test-cases.state.md` | **唯一 HITL** |
| 3. coding | `test-case-impl-agent` + 单一技术栈产品实现代理 + `test-case-execution-agent(green)` | 测试/夹具、产品代码、runner result 与每步 red/green summary | 进度与 red/complete 证据记于 plan State | 无 |
| 4. test | `test-case-execution-agent(final)` | final runner result 与 `evidence-summary.json` 裁决 | 证据回填 test-cases State | 无（失败/阻塞按规则停止或修复） |
| 5. closure | Skill + `state-agent` | 变更记录 §10/§11、全部 State done | 全部 State | 无 |

`coding / verification / closure` 是执行阶段，只出现在索引 `next_stage`，不创建 State 文件。

## 开始前预检

1. 读取 `AGENTS.md`、`docs/development/workflow.md`、`docs/development/change-management.md` 与相关模块/Feature 文档。
2. 扫描 `.claude/workflow/state/`（目录不存在则继续）：
   - 同一变更存在未完成 State：报告阶段与状态，让用户选择「恢复 / 重新开始 / 取消」。
   - 其他未完成变更：提示但不干预。
3. **适用性硬检查**：若需求属于新功能、需要功能拆分或功能扩张、跨模块/跨应用、架构/ADR、公开契约/数据结构/权限行为变化、数据库迁移、新依赖/测试框架/工程或范围不清，**立即停止**，说明理由并建议以新变更编号使用 `coding-workflow-full`（由 `requirements-workflow` 从需求阶段开始，随后必须经过 Gate 2 功能拆分）；不创建任何 State、变更记录或文档，也不进行风险「接受」审批。
4. 明确问题所属模块/Feature、单一技术栈与应用根目录；不明确时先做澄清问题（`AskUserQuestion` 仅用于澄清，不是审批），不调用 `plan-agent`。
5. **选择上游文件（可选）**：在适用性预检通过后、调用 `plan-agent` 前，用 `AskUserQuestion` 询问：
   - 「选择上游文件」：用户提供一个或多个仓库内已存在的上游文档路径（如 `requirements.md`、`design.md`、`test-plan.md`、相关变更记录，或独立工作流已产出的既有文档），支持多选或用户填写路径；
   - 「不选择，直接按自然语言进入 Plan」：保持现有 Lite 路径，不引用上游文件。
   - 若用户已在请求中显式给出上游路径，仍须确认是否使用这些路径，不得静默忽略。
   - **校验**：所选文件必须存在、非空且可读；缺失/为空时返回 `needs_input`（`AskUserQuestion`）请用户重选或选择不选择，不猜测路径、不创建或修改上游文件、不要求上游审批状态。
   - **范围复核**：读取所选文件后按第 3 步与「风险条件」复核；若显示需要新功能、功能拆分/功能扩张、跨模块/跨应用、架构/ADR、公开契约/数据结构/权限行为变化、数据库迁移、新依赖/测试框架/工程或需要新上游文档等，**硬停止**并建议以新变更编号升级 `coding-workflow-full`；不得因选择了上游文件而放宽 Lite 范围。
   - 将所选路径列表记为 `upstream_files`（0～N 个，只读），传入阶段 1 的 `plan-agent` 调用与 `plan.state.md source_docs`。

## 风险条件（Plan 阶段同样适用）

命中以下任一条件即**硬停止**并建议完整流程：

- 涉及模块边界或跨模块公开契约、跨应用改动
- 涉及已批准 ADR 或需要新 ADR
- 数据库结构或数据迁移
- 破坏性 API 或兼容性变化
- 安全/权限行为变化
- 需要改变当前有效需求/设计/test-plan 语义
- 需要功能拆分、新功能或跨 Feature 扩张
- 需要扩大原始范围（重构、依赖升级等）
- 无法复现，或根因疑似设计缺陷
- 需要引入测试框架、新依赖或新工程
- 需要两个及以上代码技术栈（`docs` 同步步骤除外）
- 所选上游文件（`upstream_files`）的内容显示命中上述任一条件

不得把上述停止改造成人工审批；Lite 中不存在「接受风险继续」的合法路径。所选上游文件仅供 Plan 参考，不使其成为已批准上游阶段的替身；需要新上游文档时停止并建议 Full 或独立调用上游 Skill，不在 Lite 内自动生成。

---

## 阶段 1：Plan（无 Spec）

### 1.1 调用 `plan-agent`

Agent 工具（`subagent_type: plan-agent`），传入：

```text
仓库根：/Users/pang/cc_project/nexus
模式：lightweight
缺陷原文："""<完整原文>"""
关联模块/Feature 线索：<已知，或「未知，请定位」>
建议变更编号：<如无则「请扫描全部既有变更记录，按全仓库唯一的 FUNC-CHG 编号分配」>
技术栈 / 应用根：<已知线索>
上游文件（upstream_files）：<用户选择的上游文件路径列表（0～N 个，只读）；未选择则「无」>
已有 State：<无 / 路径>
任务：按 plan-agent 定义完成只读复现、根因/范围分析、适用性检查、变更记录草案与最小修复 Plan，返回统一交接摘要。
```

### 1.2 处理返回值

- `needs_input`：
  - 若为上游文件缺失/为空/不可读或无法确认用途：用 `AskUserQuestion` 请用户重新选择上游文件或选择不选择，重新调用 `plan-agent`；不得猜测路径。
  - 其他复现信息/范围缺口：用 `AskUserQuestion` 收集（最多 4 问），重新调用 `plan-agent`。
- `blocked` 且 `upgrade_recommended: true`：**硬停止**，向用户报告命中的风险条件与依据，建议以新变更编号调用 `coding-workflow-full`；不得创建或继续任何 Lite 文档/State（若已存在草稿，保留但不继续）。
- 其他 `blocked` / `failed`：报告并停止。
- `success`：校验产出：
  - Plan 存在，包含现象、可复制复现步骤与证据、复现状态、根因（已确认或标注假设）、影响范围、适用性结论、实施策略、步骤、**产品文件所有权**、依赖、测试类型与预期（四类）、验证命令、验收标准、证据要求（runner summary/result 哈希与测试文件指纹，或 N/A）、不涉及范围与关联文档；步骤串行。
  - Plan 头部「关联上游」与缺陷/影响分析如实引用所选 `upstream_files` 路径及其只读约束（未选择时为「无 / 未选择」）；所选上游文件未被修改或回写链接，也未编造路径。
  - 单一代码技术栈（`docs` 同步除外）；步骤文件路径与命令真实；前端命令在应用根目录；无工程时明确「无法验证」。
  - 变更记录使用强制模板，含 §2-§5、§7、§8、§9 与不涉及范围；§10/§11 未伪造；状态为「待评审」。
  - `risks` 中不存在需要升级的未决风险；若存在，停止并建议 Full。
  - 不合格时把缺口反馈给 `plan-agent` 修订，最多 2 次；仍不合格则停止。

### 1.3 State 与链接

1. `state-agent`：`action: create`、`mode: lightweight`、`stage: plan`、`status: in_progress`、`approval_required: false`、`document: <plan 路径>`、`source_docs: <所选上游文件路径列表；未选择时为 []>`、`depends_on: []`、`change_record: ...`。
2. 用 Edit 在变更记录 §12 关联信息追加「工作流 State：`.claude/workflow/state/<change-id>/`」与「流程备注：用户请求授权（轻量流程）；测试用例确认前不编码」。变更记录状态保持「待评审」，不得伪造审批；将 Plan 文档状态改为「已就绪」。
3. 所选上游文件仅作只读引用：不在所选文档中回写链接、不修改其内容或状态、不因引用而创建上游阶段 State 或审批；变更记录 §12 只记录本次 Lite Plan/State 引用。
4. 向用户简要展示诊断、修复策略、步骤与验证方式，无需审批；继续测试用例阶段。

---

## 阶段 2：测试用例（唯一 HITL）

### 2.1 调用 `test-case-design-agent`

传入仓库根、`mode: lightweight`、change_id、缺陷与 Plan 路径、既有需求/设计/test-plan、变更记录、Plan State 与 test-cases State 路径、阶段 Skill 与栈 reference 路径。要求：

- 按 `.claude/workflow/templates/test-cases.md` 写入变更级测试用例文档，并按 schema 写入 `<NNNN-slug>.test-manifest.json`；
- 追踪矩阵覆盖 Plan 步骤与验收标准；行为验收只能由 Unit Test 或 Integration Test 覆盖，`docs` 步骤至少一个 `TC-SA-*`，可构建步骤映射 `TC-BV-*`；四类无法覆盖的必需验收返回 `needs_input`；
- 仅使用四类测试与编号：Unit Test（`TC-U-*`）、Integration Test（`TC-I-*`）、Static Analysis（`TC-SA-*`）、Build Verification（`TC-BV-*`）；复现用例必须预期先失败，覆盖负向、边界、回归与文档一致性（以覆盖意图标签 `functional / negative / boundary / regression / consistency` 表达）；不存在手工用例、`UNVERIFIED` 结论或四类之外的测试；
- 测试实现映射：Plan 步骤 → TC → 覆盖类型/执行载体（cases 写测试根/测试文件/夹具；checks 不写文件）→ red/green/final profile → adapter/artifact → 受影响回归（映射四类 + `regression` 意图）→ runner 计算指纹的测试文件范围（checks-only 可为空）；与 Plan 产品文件所有权分离；
- 预期初始结果（case：`fail | pass`；check：`fail | pass | not_applicable`；基础设施 `BLOCKED`）与预期红测模式；Integration check 写明 `preconditions`；
- 不执行命令、不修改 Plan、不新增测试框架；不伪造 `test_cases_sha256`/`manifest_sha256`。

### 2.2 Manifest freeze / lint / hash

在仓库根依次执行 `manifest.py freeze`、`lint`、`hash`（路径与参数见 `.claude/workflow/tools/test-evidence/README.md`）；将规范 `manifest_sha256` 写入 `test-cases.state.md` 审批记录。lint 失败回传设计代理修订；任何文档/manifest 实质变化后重新 freeze/lint/hash，旧批准失效。

### 2.3 处理返回值与校验

- `needs_input`（Plan 缺口、用例不可执行、验收不可测、测试根无法与产品文件分离、四类无法覆盖必需验收）：停止并回退 `plan-agent` 修订；若修订改变文件、命令或验收映射，重新校验后重新设计测试用例；若需要新功能、新测试框架/工程等风险条件，硬停止并建议 Full。
- 校验测试用例文档与 manifest：追踪完整、用例 ID 前缀与四类一致（`TC-U-*` / `TC-I-*` / `TC-SA-*` / `TC-BV-*`）且覆盖意图标签齐全、每个 Plan 步骤至少一个四类之一的 TC、行为验收仅由 Unit/Integration 覆盖、`docs` 步骤有 `TC-SA-*`、测试实现映射完整（cases 测试文件与产品文件不重叠，checks 标明无文件与 `preconditions`）、profile/adapter/artifact/预期与 manifest 一致且无四类之外或手工项、无新增测试框架、无伪造执行结果或哈希。
- 若测试用例、映射或 manifest 与 Plan 冲突，回退 `plan-agent` 或本设计代理；不得让产品实现代理自行调整。
- 不合格时反馈 `test-case-design-agent` 修订，最多 2 次。

### 2.4 建立链接

用 Edit 更新 Plan 的关联文档链接与变更记录 §9，指向测试用例文档与 manifest；不得改动 Plan 步骤、命令或验收映射（否则测试用例需重新设计）。更新变更记录 §12 State 引用。

### 2.5 State 与测试用例门禁

1. `state-agent`：`action: create`、`stage: test-cases`、`status: waiting_approval`、`approval_required: true`、`document: <test-cases 路径>`、`source_docs: [<Plan 路径>, <manifest 路径>]`、`change_record: ...`；审批记录写入 `manifest_sha256`。
2. 展示 `approval_summary`（诊断结论、修复范围、用例数、四类覆盖、测试实现映射、manifest/profile、测试根/文件范围、adapter/artifact、阻塞缺口与限制），`AskUserQuestion`：
   - 「批准测试用例，进入编码（推荐）」
   - 「需要修改」
   - 「转完整流程」
   - 「暂停」
3. 批准：`state-agent record-approval` 并记录 `manifest_sha256`；用 Edit 把测试用例文档状态改为「已批准」、变更记录「当前状态」改为「进行中」，并在 §12 追加「流程备注：用户确认测试用例，授权轻量流程执行」；进入编码。
4. 修改：回传 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate；若 Plan 实质变化，先回退 `plan-agent`，重新设计/确认测试用例。
5. 转完整流程或暂停：按 2.6 / 2.7 处理。

### 2.6 转完整流程

1. 用 Edit 把 Lite 变更记录「当前状态」改为「已拒绝」，在 §12 注明「已升级为完整流程」。
2. 调用 `state-agent action: cancel` 取消 `plan`、`test-cases` 中所有未完成 State，原因「升级为完整流程」。
3. 停止本流程，向用户报告 Plan、测试用例、已拒绝的变更记录与 State 路径。
4. 用户以**新变更编号**调用 `coding-workflow-full`，并提供原 Plan/测试用例/变更记录作为引用；完整流程从 `requirements-workflow` 需求阶段开始，创建新的变更记录，不复用旧记录。升级后必须经过 Gate 2 功能拆分，不得跳过。

### 2.7 暂停

保留 `waiting_approval`，报告当前文档、State 与待决问题，结束本次执行；不得开始编码。

---

## 阶段 3：编码

### 3.1 调度

仅在测试用例门禁批准后开始编码；校验 `test-cases.state.md` 有有效批准。用 Edit 将 Plan 文档状态改为「实施中」。

- Lite 只允许一个代码技术栈；全部步骤串行，每步执行「测试实现→red runner→产品实现→green runner+reducer」。
- 证据目录 `.claude/workflow/evidence/<change-id>/` 由 runner 运行时创建；不得预建或手写 result/summary。
- 调度每个步骤前，用 Edit 将该步骤在「步骤总览」中的状态改为 `in_progress`。
- 产品技术栈映射：`dotnet` → `dotnet-agent`，`vue` → `vue-agent`，`python` → `python-agent`。
- 测试步骤固定：红测调用 `test-case-impl-agent`，绿测调用 `test-case-execution-agent`，不按产品栈替换。
- 可选 `docs` 步骤由本 Skill 执行，仅做与本次修复一致的文档同步；测试实现代理通过 runner 运行本步骤的 `TC-SA-*` red 基线（不写文件），执行代理独立检查语义未被改变。

#### 3.1.1 测试实现与红测

```text
subagent_type: test-case-impl-agent
仓库根：/Users/pang/cc_project/nexus
模式：lightweight
change_id：<CHANGE-ID>
步骤 ID：<S-N>
Plan 文档 / 已批准测试用例文档：<路径>
Manifest / 唯一 HITL 批准哈希：<路径与哈希>
证据目录：.claude/workflow/evidence/<change-id>/
栈 / 应用或工程根：<...>
测试实现映射：<测试根、测试文件、夹具、覆盖 TC、red profile、adapter/artifact、预期>
产品文件禁止清单：<复制>
Plan State / test-cases State：<路径（只读）>
要求：只写授权测试根；只通过 runner 执行本步骤 red profile，再用 reducer 生成 summary；不得直接运行测试命令或自报 PASS；返回 summary 路径/SHA-256、run_id、result_sha256、red_ok、red_results、product_files_modified（必须为空）。
```

#### 3.1.2 产品实现

```text
subagent_type：<dotnet-agent | vue-agent | python-agent>
仓库根：/Users/pang/cc_project/nexus
模式：lightweight
change_id：<CHANGE-ID>
步骤 ID：<S-N>
Plan 文档 / 已批准测试用例文档：<路径>
应用/工程根：<...>
产品文件所有权 / 禁止修改：<复制 Plan；明确禁止修改测试、夹具、快照、测试配置、manifest、证据>
Red summary：<summary 路径、SHA-256、本步骤 red_verdict、run_id/result_sha256>
Plan State / test-cases State：<路径（只读）>
要求：最小修复、只写产品文件、不得扩大范围、不得修改测试/manifest 或执行 runner 作为证据；返回统一交接摘要。
```

#### 3.1.3 绿测

```text
subagent_type: test-case-execution-agent
仓库根：/Users/pang/cc_project/nexus
模式：lightweight
change_id：<CHANGE-ID>
phase: green
步骤 ID：<S-N>
Plan 文档 / 已批准测试用例文档：<路径>
Manifest / 唯一 HITL 批准哈希：<路径与哈希>
证据目录：.claude/workflow/evidence/<change-id>/
本步骤 green profile：<复制 manifest>
产品文件清单：<来自 Plan 与产品实现报告>
Red summary：<路径、SHA-256、本步骤 `RED_OK`>
Plan State / test-cases State：<路径（只读）>
要求：范围审计；只通过 runner 执行 green profile，再用 reducer 生成 summary；不得直接运行测试命令；返回 green_ok、summary/result 哈希、指纹核对与失败归属。
```

### 3.2 处理结果

- red summary 本步骤 `red_verdict: RED_OK`：调用 `state-agent record-implementation`（`evidence_phase: red`）写入 summary/result 哈希；步骤保持 `in_progress`，进入产品实现。
- red 非 `RED_OK`：测试代码/夹具缺陷回 `test-case-impl-agent` 修复并重跑 red profile；用例/profile/adapter/命令/预期/测试根错误或红测意外通过、回归意外失败 → 用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档改回「待批准」，回退 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate；不得进入产品实现。
- 产品实现 `success`：进入 green。`needs_input`/`blocked`：回退 `plan-agent` 或按归属修复；停止时 `record-implementation`（保留 `evidence_phase: red`，附失败）标记 blocked。
- green summary 步骤 `GREEN_OK`：调用 `state-agent record-implementation`（`evidence_phase: complete`），用 Edit 将 Plan 步骤状态改为 `done`，继续下一步；`TEST-EVIDENCE` 由 state-agent 用工具更新。
- green 失败：产品行为 → 产品代理；测试代码/夹具 → `test-case-impl-agent`；用例/profile/adapter/命令/预期 → 用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档改回「待批准」，回 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate；reducer 指纹不一致 → 阻止通过并回 `test-case-impl-agent` 重新红测；Plan 缺口 → `plan-agent`；基础设施/adapter → `BLOCKED`。
- 单步骤测试实现/产品修复/green 重试合计最多 3 次；仍失败则 `record-implementation` 标记 blocked，用 Edit 将该步骤状态改为 `blocked`，停止并向用户报告（不新增审批门禁）。
- Plan 文档中的步骤状态只由本 Skill 同步：开始置 `in_progress`，green summary 通过置 `done`，阻塞置 `blocked`；实现代理不得修改 Plan 文档。
- 全部步骤完成且每步 `RED_OK`/`GREEN_OK` 证据与 summary 哈希齐备后，索引 `next_stage` 为 `verification`。

---

## 阶段 4：独立最终验证

### 4.1 调用 `test-case-execution-agent`

```text
subagent_type: test-case-execution-agent
仓库根：/Users/pang/cc_project/nexus
模式：lightweight
change_id：<CHANGE-ID>
phase: final
Plan 文档 / 已批准测试用例文档：<路径>
Manifest / 唯一 HITL 批准哈希：<路径与哈希>
证据目录：.claude/workflow/evidence/<change-id>/
全部 final profile（四类 required）/ test-plan 回归：<复制 manifest>
最近绿测 summary：<路径、SHA-256>
产品文件清单：<全部已完成步骤>
Plan State / test-cases State：<路径（只读）>
要求：只通过 runner 独立执行全部 final profile，并用 reducer 生成 summary；不受分步报告影响；按 FINAL_PASS/FAIL/BLOCKED/INCOMPLETE 输出裁决、summary/`final_result_sha256` 与验收矩阵。
```

### 4.2 裁决处理

- **FINAL_PASS**：调用 `state-agent record-test` 回填 summary 哈希与证据，索引进入 `closure`。
- **FAIL / INCOMPLETE**：按归属回派：产品行为 → 产品代理；测试代码/夹具 → `test-case-impl-agent`（重新跑 red 并再次 green）；用例/profile/adapter/命令/预期 → 用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档改回「待批准」，回 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate；Plan 缺口 → `plan-agent`。修复后重新 `record-implementation` 与 final，整体最多 3 轮；仍失败则 `record-test` 标记 blocked，停止并报告（用户可自行决定继续或转 Full）。
- **BLOCKED**：不得判通过。若 `test-cases` 已批准且状态允许，先调用 `state-agent record-test` 记录 BLOCKED 证据。
  - 用例缺陷/未批准：再（在记录可行时）用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档状态改回「待批准」，回退 `test-case-design-agent`，重新 freeze/lint/hash 并重新 Gate。
  - 缺少工程/命令/adapter/profile：以 `record-test` 的 blocked 记录停止并报告；不得自行新增框架或 adapter。
- summary 缺失或 `latest_attempt_complete: false` → `BLOCKED`；final/green 指纹或时间不一致由 reducer 判 `FAIL`，回退测试实现代理重新红测，不得忽略。
- 不得修改测试用例、manifest、result/summary 或测试代码来绕过失败；每次裁决都通过 `state-agent record-test` 回填 `test-cases.state.md`。

---

## 阶段 5：收尾

1. 确认所有 Plan 步骤完成且每步有 `RED_OK` 与 `GREEN_OK` summary 证据、测试用例 final summary 为 `FINAL_PASS` 且 `latest_attempt_complete: true`、`progress.unverified == 0`、`progress.blocked == 0`、无范围外改动。
2. 用 Edit 把 Plan 与测试用例文档状态改为「已完成」；更新受影响的当前有效文档（仅限与修复一致的同步，不得改变语义）。
3. 回填变更记录：
   - §10 最终实施结果：实际修复、文件、验证结果（manifest 哈希、summary 路径/SHA-256、`final_result_sha256`）、与计划差异、遗留问题。
   - §11 文档更新记录（如有）。
   - 当前状态改为「已完成」。
   - 未执行或不可执行的验证必须写明；强制验证未通过不得标完成。
4. `state-agent`：
   - `action: record-test`（最终 summary 路径/SHA-256 与 result 哈希，如尚未记录）。
   - `action: finalize`（校验 Lite 两个 State 的完成条件、`FINAL_PASS` 与 TEST-EVIDENCE 受保护块，并置 done）。
5. `finalize` 不通过时补齐缺失条件或如实报告，不得宣称「所有 state 完成」；不得为通过 finalize 重新生成或手改 TEST-EVIDENCE 块。
6. 输出报告：change_id、Plan/测试用例/manifest/变更记录路径、改动文件、profile 与 run_id、summary 哈希、偏差、遗留风险、State 汇总。

## 状态与恢复

- Lite State：`plan` → `test-cases`；编码/验证证据分别记录在 `plan.state.md` 与 `test-cases.state.md`，不额外创建执行 State。
- 新会话恢复：调用 `state-agent action: scan`。
  - `next_stage: plan`：先读取 `plan.state.md` 的 `source_docs` 作为已选 `upstream_files`（只读；为空或未记录视为未选择）。Plan 文档存在且已校验时，直接进入测试用例阶段；否则带着该 `upstream_files` 重跑 `plan-agent` 补齐诊断与 Plan（不重新询问上游文件选择，除非用户要求更改），再创建/更新 plan State 后继续。Lite 的 Plan 无门禁。
  - `waiting_approval`：只可能是 `test-cases`，重新展示测试用例门禁并决策。
  - `next_stage: test-cases` 且非 `waiting_approval`：校验/补齐测试用例文档后重新展示唯一门禁，不得跳过。
  - `next_stage: coding`：确认测试用例已批准，按 Plan 串行处理未完成步骤。已有 red 证据（summary 的 `RED_OK` 与 result 哈希）的步骤，先让执行代理用 reducer 核对 red/green 指纹与时间；一致且未改动测试则进入产品实现；无 red 证据或指纹不一致则重新调用 `test-case-impl-agent` 红测；产品已实现但无 `GREEN_OK` 证据的步骤补做绿测。
  - `next_stage: verification`：调用 `test-case-execution-agent(phase: final)`，通过 runner 重新执行全部 final profile 并由 reducer 生成 summary；不得口头重跑或沿用旧 PASS。
  - `next_stage: closure`：执行收尾与 finalize，核对每步 `RED_OK`/`GREEN_OK`、测试用例 `FINAL_PASS`、summary 哈希与 TEST-EVIDENCE 块。
  - `overall_status: blocked` 或阶段状态为 `blocked`：先处理阻塞；越界风险直接转 Full。
- 状态枚举：`pending | in_progress | waiting_approval | blocked | done | cancelled`。

## 升级到完整流程

轻量流程**不自行执行完整流程**。触发升级时：

1. 用 Edit 把轻量变更记录「当前状态」改为「已拒绝」，在 §12 注明「已升级为完整流程」。
2. 用 `state-agent action: cancel` 取消 `plan`、`test-cases` 中所有未完成的 Lite State，并记录原因。
3. 停止本流程，报告 Plan、测试用例（如有）、已拒绝的变更记录与 State 路径。
4. 用户在新一轮以**新变更编号**调用 `coding-workflow-full`；原文档可被引用，但完整流程从 `requirements-workflow` 需求阶段开始并创建新的变更记录，不在旧记录上继续，避免两种流程混用；升级后必须经过 Gate 2 功能拆分。

## 禁止事项

- 用轻量流程承载新功能、跨模块/跨应用、架构/契约/迁移、语义变化或范围不清的变更。
- 创建 Spec 文档/State、功能拆分文档/feature State、计划阶段风险审批或在 Lite 中「接受风险继续」。
- 未获批测试用例/manifest 就编码；产品实现代理修改 Plan、测试用例文档、manifest、测试代码、夹具、快照或测试配置。
- 绕过 runner 直接执行测试/构建并据此裁决，或跳过 red/green summary 直接标记步骤 `done`；把 red 基线/检查型 profile 当作最终验证。
- 在轻量流程内自行转完整流程、伪造审批或掩盖风险。
- 未询问用户即跳过/忽略显式给出的上游文件，或未校验所选上游文件存在、非空、可读；修改、回写所选上游文件；把所选上游文件当作已批准上游阶段替身或据此放宽 Lite 适用性硬检查；因选择上游文件调用上游工作流 Skill、创建上游 State 或 Gate 1～4。
- 夹带重构、依赖升级、格式化、其他模块/应用改动。
- 修改 `vendor/vben/`、引入未批准的测试框架/依赖/脚手架。
- 无证据宣称测试通过或 State 完成、伪造 `RED_OK`/`GREEN_OK`/`FINAL_PASS`、篡改 result/summary/artifact 或 TEST-EVIDENCE 受保护块；修改 State 文件本身（只能由 `state-agent` 操作）。
