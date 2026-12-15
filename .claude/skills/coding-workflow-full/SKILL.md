---
name: coding-workflow-full
description: Nexus 完整编码流程（Full Mode）编排 Skill：以引入子工作流的方式依次执行上游四个独立工作流 Skill（requirements-workflow 需求 HITL → feature-workflow 功能拆分 HITL → spec-workflow Spec HITL → design-workflow 架构/技术设计 HITL）→ Plan → 测试用例与 test-manifest（HITL）→ 每个 Plan 步骤串行执行测试实现/red runner → 产品实现 → green runner → final runner 与 reducer summary → 所有 State 完成。适用于新功能、模块/架构变更与跨模块改动，强制接入变更记录、模块边界与测试证据工具链。
disable-model-invocation: true
---

# 完整编码流程（Full Mode）

## 用途与适用性

用于 Nexus 的**新功能、模块设计变更、架构变更、跨模块/跨技术栈改动**，以及范围较大或不确定的需求。

- 小范围缺陷修复优先使用 `coding-workflow-lightweight`。
- 用户明确调用本 Skill 时按本流程执行；若预检判断更适合轻量流程，先说明理由并用 `AskUserQuestion` 让用户选择。
- 流程权威说明见 `docs/development/workflow.md`；Plan 契约见 `docs/development/plan-contract.md`；变更管理规则见 `docs/development/change-management.md` 与 `change-management` Skill。

## 编排原则（必须遵守）

1. **Skill 是唯一的编排者**：在主对话中按阶段调用子代理；上游阶段（需求、功能拆分、Spec、技术设计）**以引入子工作流的方式**通过 `Skill` 工具加载对应独立工作流 Skill 执行，子工作流完成其完整生命周期（Agent 调用、校验、关联、State、人工门禁）并返回统一交接摘要；本 Skill 只做全局编排与交接校验，不重复其内部步骤。子代理不能向用户提问、不能审批、不能再派生代理。
2. **人工审批只在主对话**：使用 `AskUserQuestion`。子代理只返回问题与审批摘要；不得替用户批准。
3. **State 由 `state-agent` 单独维护**：其他代理和本 Skill 不直接编辑 `.claude/workflow/state/`。State 是派生视图，事实来源是文档、审批与验证证据。
4. **变更记录强制**：实施前必须存在变更记录（由 `manage-agent` 按强制模板创建）；五道人工门禁未通过，不得进入下一阶段或编码。
5. **两个实施契约**：Plan 是产品实施契约，只约束产品文件与产品验收；已批准测试用例文档 + 同名 `test-manifest.json` 是测试实施契约，约束测试文件/夹具、red/green/final profile、adapter、预期结果与指纹。已批准的功能拆分文档是 Gate 2 的**上游拆分基线**，用于 `FR/AC → FS → Spec/设计/Plan/TC` 追踪，不是第三个实施契约。不设独立任务阶段，不创建独立任务文档。
6. **测试三代理分工**：`test-case-design-agent` 设计用例、测试实现映射与 manifest；`test-case-impl-agent` 独占编写测试/夹具并只通过 runner 执行每步 red profile；`test-case-execution-agent` 只通过 runner 执行 green/final。产品实现代理不写测试。runner 是测试执行唯一入口，reducer 是裁决唯一来源。
7. **上下文随调用传入**：子代理不继承对话上下文；每次调用必须给出仓库根、change_id、文档/State 路径、步骤范围与验收标准；编码/验证阶段还必须给出 manifest 路径、Gate 5 批准哈希、profile ID、证据目录、summary 路径与必要哈希。
8. **统一交接摘要**：每个子代理必须返回 `status / files_written / files_modified / questions / risks / evidence / next_actions`；额外字段按代理定义。缺字段时要求补充或视为失败。
9. **不伪造完成**：任何未执行的验证、未通过的测试、未实现的验收项都必须如实记录；没有证据不得置为 done。
10. **子工作流交接校验**：调用上游子工作流后必须校验交接摘要：`status == success`、`change_id` 一致、`document_status == 已批准`、`state_status` 已记录审批（非 `waiting_approval`）、`gate` 与预期门禁一致，并确认文档存在非空；不满足时按 §1.2～§4.2 停止或回退，不得静默进入下一阶段。子工作流的 `invocation_mode` 由 Full 固定传 `chained`、`caller: full`。

## 角色

| 代理 | 职责 | 阶段 |
| --- | --- | --- |
| `manage-agent` | 需求分析、模块/Feature 定位、变更记录草案、待确认问题 | requirements |
| `feature-agent` | 变更级功能拆分（`FS-*`、FR/AC 覆盖、模块/Feature 映射、边界风险） | feature |
| `spec-agent` | 变更级 Spec（行为、边界、验收语义） | spec |
| `tech-agent` | Feature/架构设计、API 契约、test-plan、ADR（如需要） | design |
| `plan-agent` | 产品实施契约（步骤、产品文件所有权、依赖、测试类型与预期（四类）、命令、验收） | plan |
| `test-case-design-agent` | 变更级测试用例、验收追踪、测试实现映射与 test-manifest（HITL） | test-cases |
| `test-case-impl-agent` | 测试代码/夹具唯一写入者；只通过 runner 执行每步 red profile | coding（red） |
| `test-case-execution-agent` | 通过 runner 执行步骤 green 与最终 final，消费 reducer summary | coding（green）/ verification |
| `dotnet-agent` / `vue-agent` / `python-agent` | 分技术栈产品实现，只写产品文件并做构建/typecheck 自检 | coding |
| `state-agent` | State 创建/更新/扫描/完成判定 | 全程 |

测试相关职责由三个代理承担：`test-case-design-agent` 只设计文档与 manifest；`test-case-impl-agent` 独占测试代码并触发 red runner；`test-case-execution-agent` 触发 green/final runner。测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类。runner 写结果快照，reducer 写确定性 summary；红测是实施侧证据，最终 PASS 只能来自 `FINAL_PASS`。

## 上游子工作流 Skill

上游四个阶段各自有独立工作流 Skill，可由用户直接调用（支持「承接上游」与「不承接上游」两种执行方式），也由本 Skill 以子工作流方式引入：

| 子工作流 Skill | 阶段 | Gate | 内部调用的 Agent | 产出与 State |
| --- | --- | --- | --- | --- |
| `requirements-workflow` | requirements | Gate 1 | `manage-agent` | 需求文档（架构为变更记录需求章节）+ 变更记录草案；`requirements.state.md` |
| `feature-workflow` | feature | Gate 2 | `feature-agent` | `<NNNN-slug>.features.md`；`feature.state.md` |
| `spec-workflow` | spec | Gate 3 | `spec-agent` | `<NNNN-slug>.spec.md`；`spec.state.md` |
| `design-workflow` | design | Gate 4 | `tech-agent` | `design.md` 或架构设计章节、`api-contract.yaml`、`test-plan.md`、ADR；`design.state.md` |

- 子工作流在子 Skill 内完成：模式/入口判定（Full 调用固定 `invocation_mode: chained`）、上游/上下文校验、覆盖确认、Agent 调用、文档校验、关联维护、`state-agent create`、`AskUserQuestion` 人工门禁、`record-approval`、文档/变更记录状态更新与交接摘要返回。
- Full 不复制子工作流内部步骤；只传入上下文、校验交接摘要，并负责跨阶段失效/回退链、下游阶段与 `finalize`。
- 子工作流失败、暂停或发现上游缺口时，Full 按各阶段交接处理规则停止、回退或重新调用上游子工作流，不得绕过门禁。

## 阶段总览

| 阶段 | 文档产出 | State | 人工审批 |
| --- | --- | --- | --- |
| 1. requirements | `requirements.md`（架构变更为变更记录需求章节）+ 变更记录草案 | `requirements.state.md` | Gate 1 |
| 2. feature | `changes/<NNNN-slug>.features.md` | `feature.state.md` | Gate 2 |
| 3. spec | `changes/<NNNN-slug>.spec.md` | `spec.state.md` | Gate 3 |
| 4. design | `design.md` 或架构设计章节、`api-contract.yaml`、`test-plan.md`、ADR | `design.state.md` | Gate 4 |
| 5. plan | `changes/<NNNN-slug>.plan.md` | `plan.state.md` | 无 |
| 6. test-cases | `changes/<NNNN-slug>.test-cases.md` + `.test-manifest.json` | `test-cases.state.md` | Gate 5 |
| 7. coding | 测试文件/夹具、产品代码、runner result 与 reducer summary | 步骤 red/green 证据记于 plan State | 无 |
| 8. test | final runner 结果与 `evidence-summary.json` | 证据回填 test-cases State | 失败时可能升级 |
| 9. closure | 变更记录 §10/§11 回填、State 全部 done | 全部 State | 无 |

State 目录：`.claude/workflow/state/<change-id>/`；模板：`.claude/workflow/templates/state-file.md`。Full 共 6 个 State；`coding / verification / closure` 是执行阶段，只出现在索引 `next_stage`，不创建 State 文件。

## 开始前预检

1. 读取 `AGENTS.md`、`docs/development/workflow.md`、`docs/development/change-management.md` 与相关模块/Feature 文档。
2. 扫描 `.claude/workflow/state/`：
   - 存在**未完成且属于同一变更**的 State：向用户报告当前阶段、状态与阻塞项，用 `AskUserQuestion` 选择「恢复 / 重新开始 / 取消」。
   - 存在其他未完成变更：仅提示，不自动干预。
   - 目录不存在则继续；首次阶段由 `state-agent` 创建。
3. 确认仓库根目录与当前工作目录；所有文档/State 使用仓库相对路径。
4. 判断变更层级（功能 / 模块设计 / 架构）。若需求过于模糊、范围明显不清或存在关键歧义，先用 `AskUserQuestion` 澄清；将变更层级与澄清结果随上下文传入 `requirements-workflow`，由子工作流交给 `manage-agent`，不直接调用上游代理。
5. 判断是否应改走轻量流程；如是，说明理由并让用户选择。
6. **从轻量流程升级**：若用户提供原 Plan 与已拒绝的轻量变更记录，在调用子工作流 `requirements-workflow` 时传入「升级信息」，由子工作流交给 `manage-agent` 创建**新的变更编号与记录**，并在 §12 引用原 Plan/记录；不得续写或复用轻量变更记录。若存在未取消的轻量 State，先调用 `state-agent action: cancel` 并记录原因。

## 门禁与审批规则

**五道门禁**：

1. **Gate 1（需求）**：需求文档与变更记录草案产出后，必须人工批准。
2. **Gate 2（功能拆分）**：变更级功能拆分文档（`<NNNN-slug>.features.md`）产出后，必须人工批准；确认 `FS-*` 切片、FR/AC 覆盖、模块/Feature 映射、边界风险与不涉及范围。
3. **Gate 3（Spec）**：变更级 Spec 产出后，必须人工批准。
4. **Gate 4（技术设计）**：设计、API 契约、test-plan、ADR 产出后，必须人工批准。
5. **Gate 5（测试用例）**：测试用例文档、测试实现映射与 test-manifest 产出并通过 freeze/lint 后、编码开始前，必须人工批准；同时批准测试根/测试文件/夹具、red/green/final profile、adapter、artifact、预期结果与规范 `manifest_sha256`。

Full 的 Plan 无人工门禁；测试实现、红测、绿测与最终验证不新增人工门禁。

- 审批结果通过 `state-agent` 的 `record-approval` 写入 State「审批记录」区；批准后由本 Skill 用 Edit 同步变更记录状态（Gate 1 后「已批准」，Gate 4 后「进行中」；Gate 2/3/5 保持当前状态）。
- 审批选项固定包含「批准并继续 / 需要修改 / 暂停」；修改后重新产出并再次审批。
- 用户暂停时停止流程并报告，不得继续编码。
- 任何阶段发现需要扩大已批准范围、修改模块边界或已批准 ADR、引入新依赖/测试框架/工程脚手架，必须暂停，更新文档并按上游顺序重新审批。

**退回与重审批**：

- 需求实质变化：重新走 Gate 1；功能拆分、Spec、设计、测试用例旧批准全部失效，Plan 需重做。
- 功能拆分实质变化：重新走 Gate 2；Spec、设计、测试用例旧批准失效，Plan 需重做。
- Spec 实质变化：重新走 Gate 3；设计、测试用例旧批准失效，Plan 需重做。
- 技术设计实质变化：重新走 Gate 4；Plan 需重做，测试用例旧批准失效。
- Plan 的文件、命令或验收映射发生实质变化：测试用例、测试实现映射与 manifest 的审批失效，必须修订/复核、重新 freeze/lint/hash 并重新走 Gate 5。
- 测试用例的覆盖、profile、adapter、命令、预期结果、测试根或测试文件范围发生实质变化：必须重新设计、重新 freeze/lint/hash 并重新 Gate 5，不得在编码中静默修改文档或 manifest。
- 产品实现代理不得接收或修改测试文件；测试文件变化只能由 `test-case-impl-agent` 在授权测试根内完成并重新红测。
- 失效的 State 由 `state-agent create` 置回 `waiting_approval`，对应文档状态改回「待批准 / 草稿」；既有审批记录保留为历史，但不得据此跳过新一轮批准。
- Plan 重做时保持 `plan` State 为 `in_progress`（Plan 无审批，不置 `waiting_approval`），在 `create` 备注中注明上游变化并重跑 `plan-agent`；完成判定以当前 Plan 步骤为准，旧步骤进度仅作历史。
- 实现或验证发现范围/设计变化：停止，按上述顺序回退，不得静默按旧批准继续。

---

## 阶段 1：需求（requirements）

由独立工作流 Skill `requirements-workflow` 执行完整的「调用 `manage-agent` → 校验 → 关联 → State → Gate 1 → 审批记录」流程；Full 只传入上下文并校验交接摘要。

### 1.1 引入子工作流

使用 `Skill` 工具加载 `requirements-workflow`，传入：

```text
invocation_mode: chained
caller: full
仓库根：/Users/pang/cc_project/nexus
用户需求原文："""<完整原文>"""
关联模块/Feature 线索：<已知线索，或「未知，请定位」>
建议变更编号：<如无则「请扫描后分配」>
已有 State：<无 / 路径>
人工澄清意见：<如有>
升级信息：<无 / 原 Plan 与已拒绝的轻量变更记录路径；新建变更编号并引用，不复用>
```

### 1.2 交接校验与缺口处理

- 校验交接摘要：`status == success`；`caller == full`、`invocation_mode == chained`、`stage == requirements`、`gate == Gate 1`；`document_status == 已批准`；`state_status` 已有有效审批（非 `waiting_approval`）；`change_id`、`document_path`、`state_path` 存在且文档与变更记录非空；需求文档与变更记录满足 §1 原产出要求（由子工作流校验，Full 只复核摘要与文件存在）。
- `status == waiting_approval`（用户暂停）：报告文档与 State 路径，结束本次 Full。
- `needs_input`：按 `questions` 用 `AskUserQuestion` 澄清（一次最多 4 个关键问题），把回答作为「人工澄清意见」重新调用 `requirements-workflow`；若为覆盖确认，子工作流已在主对话内完成确认，Full 不重复询问。
- `blocked` / `failed`：向用户报告阻塞原因，停止，不进入阶段 2。
- 若返回 `overwritten: true` / `stale_downstream`：按「退回与重审批」处理失效链（重置受影响下游 State 并让对应文档回「待批准」/重做 Plan），再进入阶段 2。
- 记录子工作流返回的 `change_id`、需求文档路径、变更记录路径与 State 路径，作为后续阶段输入。

---

## 阶段 2：功能拆分（feature）

由独立工作流 Skill `feature-workflow` 执行完整生命周期（入口/上游校验 → 覆盖检查 → `feature-agent` → 校验 → 关联 → State → Gate 2 → 审批记录）；Full 传入上下文并校验交接摘要。

### 2.1 引入子工作流

使用 `Skill` 工具加载 `feature-workflow`，传入：

```text
invocation_mode: chained
caller: full
仓库根：/Users/pang/cc_project/nexus
change_id：<CHANGE-ID>
变更层级：<功能 / 模块设计 / 架构>
module/feature：<...>
上游文档：<已批准需求路径 / 架构变更记录及需求章节>
变更记录：<路径>
State：<feature state 路径（如已存在）>
人工审批/修改意见：<如有>
```

### 2.2 交接校验与缺口处理

- 校验交接摘要：`status == success`；`caller == full`、`invocation_mode == chained`、`stage == feature`、`gate == Gate 2`；`change_id` 与当前变更一致；`document_path` 为 `<NNNN-slug>.features.md` 且存在非空；`document_status == 已批准`；`state_status` 已有有效审批；摘要包含 `feature_slices`、`coverage`、`module_mapping`、`boundary_risks`。
- `status == waiting_approval`：用户暂停，报告并结束本次 Full。
- `needs_input`：
  - 若缺口属于需求范围或验收语义：由 Full 以 `invocation_mode: chained`、`caller: full` 重新调用 `requirements-workflow`（带修改意见），校验 Gate 1 交接后按失效链重置受影响下游，再重新调用 `feature-workflow`；不得直接调用 `manage-agent` 绕过 Gate 1。
  - 其他澄清问题：用 `AskUserQuestion` 澄清后重新调用 `feature-workflow`。
- `blocked` / `failed`：报告并停止；目标目录缺失等上游问题按规则回退，不自行创建目录。
- 若 `boundary_risks` 含需人工裁决的新模块/新契约/跨模块依赖，子工作流已在 Gate 2 展示；Full 确认摘要中已记录用户决策后再继续。
- 返回 `overwritten: true` / `stale_downstream` 时按失效链处理受影响下游。
- 记录 `document_path`、`state_path` 作为下一阶段输入。

---

## 阶段 3：Spec（spec）

由独立工作流 Skill `spec-workflow` 执行完整生命周期（上游选择/校验 → 覆盖检查 → `spec-agent` → 校验 → 关联 → State → Gate 3 → 审批记录）；Full 传入上下文并校验交接摘要。

### 3.1 引入子工作流

使用 `Skill` 工具加载 `spec-workflow`，传入：

```text
invocation_mode: chained
caller: full
仓库根：/Users/pang/cc_project/nexus
change_id：<CHANGE-ID>
变更层级：<功能 / 模块设计 / 架构>
module/feature：<...>
上游文档：<已批准功能拆分路径（沿关联链读取需求）>
变更记录：<路径>
State：<spec state 路径（如已存在）>
人工审批/修改意见：<如有>
```

### 3.2 交接校验与缺口处理

- 校验交接摘要：`status == success`；`caller == full`、`invocation_mode == chained`、`stage == spec`、`gate == Gate 3`；`change_id` 一致；`document_path` 为 `<NNNN-slug>.spec.md` 且存在非空；`document_status == 已批准`；`state_status` 已有有效审批；摘要包含 `acceptance_criteria`、`feature_coverage`。
- `status == waiting_approval`：用户暂停，报告并结束本次 Full。
- `needs_input`：
  - 需求缺口：Full 重新调用 `requirements-workflow`（`chained`，带修改意见）重走 Gate 1，按失效链重置下游后重新调用 `feature-workflow` 与 `spec-workflow`。
  - 功能拆分缺口（遗漏 `FS-*`、切片边界错误）：Full 重新调用 `feature-workflow`（`chained`，带修改意见）重走 Gate 2，按失效链重置下游后重新调用 `spec-workflow`。
  - 其他澄清问题：`AskUserQuestion` 澄清后重新调用 `spec-workflow`。
  不得直接调用上游 Agent 绕过对应子工作流与 Gate。
- `blocked` / `failed`：报告并停止。
- 返回 `overwritten: true` / `stale_downstream` 时按失效链处理受影响下游。
- 记录 `document_path`、`state_path` 作为下一阶段输入。

---

## 阶段 4：技术设计（design）

由独立工作流 Skill `design-workflow` 执行完整生命周期（上游选择/校验 → 覆盖检查 → `tech-agent` → 校验 → 关联 → State → Gate 4 → 审批记录）；Full 传入上下文并校验交接摘要。

### 4.1 引入子工作流

使用 `Skill` 工具加载 `design-workflow`，传入：

```text
invocation_mode: chained
caller: full
仓库根：/Users/pang/cc_project/nexus
change_id：<CHANGE-ID>
变更层级：<功能 / 模块设计 / 架构>
module/feature：<...>
上游文档：<已批准 Spec 路径（沿关联链读取功能拆分与需求）>
变更记录：<路径>
State：<design state 路径（如已存在）>
上游审批摘要：<Gate 1 / Gate 2 / Gate 3>
人工审批/修改意见：<如有>
```

### 4.2 交接校验与缺口处理

- 校验交接摘要：`status == success`；`caller == full`、`invocation_mode == chained`、`stage == design`、`gate == Gate 4`；`change_id` 一致；`document_path`（及 `document_paths`）存在非空；`document_status == 已批准`（架构变更以变更记录状态为准）；`state_status` 已有有效审批；摘要包含设计/契约/test-plan/ADR 路径与 `questions`/`risks`。
- `status == waiting_approval`：用户暂停，报告并结束本次 Full。
- `needs_input`：
  - 需求/功能拆分/Spec 缺口：Full 按缺口回退对应上游子工作流（`requirements-workflow` / `feature-workflow` / `spec-workflow`，`chained`，带修改意见）重走对应 Gate，按失效链重置下游后重新调用 `design-workflow`；不得直接调用上游 Agent 绕过门禁。
  - 其他澄清问题：`AskUserQuestion` 澄清后重新调用 `design-workflow`。
- `blocked` / `failed`：报告并停止。
- 若设计发现需人工裁决的模块边界/ADR 冲突，子工作流已在 Gate 4 前向用户披露；Full 确认摘要记录决策后再继续。
- 返回 `overwritten: true` / `stale_downstream`（如已存在 Plan/测试用例）时按失效链处理受影响下游（Plan 重做、测试用例旧批准失效并重走 Gate 5）。
- 记录 `document_path`、`document_paths`、`state_path` 作为下一阶段输入。

---

## 阶段 5：Plan（plan）

Full 的 Plan 无人工门禁。

### 5.1 调用 `plan-agent`

传入仓库根、`mode: full`、change_id、变更层级、已批准需求/功能拆分/Spec/设计、API 契约、test-plan、变更记录、State、审批摘要。要求按 `.claude/workflow/templates/plan.md` 与 `docs/development/plan-contract.md` 产出唯一**产品实施契约**：

- 步骤 ID、技术栈、**产品文件**所有权（不含测试文件/夹具/测试根）、禁止修改（含测试文件）、依赖、并行组（仅依赖信息）；
- 每步上游映射（`FR/AC/FS/AC-S/设计章节 → 步骤`）、测试类型与预期（四类：Unit Test / Integration Test / Static Analysis / Build Verification，覆盖 AC/FR/FS；行为验收仅 Unit/Integration，`docs` 步骤 Static Analysis，可构建步骤 Build Verification；TC ID 由后续测试用例文档分配）、验证命令/工作目录、验收标准、证据要求（含测试文件指纹或 N/A）、不涉及范围；
- 每个 `FS-*` 至少映射一个步骤或写明原因；功能拆分文档只作上游基线，不得复制或改写其 `FS-*` 定义；
- 执行顺序为全部步骤串行，回归范围、回滚、文档同步、明确不涉及范围。

### 5.2 处理缺口与校验

- `needs_input`（设计无法落地、验收不可测、命令缺失）：
  - 设计缺口：Full 以 `invocation_mode: chained`、`caller: full` 重新调用 `design-workflow`（带缺口与修改意见），按其完整流程重走 Gate 4 并校验交接摘要，之后重新调用 `plan-agent`。不得直接调用 `tech-agent` 绕过 Gate 4。
  - 功能拆分缺口：重新调用 `feature-workflow` 重走 Gate 2，按失效链重置下游（含 Spec/设计 Gate 3/4 必要时重走）后重新生成 Plan。
  - 需求/Spec 缺口：按对应上游子工作流回退重走 Gate 1/3 并按失效链重置下游。
- 校验 Plan：步骤有上游映射（含 `FS-*`）；每个 `FS-*` 有步骤覆盖或明确原因；每步可独立验证；产品文件所有权与测试实现映射可分离且不含测试文件；步骤串行；验证命令真实（前端在应用根目录，.NET/Python 无工程时写「无法验证」）；含不涉及范围；无独立任务阶段或任务文档引用。
- 不合格时反馈给 `plan-agent` 修订，最多 2 次。

### 5.3 创建 State

`state-agent`：`action: create`、`stage: plan`、`status: in_progress`、`approval_required: false`、`document: <plan 路径>`、`source_docs: [<需求路径>, <功能拆分路径>, <Spec 路径>, <设计路径>]`、`change_record: ...`。

用 Edit 更新变更记录 §8，链接实际 Plan 路径；§9 引用待创建的测试用例文档；§10/§11 保持未填写。将 Plan 文档状态改为「已就绪」。

向用户简要展示步骤清单、串行执行顺序与每步「测试实现→runner red→产品实现→runner green」循环，但不需要审批。

---

## 阶段 6：测试用例（test-cases）

### 6.1 调用 `test-case-design-agent`

传入仓库根、`mode: full`、change_id、变更层级、已批准需求/功能拆分/Spec/设计、Plan、API 契约、test-plan、变更记录、State、阶段 Skill 与栈 reference 路径。要求：

- 按 `.claude/workflow/templates/test-cases.md` 写入变更级测试用例文档，并按 schema 写入 `<NNNN-slug>.test-manifest.json`；
- 验收追踪矩阵覆盖 FR/AC/FS/设计/Plan 步骤，每个 `FS-*` 至少由四类之一的 TC 覆盖；行为验收只能由 Unit Test 或 Integration Test 覆盖；四类无法覆盖的必需验收/`FS-*`/步骤返回 `needs_input`；
- 仅使用四类测试与编号：Unit Test（`TC-U-*`）、Integration Test（`TC-I-*`）、Static Analysis（`TC-SA-*`）、Build Verification（`TC-BV-*`）；正向、负向、边界、回归、一致性仅作为覆盖意图标签（`functional / negative / boundary / regression / consistency`）；预期初始结果（case：`fail | pass`；check：`fail | pass | not_applicable`；基础设施 `BLOCKED`）与预期红测模式；不存在手工用例、`UNVERIFIED` 结论或四类之外的测试；
- **测试实现映射**：Plan 步骤 → TC → 覆盖类型/执行载体（cases 写测试根/测试文件/夹具；checks 不写文件）→ red/green/final profile → adapter/artifact → 受影响回归（映射四类 + `regression` 意图）→ runner 指纹覆盖的测试文件（checks-only 可为空），且与 Plan 产品文件所有权分离；
- manifest 覆盖 cases/checks、run_profiles、fingerprints；case `kind ∈ {unit, integration}`、check `kind ∈ {integration, static_analysis, build_verification}`；同一 profile 必需项 `kind` 一致、`junit-xml` / `trx` 仅 cases、`exit-code` 恰好一个 check、每个 case 的 `test_file` 被 `fingerprints.include` 按路径模式覆盖（不要求测试文件已存在）；每个代码步骤有 red/green profile，final 覆盖全部 required；
- Integration check 写明 `preconditions`；不执行命令、不修改 Plan；不新增测试框架/依赖/脚手架；不伪造 `test_cases_sha256`/`manifest_sha256`。

### 6.2 Manifest freeze / lint / hash

在仓库根依次执行（命令见 `.claude/workflow/tools/test-evidence/README.md`）：

1. `manifest.py freeze --manifest <manifest> --repo-root .`：写入 `source.test_cases_sha256`。
2. `manifest.py lint --manifest <manifest> --repo-root .`：校验 schema 字段、四类 kind 枚举与 expected 约束、ID/selector、adapter 注册与类型耦合、路径/cwd、required 覆盖、profile 同质性、测试文件指纹覆盖（含 checks-only 空指纹）与文档哈希。失败时回传设计代理修订，不得跳过。
3. `manifest.py hash --manifest <manifest> --repo-root .`：得到规范 `manifest_sha256`，写入 `test-cases.state.md` 审批记录，作为 Gate 5 批准哈希。
4. 任一文档或 manifest 实质变化后必须重新 freeze/lint/hash，旧批准失效。

### 6.3 处理返回值与校验

- `needs_input`（Plan/设计缺口、用例不可执行、验收不可测、测试根无法与产品文件分离）：停止并把缺口按归属回退：Plan 缺口回 `plan-agent`；设计/Spec/功能拆分/需求缺口分别通过 `design-workflow` / `spec-workflow` / `feature-workflow` / `requirements-workflow` 子工作流（`chained`、`caller: full`）重走对应 Gate，并校验交接摘要；涉及上游实质变化时按失效链重置下游、重新审批，再重新调用 `test-case-design-agent`。不得直接调用上游 Agent 绕过门禁。
- 校验测试用例文档：追踪矩阵完整（含 `FS-*` 维度）；用例 ID 前缀与四类一致（`TC-U-*` / `TC-I-*` / `TC-SA-*` / `TC-BV-*`）且覆盖意图标签齐全；每个 Plan 步骤至少一个四类之一的 TC；行为验收仅由 Unit/Integration 覆盖（不得用 Static Analysis/Build Verification 替代）；`docs` 步骤有 `TC-SA-*`；每个 `FS-*` 有覆盖；测试实现映射完整（cases 有测试根/文件/夹具且不与产品文件重叠，checks 标明无文件、单一检查与 `preconditions`）；profile/adapter/artifact/预期与 manifest 一致且无四类之外或手工项；不新增测试框架；无伪造执行结果或哈希。
- 若测试用例、映射或 manifest 与 Plan 冲突，不得让实现代理自行调整；回退 `plan-agent` 或本设计代理。
- 不合格时反馈给 `test-case-design-agent` 修订，最多 2 次。

### 6.4 建立链接

用 Edit 更新 Plan 的关联文档链接与变更记录 §9，指向测试用例文档与 manifest；不得改动 Plan 步骤、命令或验收映射。更新变更记录 §12 State 引用。

### 6.5 State 与 Gate 5

1. `state-agent`：`action: create`、`stage: test-cases`、`status: waiting_approval`、`approval_required: true`、`document: <test-cases 路径>`、`source_docs: [<需求路径>, <功能拆分路径>, <Spec 路径>, <设计路径>, <Plan 路径>, <manifest 路径>]`、`change_record: ...`；在备注/审批记录中写入 `manifest_sha256`。
2. 展示 `approval_summary`（用例数、四类覆盖（含 `FS-*`）、测试实现映射、manifest profile、测试根/文件范围、adapter/artifact、阻塞缺口与测试基础设施限制），`AskUserQuestion`：「批准测试用例，进入编码（推荐）」/「需要修改」/「暂停流程」。
3. 批准：`state-agent record-approval`；记录 `manifest_sha256`；用 Edit 将测试用例文档状态改为「已批准」；`next_stage` 进入 `coding`。
4. 修改：回传 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate 5；若修改涉及 Plan 实质变化，先回退 `plan-agent`，Plan 稳定后重新设计/确认测试用例。
5. 暂停：保留 `waiting_approval` 并报告。

---

## 阶段 7：编码（coding）

### 7.1 调度规则

- 仅在 Gate 5 批准后开始编码；校验 `test-cases.state.md` 有有效批准。用 Edit 将 Plan 文档状态改为「实施中」。
- 本版本所有步骤**串行**，每个步骤固定执行：测试实现/red runner → 产品实现 → green runner + reducer。Plan 的并行组只作依赖信息，不用于调度。
- 证据目录为 `.claude/workflow/evidence/<change-id>/`；由 runner 在运行时创建。不得预建或手写 result/summary。
- 技术栈映射（产品实现）：`dotnet` → `dotnet-agent`，`vue` → `vue-agent`，`python` → `python-agent`；`docs` 由本 Skill 按 Plan 授权文档直接更新。
- 测试步骤不受技术栈映射影响：每步先调用 `test-case-impl-agent`；绿测调用 `test-case-execution-agent`。
- 调度每个步骤前，用 Edit 将该步骤在「步骤总览」中的状态改为 `in_progress`。

### 7.2 每步循环

#### 7.2.1 测试实现与红测

使用 Agent 工具（`subagent_type: test-case-impl-agent`），传入：

```text
仓库根：/Users/pang/cc_project/nexus
模式：full
change_id：<CHANGE-ID>
步骤 ID：<S-N>
Plan 文档：<plan 路径>
已批准测试用例文档：<test-cases 路径>
Manifest：<manifest 路径>
Gate 5 批准哈希：<manifest_sha256>
证据目录：.claude/workflow/evidence/<change-id>/
栈 / 应用或工程根：<...>
测试实现映射：<测试根、测试文件、夹具、覆盖 TC、red profile、adapter/artifact、预期>
产品文件禁止清单：<复制>
Plan State / test-cases State：<路径（只读）>
重试上限：3
要求：只写授权测试根内的测试/夹具；只通过 runner 执行本步骤 red profile，再用 reducer 生成 summary；不得直接运行测试命令或自报 PASS；返回 summary 路径/SHA-256、run_id、result_sha256、red_ok、red_results、product_files_modified（必须为空）。
```

- `success` 且 summary 步骤 `red_verdict: RED_OK`：调用 `state-agent record-implementation`，`evidence_phase: red`，传入 summary/result 哈希；步骤保持 `in_progress`。
- `RED_INVALID` / `BLOCKED` / `INCOMPLETE`：
  - 测试代码/夹具缺陷：在批准映射内回传 `test-case-impl-agent` 修复并重跑 red profile（最多 3 次）。
  - 用例/命令/预期结果/测试根/ profile 错误，或新行为意外通过、回归意外失败：停止，用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档状态改回「待批准」，回退 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate 5；不得进入产品实现。
  - 缺少工程/adapter/命令：`BLOCKED`，向用户报告；不得新增框架、adapter 或脚手架。
- `needs_input` / `blocked`：停止并报告，不进入产品实现。

#### 7.2.2 产品实现

使用 Agent 工具（`subagent_type` 对应技术栈代理），传入：

```text
仓库根：/Users/pang/cc_project/nexus
模式：full
change_id：<CHANGE-ID>
步骤 ID：<S-N>
Plan 文档：<plan 路径>
已批准测试用例文档：<test-cases 路径>
应用/工程根：<...>
目标与验收标准：<复制 Plan 对应内容>
产品文件所有权 / 禁止修改：<复制 Plan 内容；明确禁止修改测试、夹具、快照、测试配置、manifest、证据>
Red summary：<summary 路径、SHA-256、本步骤 red_verdict、run_id/result_sha256>
Plan State / test-cases State：<路径（只读）>
要求：只写产品文件；以 summary `RED_OK` 为前置条件；可运行构建/typecheck 自检；不得修改测试、manifest 或执行 runner 作为正式证据；返回统一交接摘要。
```

- 产品实现代理只写产品文件；若返回 `needs_input` / `blocked` / `failed`，按归属修 Plan/设计/实现；停止时调用 `record-implementation`（保留 `evidence_phase: red`，附失败原因）将步骤置 `blocked`。
- `docs` 步骤：由本 Skill 用 Edit 修改 Plan 授权文档，不修改历史变更记录或 ADR；产品实现代理不参与。
- 测试实现代理在 checks-only 步骤（Integration checks / Static Analysis / Build Verification，含 `docs` 步骤）不写测试文件，只通过已批准的 `exit-code` red profile 执行 typecheck / lint / 静态检查 / 构建 / 集成检查基线，不得称为 TDD 测试红测。

#### 7.2.3 绿测与完成

使用 Agent 工具（`subagent_type: test-case-execution-agent`），传入：

```text
仓库根：/Users/pang/cc_project/nexus
模式：full
change_id：<CHANGE-ID>
phase: green
步骤 ID：<S-N>
本步骤 TC ID / green profile：<复制 manifest>
Manifest / Gate 5 批准哈希：<路径与哈希>
证据目录：.claude/workflow/evidence/<change-id>/
Plan 文档 / 已批准测试用例文档：<路径>
产品文件清单：<来自 Plan 与产品实现报告>
Red summary：<路径、SHA-256、本步骤 `RED_OK`>
Plan State / test-cases State：<路径（只读）>
要求：范围审计；只通过 runner 执行本步骤 green profile，再用 reducer 生成 summary；不得直接运行测试命令；返回 green_ok、summary/result 哈希、指纹核对与失败归属。
```

- summary 步骤 `status: GREEN_OK`：调用 `state-agent record-implementation`，`evidence_phase: complete`，附 summary/result 哈希；随后用 Edit 将 Plan 步骤状态改为 `done`。State 的 `TEST-EVIDENCE` 由 state-agent 用 `state_evidence.py --write` 更新。
- summary 非 `GREEN_OK`：
  - 产品行为失败 → 回 `dotnet-agent` / `vue-agent` / `python-agent` 修复，重新绿测。
  - 测试代码/夹具/编译问题 → 回 `test-case-impl-agent` 修复并重新跑 red，再绿测。
  - 用例/profile/adapter/命令/预期/测试根错误 → 用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档状态改回「待批准」，回 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate 5。
  - 测试文件被产品实现改动（reducer 指纹不一致）→ 立即阻止通过，回 `test-case-impl-agent` 恢复并重新红测。
  - Plan 文件/命令/验收缺口 → 回 `plan-agent`；实质变化使测试用例批准失效。
  - 功能拆分缺口（遗漏 `FS-*`、切片边界错误）→ 以 `chained`、`caller: full` 调用 `feature-workflow` 重走 Gate 2，按失效链级联（必要时重走 Spec/设计子工作流与 Gate 3/4），再重新设计/审批测试用例。
  - 缺少工程/命令 → `BLOCKED`。
- 单步骤测试实现/产品修复/绿测重试合计最多 3 次；仍失败则 `record-implementation` 标记 `blocked`，用 Edit 将步骤状态改为 `blocked`，向用户报告。
- 不得通过删除、跳过、弱化测试或修改测试指纹来获得通过。

### 7.3 证据与状态

- 每个步骤必须同时存在 summary `RED_OK` checkpoint 与 `GREEN_OK` complete 证据；只有 `red` 不得置 `done`。
- Plan 文档中的步骤状态只由本 Skill 同步：开始置 `in_progress`，green summary 通过置 `done`，阻塞置 `blocked`；仅更新状态字段不属于 Plan 实质变化。实现代理不得修改 Plan 文档。
- 任何实现改动导致 Plan 的文件、命令或验收映射实质变化：测试用例与 manifest 审批失效，必须用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档状态改回「待批准」，回退测试用例阶段，重新 freeze/lint/hash 并重新 Gate 5。
- 全部步骤完成且每步 red/complete 证据与指纹齐备后，索引 `next_stage` 为 `verification`。

---

## 阶段 8：独立验证（test）

### 8.1 调用 `test-case-execution-agent`

传入仓库根、change_id、模式、`phase: final`、Plan、已批准测试用例文档、test-manifest 与 Gate 5 批准哈希、证据目录、需求/功能拆分/Spec/设计、test-plan、API 契约、全部 Plan 步骤、产品文件清单、最近绿测 summary、test-cases State 路径。要求其通过 final runner 独立执行全部已批准 final profile，并用 reducer 生成 summary；按 `FINAL_PASS / FAIL / BLOCKED / INCOMPLETE` 返回裁决、summary/`final_result_sha256` 与 `FS-*` 覆盖核对。

### 8.2 处理裁决

- **FINAL_PASS**：调用 `state-agent record-test` 回填 summary 哈希与证据，索引进入 `closure`。
- **FAIL / INCOMPLETE**：按 `owner_routing` 与 summary `blockers` 回派：产品行为 → 对应产品实现代理；测试代码/夹具 → `test-case-impl-agent`；用例/profile/adapter/命令/预期/测试根 → 用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档状态改回「待批准」，回 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate 5；Plan 缺口 → `plan-agent`；功能拆分缺口 → 以 `chained`、`caller: full` 调用 `feature-workflow` 重走 Gate 2 并按失效链级联。修复后重新执行对应步骤 red/green 与 final。整个阶段最多 3 轮修复；仍失败则 `record-test` 标记 blocked，并用 `AskUserQuestion` 请用户选择「继续修复 / 暂停 / 调整范围」。
- **BLOCKED**：不得判通过。若 `test-cases` 已批准且状态允许，先调用 `state-agent record-test` 记录 BLOCKED 证据；若用例缺陷、四类覆盖缺口或未批准，再（在记录可行时）用 `state-agent create` 将 `test-cases` 置回 `waiting_approval`、文档状态改回「待批准」，回退 `test-case-design-agent` 修订，重新 freeze/lint/hash 并重新 Gate 5（行为验收缺 Unit/Integration 设施且需新增框架/工程时报告用户并升级 Full）；若功能切片覆盖缺口，调用 `feature-workflow` 重新 Gate 2；若缺少工程/命令/adapter/profile 或 `preconditions` 不满足，向用户报告并选择补充验证、暂停或升级。
- 失败若源于 Plan/设计/Spec/功能拆分/需求错误，按归属回退对应代理或上游子工作流（`design-workflow` / `spec-workflow` / `feature-workflow` / `requirements-workflow`）并重新审批；不得改写测试用例、删除测试或修改指纹来绕过失败。
- 每次裁决与证据交给 `state-agent record-test` 回填 `test-cases.state.md`；不得手工标记通过。

---

## 阶段 9：收尾（closure）

全部 Plan 步骤完成且 final summary 为 `FINAL_PASS` 后：

1. 确认无范围外改动、无阻塞项、四类 required 测试用例/检查全部通过且 `progress.unverified == 0`、`progress.blocked == 0`、summary `latest_attempt_complete: true`、`final_result_sha256` 已记录。
2. 用 Edit 将 Plan 与测试用例文档状态改为「已完成」；更新受影响的当前有效 Feature 文档（如 Plan 要求，或设计/契约因实施发生偏差——偏差必须回到对应阶段记录并重新审批）。
3. 回填变更记录：
   - §10 最终实施结果：实际内容、文件、验证命令与结果、`manifest_sha256`、`final_result_sha256`、与计划差异、遗留问题。
   - §11 文档更新记录：本次更新的当前有效文档。
   - 「当前状态」改为「已完成」。
   - 未执行的验证、遗留限制必须如实写明；若有强制验证未通过，不得标为已完成。
4. 调用 `state-agent`：
   - `action: record-test`（final summary、summary SHA-256、`final_result_sha256` 与证据，如尚未记录）。
   - `action: finalize`，校验 Full 六个 State 的完成条件、每步 `RED_OK`/`GREEN_OK`、final `FINAL_PASS` 与两个 `TEST-EVIDENCE` 区块的 `--verify`。
5. 若 `finalize` 返回 blocked：按缺失条件补齐或报告，不得强行宣称「所有 state 完成」。
6. 输出最终报告：change_id、变更记录/需求/Spec/设计/Plan/测试用例/manifest 路径、State 汇总、改动文件、验证命令与 summary/result 哈希、偏差、遗留风险。

---

## 状态与恢复

- 状态枚举：`pending | in_progress | waiting_approval | blocked | done | cancelled`。
- Full State：`requirements` → `feature` → `spec` → `design` → `plan` → `test-cases`，`depends_on` 按顺序。编码/验证进度分别记录在 `plan.state.md` 与 `test-cases.state.md`，不额外创建执行阶段 State。
- 新会话恢复：
  1. 扫描 `.claude/workflow/state/`，调用 `state-agent action: scan`。
  2. `next_stage` 为文档阶段（`requirements | feature | spec | design | plan | test-cases`）：
     - 读取该阶段 State 与文档。文档缺失或不完整时补齐：上游阶段（`requirements / feature / spec / design`）调用对应工作流 Skill（`/requirements-workflow`、`/feature-workflow`、`/spec-workflow`、`/design-workflow`，传入 `invocation_mode: chained`、`caller: full`、已有文档/State 与恢复上下文），由其完成 Agent 调用、覆盖确认（如需）、校验、关联与 State；`plan` 调用 `plan-agent`，`test-cases` 调用 `test-case-design-agent`。不得只依据 State 宣称完成，也不得直接调用上游 Agent 跳过子工作流与门禁。
     - 该阶段为 `waiting_approval` 时，重新调用对应工作流 Skill/代理并按 Gate 1-5 重新展示对应摘要并审批（子工作流负责展示与记录审批）；Plan 无门禁，校验通过后继续。
     - Plan 已完成但测试用例尚未创建时，从测试用例阶段继续；不得重复要求 Plan 审批。
  3. `in_progress` 且 `next_stage: coding`：按 Plan 串行续跑。读取 `plan.state.md` 的 summary/result 哈希与 `TEST-EVIDENCE` 区块：仅有 `RED_OK` 时从产品实现继续；缺少 `RED_OK`、summary/指纹不一致或只有产品代码无证据时，从测试实现/red runner 重做；未验证步骤不得跳过。
  4. `next_stage: verification`：调用 `test-case-execution-agent`（`phase: final`）独立验证。
  5. `next_stage: closure`：执行收尾与 finalize。
  6. `overall_status: blocked` 或阶段状态为 `blocked`：先处理阻塞（修复、重新审批或转 Full），再按 `next_stage` 继续；`done`：报告并询问是否开始新变更。
- State 与事实不一致时，以文档/证据为准，让 `state-agent` 修正 State 并追加历史。

## 失败与升级

- 单步骤测试实现/产品修复/绿测重试合计最多 3 次；整体测试修复最多 3 轮。
- 以下情况必须暂停并由用户裁决：模块边界/公开契约变化、ADR 变更、数据库迁移、破坏性 API、安全/权限行为变化、引入新依赖/测试框架/工程、范围明显扩大、必需验收无法由四类覆盖或缺少可执行前置条件。
- 不得通过拆小步骤、改写验收标准、删除/弱化测试、修改 manifest/预期/结果/指纹或手改 `TEST-EVIDENCE` 来绕过问题；验收标准调整必须回到需求/Spec/设计审批。
- 测试文件与夹具只能由 `test-case-impl-agent` 修改；产品实现代理改动测试文件视为指纹不一致，必须阻止通过并回退测试实现代理重新红测。

## 禁止事项

- 未通过 Gate 1–4 就开始 Plan，或未通过 Gate 5 就开始编码。
- 绕过上游工作流 Skill（`requirements-workflow` / `feature-workflow` / `spec-workflow` / `design-workflow`）直接调用 `manage-agent` / `feature-agent` / `spec-agent` / `tech-agent`，或在子工作流返回非 `success`、交接校验失败、审批未写入 State 时继续下一阶段。
- 创建独立任务阶段或任务文档；让实现代理按任务卡执行。
- 替用户批准、伪造审批人或审批结论。
- 修改已批准 ADR、历史变更记录或范围外模块。
- 让实现代理跨技术栈、修改 `vendor/vben/` 或引入未批准的依赖/脚手架/测试框架。
- 让产品实现代理写/改测试、夹具、快照或测试配置；让非 `test-case-impl-agent` 写测试代码。
- 让实现代理修改 Plan、测试用例文档或 State。
- 伪造命令、manifest/批准哈希、result/summary、测试指纹或 `TEST-EVIDENCE`；把未验证项或四类之外的测试（含手工/浏览器）计为通过。
- 在最终验证未通过、缺少 red/complete 证据或变更记录未完成时宣称全部完成。
