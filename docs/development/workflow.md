# 编码工作流

本文件是 Nexus AI 编码工作流的权威说明。两个入口 Skill、全部子代理、Plan 契约、测试用例文档、State 文件与变更管理的协作方式以此为准；Skill 与 Agent 只引用本文件，不重复定义协议。

## 1. 目标与适用

目标：把自然语言需求或缺陷描述，按受控流程转化为可验证的代码变更，并满足仓库的变更管理、模块边界、文档同步与测试要求。

交付标准：**所有 State 完成**。`state-agent` 只有在文档、审批、实施证据、测试用例验证与变更记录全部满足完成条件时，才判定整体完成。

两条流程：

| 模式 | 入口 Skill | 适用场景 | 人工门禁 |
| --- | --- | --- | --- |
| 完整流程（Full） | `coding-workflow-full` | 新功能、模块设计变更、架构变更、跨模块/跨技术栈改动、需求范围不明确 | 需求、功能拆分、Spec、技术设计、测试用例共 5 个 |
| 轻量流程（Lite） | `coding-workflow-lightweight` | 限定范围的缺陷修复、单一模块/应用/技术栈、范围明确 | 仅测试用例 1 个（唯一 HITL） |

Full 上游四个阶段由独立工作流 Skill 封装：`requirements-workflow`（需求/Gate 1）、`feature-workflow`（功能拆分/Gate 2）、`spec-workflow`（Spec/Gate 3）、`design-workflow`（技术设计/Gate 4）。`coding-workflow-full` 通过引入子工作流执行上游阶段；用户也可直接调用这些 Skill，并选择承接上游或不承接上游（规则见 §2.2、§3.0）。Lite 不调用上游工作流 Skill，可在适用性预检后询问用户是否选择只读上游文件（见 §4.1.1）。

不适用：纯问答、纯文档校对等不产生实质变更的请求；这类请求不需要启动工作流。

## 2. 角色分工

编排规则：**Skill 在主对话中充当状态机**，按阶段调用子代理；子代理不能派生下一层子代理，也不能与用户交互；`state-agent` 是唯一的 State 写入者，不负责调度。人工审批只能由主对话 `AskUserQuestion` 完成。

| Agent | 职责 | 关键产出 | 工具 |
| --- | --- | --- | --- |
| `manage-agent` | `requirements-workflow` 需求分析（Gate 1 草案方） | `requirements.md` 或架构需求章节、变更记录草案、待确认问题 | Read, Glob, Grep, Write, Edit, Bash |
| `feature-agent` | `feature-workflow` 变更级功能拆分（Gate 2 草案方） | `<NNNN-slug>.features.md`（`FS-*`、覆盖矩阵或独立模式来源说明、模块/Feature 映射、边界风险） | Read, Glob, Grep, Write, Edit |
| `spec-agent` | `spec-workflow` 变更级规格（Gate 3 草案方） | `<NNNN-slug>.spec.md` | Read, Glob, Grep, Write, Edit, Bash |
| `tech-agent` | `design-workflow` 技术设计（Gate 4 草案方） | `design.md` 或架构设计章节、ADR、`api-contract.yaml`、`test-plan.md` | Read, Glob, Grep, Write, Edit, Bash |
| `plan-agent` | Full/Lite 唯一实施契约；Lite 诊断与变更记录（可只读参考 `upstream_files`） | `<NNNN-slug>.plan.md`；Lite 变更记录 | Read, Glob, Grep, Write, Edit, Bash |
| `test-case-design-agent` | 变更级测试用例设计、测试实现映射与 test-manifest（Full Gate 5 / Lite 唯一 HITL） | `<NNNN-slug>.test-cases.md`、`<NNNN-slug>.test-manifest.json` | Read, Glob, Grep, Write, Edit |
| `test-case-impl-agent` | 自动化测试代码唯一写入者；每步写测试/夹具并通过 runner 执行本步骤 red profile | 测试文件、夹具、runner result、red summary 引用 | Read, Glob, Grep, Write, Edit, Bash |
| `test-case-execution-agent` | 只读执行步骤绿测与最终独立验证（runner + reducer） | green/final runner result、`evidence-summary.json`、验收矩阵 | Read, Glob, Grep, Bash |
| `state-agent` | State 创建、刷新、递归收敛与完成判定 | `.claude/workflow/state/**` | Read, Glob, Grep, Write, Edit, Bash |
| `dotnet-agent` | .NET/ABP 产品步骤实现 | 产品代码、构建自检证据 | Read, Glob, Grep, Write, Edit, Bash |
| `vue-agent` | Vue 3/TS/Vben 产品步骤实现 | 产品代码、typecheck/build 自检证据 | Read, Glob, Grep, Write, Edit, Bash |
| `python-agent` | FastAPI/AI 产品步骤实现 | 产品代码、构建/静态自检证据 | Read, Glob, Grep, Write, Edit, Bash |

- `feature-agent` 只写变更级功能拆分文档，不写 Spec/设计/Plan/测试用例/代码/State/变更记录，不创建目录，不使用 Bash；功能拆分是 Gate 2 批准的上游拆分基线，不是第三个实施契约。
- `test-case-design-agent` 不得使用 Bash：它只读文档/代码并设计用例、测试实现映射与 manifest；freeze/lint/hash 由 Skill 执行，不执行测试。
- `test-case-impl-agent` 是测试文件与夹具的唯一写入者；只写授权测试根，只通过 runner 执行本步骤批准的 red profile，不写产品代码、不执行 green/final profile。
- `test-case-execution-agent` 只读源码与 State：不执行红测、不设计/修改测试或代码、不修改 State；只通过 runner 执行 green/final profile 并调用 reducer；`GREEN_OK`/`FINAL_PASS` 只能来自 summary。runner 产生的 result/log/artifact 是工具证据，不是源码修改。
- 测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类：Test Case ID 前缀分别为 `TC-U-*`、`TC-I-*`、`TC-SA-*`、`TC-BV-*`；正向/负向/边界/回归/一致性只作为覆盖意图标签（`functional / negative / boundary / regression / consistency`）。不存在手工用例、`UNVERIFIED` 测试结论或四类之外的测试。
- `dotnet-agent` / `vue-agent` / `python-agent` 只写产品文件，不写/改测试、夹具、快照或测试配置，不执行 runner 作为正式证据，不把构建自检当作正式测试证据。
- 所有 Agent 使用 `model: inherit`。子代理不继承主对话上下文，Skill 必须把仓库根、变更编号、文档/State 路径、步骤 ID、审批意见、测试实现映射、manifest 路径与批准哈希、证据目录等信息完整传入；编码/验证阶段还需传入测试用例 ID 与 profile ID。

### 2.1 统一交接摘要

每个子代理的最终输出必须包含：

- `status`：`success | needs_input | blocked | failed`
- `files_written / files_modified`
- `questions`：供主对话 `AskUserQuestion` 使用的问题与候选项
- `risks`
- `evidence`：命令、结果摘要、测试先失败/后通过证据
- `next_actions`

### 2.2 上游工作流 Skill 与调用模式

| 工作流 Skill | 阶段 | Gate | 调用的 Agent | 产出 | State |
| --- | --- | --- | --- | --- | --- |
| `requirements-workflow` | requirements | Gate 1 | `manage-agent` | 需求文档（架构为变更记录需求章节）+ 变更记录草案 | `requirements.state.md` |
| `feature-workflow` | feature | Gate 2 | `feature-agent` | `<NNNN-slug>.features.md` | `feature.state.md` |
| `spec-workflow` | spec | Gate 3 | `spec-agent` | `<NNNN-slug>.spec.md` | `spec.state.md` |
| `design-workflow` | design | Gate 4 | `tech-agent` | `design.md` 或架构设计章节、`api-contract.yaml`、`test-plan.md`、ADR | `design.state.md` |

- **调用来源**：`caller: full` 时由 `coding-workflow-full` 通过 `Skill` 工具作为子工作流引入，固定 `invocation_mode: chained`；用户也可直接调用（`caller: user`），并在调用时或启动时选择 `invocation_mode: chained`（承接上游）或 `standalone`（不承接上游）。`requirements-workflow` 没有上游产出文档，不提供模式选择，两种调用都从自然语言需求开始；`manage-agent` 负责定位模块/Feature、分配编号并创建变更记录草案。
- **`chained`（承接上游）**：用 `AskUserQuestion` 或用户显式给出的路径选择直接上游产出文档（feature←requirements 或架构变更记录需求章节；spec←features；design←spec）；沿「关联文档」读取更上游链。前置校验：上游文档存在、非空、状态「已批准」；对应上游 State 有有效批准记录；变更记录存在；目标目录已存在。校验失败返回 `needs_input` / `blocked`，提示先完成上游 Skill，不在本 Skill 内绕过门禁或自行创建目录/编号。
- **`standalone`（不承接上游）**：通过 `AskUserQuestion` 收集已有变更记录路径（**必须已存在**；可由 `requirements-workflow` 生成或用户提供；缺失时返回 `needs_input`，建议先运行 `requirements-workflow` 或提供记录，不自行创建变更记录、不猜测编号）、模块/Feature（或架构变更标记）、变更目标/约束/技术上下文与目标文档路径。不读取、不链接、不验证上游阶段文档与上游 State 审批。文档头部标注 `调用模式：独立（未承接上游）`、`关联上游：未承接（独立模式）`；原本依赖上游编号的来源/追踪/覆盖区如实写「不适用（独立模式，来源：用户输入）」并记录用户输入来源，不得编造 `FR-*`/`AC-*`/`FS-*` 或上游路径；文档结构与必需章节仍完整。
- **目标文档已存在（覆盖）**：生成前检测目标路径；若存在，用 `AskUserQuestion` 提示「将覆盖已有文档并重置本阶段审批/State；旧内容不保留（仓库未初始化 Git 时请自行备份）；下游文档/State 可能失效」，选项「确认覆盖」/「取消」。取消则不改写任何文件、不创建/重置 State；确认后允许覆盖，目标文档状态为「待批准」，由 `state-agent create` 将本阶段 State 重置为 `waiting_approval` 并保留历史审批与状态历史（旧批准仅作历史，不得据此跳过审批）。不自动删除或改写下游文档；扫描同一变更已有下游文档/State 并返回 `stale_downstream`（Full 调用由 Full 按失效链级联处理；用户直接调用仅报告并提示必须重新运行下游 Skill）。
- **State 与门禁**：调用 `state-agent create`（stage 对应、`status: waiting_approval`、`approval_required: true`、`document`、`change_record`）；`source_docs` 为上游路径（含链上文档），`standalone` 为 `[]`、`depends_on: []`（仅创建当前阶段 State 并登记索引，备注/历史记为「独立模式：未承接上游」，不自动创建其他阶段）；展示 `approval_summary`，用 `AskUserQuestion`（Full 调用为「批准并继续下一阶段 / 需要修改 / 暂停」；用户直接调用为「批准本阶段文档 / 需要修改 / 暂停」）；批准后 `state-agent record-approval`，文档状态改为「已批准」，变更记录状态按既有规则更新（requirements 后「已批准」，design 后「进行中」，feature/spec 保持当前状态）。修改则回传 Agent 修订并重新走本门禁；暂停保持 `waiting_approval`。
- **交接摘要**：上游子工作流在审批完成（或暂停/阻塞）后返回统一摘要：`status: success | waiting_approval | needs_input | blocked | failed`、`invocation_mode`、`caller`、`change_id`、`stage`、`gate`、`files_written / files_modified`、`document_path / document_paths`、`document_status`、`state_path`、`state_status`、`approval`、`overwritten`、`stale_downstream`、`questions`、`risks`、`next_actions`、`approval_summary`。`success` 仅表示文档已产出、已获人工批准且审批记录已写入 State。用户直接调用时审批后停止，不自动串联其他 Skill。
- **Full 交接校验**：Full 必须校验 `status == success`、`caller == full`、`invocation_mode == chained`、`stage/gate` 与预期一致、`change_id` 一致、`document_status == 已批准`、`state_status` 已记录审批（非 `waiting_approval`）、文档存在且非空，并检查阶段摘要字段；不满足时停止或按上游缺口回退，不得静默进入下一阶段。

## 3. 完整流程（Full Mode）

```text
自然语言
  └─ coding-workflow-full 以子工作流引入上游 Skill：
     ├─ Skill: requirements-workflow（chained）──► manage-agent ──► requirements + 变更记录草案
     │    │ Gate 1（需求，HITL，子工作流内完成并返回交接摘要）
     │    ▼
     ├─ Skill: feature-workflow（chained）──► feature-agent ──► changes/<NNNN-slug>.features.md（FS-* 功能切片）
     │    │ Gate 2（功能拆分，HITL）
     │    ▼
     ├─ Skill: spec-workflow（chained）──► spec-agent ─────► changes/<NNNN-slug>.spec.md
     │    │ Gate 3（Spec，HITL）
     │    ▼
     └─ Skill: design-workflow（chained）──► tech-agent ─────► design / 架构设计 + api-contract + test-plan + ADR
          │ Gate 4（技术设计，HITL）
          ▼
     plan-agent ─────► changes/<NNNN-slug>.plan.md（产品实施契约）
       ▼
     test-case-design-agent
       └─► changes/<NNNN-slug>.test-cases.md（含测试实现映射）
           changes/<NNNN-slug>.test-manifest.json（freeze/lint/hash）
       │ Gate 5（测试用例 + manifest，HITL；批准 manifest_sha256）
       ▼
  每个 Plan 步骤（串行）：
     test-case-impl-agent ─► 写测试/夹具 → runner(red) → reducer summary(RED_OK)
       ▼ state-agent record-implementation(evidence_phase: red)
     dotnet-agent / vue-agent / python-agent（只写产品文件）
       ▼
     test-case-execution-agent(green) ─► runner(green) → reducer summary(GREEN_OK)
       ▼ state-agent record-implementation(evidence_phase: complete)
  全部步骤完成：
     test-case-execution-agent(final) ─► runner(final) → reducer summary
                                          FINAL_PASS / FAIL / BLOCKED / INCOMPLETE
       ▼
     state-agent ────► record-test 与 finalize 判定「所有 State 完成」
                        （校验 TEST-EVIDENCE 受保护块与 summary 哈希）
```

Full State：`requirements`、`feature`、`spec`、`design`、`plan`、`test-cases`（6 个）。

### 3.0 上游子工作流编排

1. 上游四个阶段（`requirements`、`feature`、`spec`、`design`）由 `coding-workflow-full` 通过 `Skill` 工具引入对应子工作流 Skill（`requirements-workflow`、`feature-workflow`、`spec-workflow`、`design-workflow`）执行；每次传入 `invocation_mode: chained`、`caller: full`、仓库根、change_id（requirements 可由 Agent 分配）、变更层级、模块/Feature、上游文档路径、变更记录、State 与人工审批/修改意见（如有）。
2. 子工作流完成其完整生命周期（模式判定、上游校验、覆盖确认、Agent 调用、产出校验、关联维护、`state-agent create`、主对话人工门禁、`record-approval`、文档/变更记录状态更新）并返回交接摘要；Full 不复制这些内部步骤，只校验交接摘要（见 §2.2）并负责跨阶段失效/回退链、Plan 及之后阶段与 `finalize`。
3. 交接失败处理：`waiting_approval`（用户暂停）→ 报告文档与 State 路径并结束本次 Full；`needs_input` → 若为上游缺口按缺口回退对应上游子工作流并重走对应 Gate（必要时按失效链重置下游），其他澄清问题用 `AskUserQuestion` 后在带意见重新调用当前子工作流；`blocked` / `failed` → 报告并停止；`overwritten: true` / `stale_downstream` → 由 Full 按失效链处理受影响下游（重置 State 为 `waiting_approval`、文档状态回「待批准」、Plan 重做、测试用例重新 Gate 5），子工作流自身不自动改写下游文档。
4. 回退原则：Spec/设计发现需求、功能拆分或 Spec 缺口时，Full 只能通过对应上游子工作流（`chained`、`caller: full`）重走对应 Gate，不得直接调用 `manage-agent` / `feature-agent` / `spec-agent` / `tech-agent` 绕过子工作流与门禁。
5. 嵌套加载回退：仅当运行环境不支持在 Skill 内嵌套加载子 Skill 时，Full 才可在主对话按对应子 Skill 文档的同一生命周期直接执行（保持相同人工确认、State 与门禁校验），并如实披露未嵌套加载；不得借此跳过门禁或简化校验。

### 3.1 需求阶段

1. Full 以 `Skill` 引入 `requirements-workflow`（`invocation_mode: chained`、`caller: full`），传入用户需求原文、模块/Feature 线索、建议变更编号、已有 State、澄清意见与从 Lite 升级信息（如有）。子工作流读取 `AGENTS.md`、`change-management.md`、change-management Skill 与模板及目标模块/Feature 文档、既有 `changes/` 与 ADR。
2. 子工作流调用 `manage-agent`，产出/更新 `requirements.md`（架构变更为变更记录需求章节）、变更记录草案、模块/Feature 定位、变更层级与待确认问题；检测目标需求文档覆盖（如需覆盖由主对话确认）；校验产出并建立关联；调用 `state-agent` 创建 `requirements.state.md`，状态 `waiting_approval`，`approval_required: true`。
3. **Gate 1**（子工作流内主对话执行）：用 `AskUserQuestion` 展示变更摘要、文档路径、待确认问题与影响范围，Full 调用时选项为「批准需求，进入功能拆分 / 需要修改 / 暂停」。批准后 `state-agent record-approval`，将需求文档状态（如适用）与变更记录状态改为「已批准」；修改则回传 `manage-agent` 修订并重新走 Gate 1；暂停保留 `waiting_approval` 并结束。
4. Full 校验子工作流交接摘要（`status == success`、`caller == full`、`invocation_mode == chained`、`stage == requirements`、`gate == Gate 1`、`change_id`、`document_status == 已批准`、`state_status` 有审批、文档与变更记录存在非空）后进入功能拆分；`overwritten` / `stale_downstream` 按 §3.0 失效链处理。

### 3.2 功能拆分阶段

1. Full 以 `Skill` 引入 `feature-workflow`（`invocation_mode: chained`、`caller: full`），传入已批准需求/架构变更记录、变更记录、模块/Feature、State 与意见。子工作流校验上游文档与 `requirements.state.md` 审批、检查目标文档覆盖后，调用 `feature-agent` 编写变更级功能拆分文档：把 `FR-*`/验收标准拆成 `FS-*` 功能切片，标注目标模块/Feature、类型、优先级、依赖、边界风险与覆盖矩阵。
2. 路径：
   - 功能/模块变更：与变更记录同目录的 `<NNNN-slug>.features.md`。
   - 架构变更：`docs/architecture/changes/<NNNN-slug>.features.md`。
3. 架构变更必须包含「功能影响 / 不做拆分」章节；所有 Full 变更都必须经过本阶段，较小变更允许粗粒度单切片，但不得省略。
4. 功能拆分文档是 Gate 2 批准的上游拆分基线：不写技术方案、API schema、数据模型、Plan 步骤、测试用例或代码；新模块、新目录、新公开契约只能作为建议，不得在本阶段创建。
5. 子工作流校验产出后调用 `state-agent` 创建/重置 `feature.state.md`（`waiting_approval`、`approval_required: true`、`source_docs` 含需求链文档）。
6. **Gate 2**（子工作流内主对话执行）：展示切片列表、FR/AC 覆盖、模块/Feature 落点、边界风险与不涉及范围，选项为「批准功能拆分，进入 Spec / 需要修改 / 暂停」。批准后 `record-approval`，将功能拆分文档状态改为「已批准」，并回填需求与变更记录的关联链接；修改则回传 `feature-agent` 修订并重新 Gate 2。
7. Full 校验交接摘要（`stage == feature`、`gate == Gate 2`、文档已批准、State 有审批及 `feature_slices`/`coverage`/`module_mapping`/`boundary_risks`）后进入 Spec；若需要修改需求，经 `requirements-workflow` 重走 Gate 1 并按失效链重置下游。
8. 功能拆分实质变化使 Spec、设计、测试用例旧批准失效，Plan 需重做；需求变化必须先回退 Gate 1。目标文档覆盖确认与重置由子工作流执行，检测到的下游列入 `stale_downstream` 由 Full 级联处理。

### 3.3 Spec 阶段

1. Full 以 `Skill` 引入 `spec-workflow`（`invocation_mode: chained`、`caller: full`），传入已批准功能拆分（沿关联链读取需求）、变更记录、模块/Feature、State 与意见。子工作流校验上游文档与功能拆分/需求 State 审批、检查覆盖后调用 `spec-agent`，基于已批准需求与已批准功能拆分编写变更级 Spec（行为、边界、错误、权限、验收语义、不涉及范围）；不得做技术设计。每个 `FS-*` 必须有行为与验收落点。
2. Spec 路径：
   - 功能/模块变更：与变更记录同目录的 `<NNNN-slug>.spec.md`。
   - 架构变更：`docs/architecture/changes/<NNNN-slug>.spec.md`。
3. 子工作流调用 `state-agent` 创建/重置 `spec.state.md`，`waiting_approval`、`approval_required: true`；`source_docs` 包含需求与功能拆分文档。
4. **Gate 3**（子工作流内主对话执行）：选项为「批准 Spec，进入技术设计 / 需要修改 / 暂停」。批准后 `record-approval`，将 Spec 文档状态改为「已批准」。
5. Full 校验交接摘要（`stage == spec`、`gate == Gate 3`、文档已批准、State 有审批及 `acceptance_criteria`/`feature_coverage`）后进入技术设计。
6. Spec 实质变化使设计、测试用例旧批准失效，Plan 需重做；需求变化必须先经 `requirements-workflow` 回退 Gate 1，功能拆分变化必须经 `feature-workflow` 回退 Gate 2。

### 3.4 技术设计阶段

1. Full 以 `Skill` 引入 `design-workflow`（`invocation_mode: chained`、`caller: full`），传入已批准 Spec（沿关联链读取功能拆分与需求）、变更记录、模块/Feature、State、上游审批摘要与意见。子工作流校验上游文档与 State 审批、检查覆盖后调用 `tech-agent`，读取模块设计、`module-boundaries.md`、`overview.md` 与相关 ADR。
2. 产出 Feature `design.md`；架构级设计的写入 `docs/architecture/changes/<NNNN-slug>.md` 设计章节（与需求同一记录）；重要决策新建 ADR（不改已批准 ADR）。设计必须逐项响应 `FS-*` 与 `AC-S*`。按需更新 `api-contract.yaml`、`test-plan.md`，并更新上下游文档关联与变更记录 §5～§7。
3. 子工作流调用 `state-agent` 创建/重置 `design.state.md`，`waiting_approval`、`approval_required: true`；`source_docs` 包含需求、功能拆分与 Spec。
4. **Gate 4**（子工作流内主对话执行）：选项为「批准技术设计，进入 Plan / 需要修改 / 暂停」。批准后 `record-approval`，将设计文档状态改为「已批准」（架构变更以记录为准），并将变更记录状态改为「进行中」。
5. Full 校验交接摘要（`stage == design`、`gate == Gate 4`、文档与配套文件已批准/存在、State 有审批及设计/契约/test-plan/ADR 路径）后进入 Plan；`stale_downstream`（Plan/测试用例）按失效链处理。
6. 技术设计实质变化使测试用例旧批准失效，Plan 需重做；若改变 Spec 语义，必须先经 `spec-workflow` 回到 Gate 3；若改变功能切片边界，必须经 `feature-workflow` 回到 Gate 2。

### 3.5 Plan 阶段

1. 调用 `plan-agent`，基于已批准需求、功能拆分、Spec、技术设计与 [plan-contract.md](plan-contract.md) 写入唯一产品实施契约：
   - 功能/模块：`changes/<NNNN-slug>.plan.md`。
   - 架构：`docs/architecture/changes/<NNNN-slug>.plan.md`。
2. 每个步骤必须标注：技术栈、目标、上游映射（含 `FS-*`）、**产品文件**所有权（不含测试文件/夹具/测试根）、禁止修改路径（含测试文件）、依赖、并行组（仅依赖信息）、测试类型与预期（四类：Unit Test / Integration Test / Static Analysis / Build Verification，覆盖 AC/FR/FS，行为验收仅 Unit/Integration、`docs` 步骤 Static Analysis、可构建步骤 Build Verification；具体 TC ID 与 profile 由后续测试用例文档/manifest 分配）、验证方式、验收标准、证据要求（runner summary/result 哈希与测试文件指纹，或 N/A）、不涉及范围；每个 `FS-*` 至少映射一个步骤或写明原因。
3. 若发现设计缺口或步骤不可落地，`plan-agent` 返回 `needs_input`，Skill 通过 `design-workflow`（`chained`、`caller: full`）带缺口重新设计；若设计实质变化，重新走 Gate 4，之后重新生成 Plan。若缺口属于功能拆分、Spec 或需求，分别经 `feature-workflow`、`spec-workflow`、`requirements-workflow` 回退对应门禁并按失效链重置下游。
4. 调用 `state-agent` 创建 `plan.state.md`，`in_progress`、`approval_required: false`；`source_docs` 包含需求、功能拆分、Spec 与设计。
5. Plan 无人工门禁；Skill 可向用户摘要步骤，但不得把摘要当作审批。
6. Plan 的文件、命令或验收映射实质变化时，测试用例旧批准失效，必须重新走测试用例阶段与 Gate 5。

### 3.6 测试用例阶段

1. 调用 `test-case-design-agent`，依据 Plan、需求/功能拆分/Spec/设计与 [测试用例文档要求](#7-测试用例文档要求) 写入变更级测试用例文档与机器可读 manifest。路径规则同 Spec/Plan：与变更记录同目录的 `<NNNN-slug>.test-cases.md` 与 `<NNNN-slug>.test-manifest.json`；架构变更为 `docs/architecture/changes/` 下的点号后缀文件。
2. 测试用例仅限四类：Unit Test（`TC-U-*`，`cases[]`、`junit-xml` / `trx`）、Integration Test（`TC-I-*`，`cases[]` + `junit-xml` / `trx` 或 `checks[]` + `exit-code`）、Static Analysis（`TC-SA-*`，`checks[]` + `exit-code`）、Build Verification（`TC-BV-*`，`checks[]` + `exit-code`）；正向、负向、边界、回归、一致性作为覆盖意图标签（`functional / negative / boundary / regression / consistency`）。每条验收标准与每个 `FS-*` 至少映射一个用例；每个 Plan 步骤至少映射一个四类之一的 TC；行为验收只能由 Unit Test 或 Integration Test 覆盖（不得用 Static Analysis/Build Verification 替代）；`docs` 步骤必须有 `TC-SA-*`；可构建步骤映射 `TC-BV-*`。四类无法覆盖的必需验收/`FS-*`/步骤时设计代理返回 `needs_input`，不得进入 Gate 5。
3. 文档必须包含**测试实现映射**：Plan 步骤 → TC → 覆盖类型/执行载体（Unit/Integration cases 写测试根/测试文件/夹具；Integration checks/Static Analysis/Build Verification 不写文件，单一 `exit-code` 检查并披露 `preconditions`）→ 预期初始结果 → red/green/final profile → adapter/artifact → 回归范围（映射四类之一 + `regression` 意图）→ runner 指纹覆盖的测试文件（checks-only 可为空）。该映射与 Plan 的产品文件所有权必须分离，且作为 Gate 5 的批准内容。
4. manifest 必须按 `.claude/workflow/schemas/test-manifest.schema.json` 写入，包含 required case/check、`kind`（case：`unit | integration`；check：`integration | static_analysis | build_verification`）、`expected`（case red 仅 `fail | pass`；check red 为 `fail | pass | not_applicable`；green/final 一律 `pass`）、owner step、profile 的 `argv`/cwd/adapter/artifact、测试文件指纹范围与 `source.test_cases_sha256`（设计代理留空）。同一 profile 的 required 项 `kind` 必须一致；`junit-xml` / `trx` 仅用于 cases，`exit-code` 恰好对应一个 check；每个 `cases[].test_file` 必须被 `fingerprints.include` 按路径模式覆盖（不要求测试文件已存在于磁盘），checks-only manifest 允许空 `fingerprints.include`。runner 采集测试指纹时跳过隐藏目录与构建产物/依赖目录（`bin`、`obj`、`node_modules`、`dist`、`__pycache__`；ARCH-CHG-0011），只覆盖测试源文件。每个代码步骤至少一个 red profile 与 green profile，final profile 覆盖全部 required；只使用已注册 adapter（当前 `junit-xml`、`trx`、`exit-code`）。四类之外的类型（含 `manual`、浏览器/E2E、性能等）由枚举与 lint 拒绝。
5. Skill 在仓库根依次执行 `manifest.py freeze`、`lint`、`hash`；lint 失败回传设计代理修订。冻结后的规范 `manifest_sha256` 是 Gate 5 批准对象。manifest 或测试用例实质变化后必须重新 freeze/lint/hash，旧批准失效。
6. 调用 `state-agent` 创建 `test-cases.state.md`，`waiting_approval`、`approval_required: true`；`source_docs` 包含需求、功能拆分、Spec、设计、Plan 与 manifest；审批记录写入 `manifest_sha256`。
7. **Gate 5**：展示测试用例、四类覆盖（含 `FS-*`）、manifest/profile、adapter/artifact、测试文件范围与阻塞缺口；选项为「批准测试用例，进入编码 / 需要修改 / 暂停」。批准后 `record-approval` 记录 `manifest_sha256`，Skill 将测试用例文档状态改为「已批准」，索引 `next_stage: coding`。
8. 测试用例或测试实现映射的覆盖、用例 ID、profile/argv/cwd、adapter、artifact、预期结果或测试文件范围发生实质变化时，必须重新设计、freeze/lint/hash 并重新 Gate 5；不可在编码中静默修改。
9. 若测试用例暴露出 Plan/设计/需求/功能拆分缺口，Plan 缺口回 `plan-agent`；上游需求/功能拆分/Spec/设计缺口分别经 `requirements-workflow` / `feature-workflow` / `spec-workflow` / `design-workflow`（`chained`、`caller: full`）回退并按对应门禁重新审批，不得直接调用上游代理或由实现代理自行修补。Gate 5 批准不豁免 finalize 阻塞：必需验收标准或 `FS-*` 没有任何可验证方法时，设计代理应返回 `needs_input`；`preconditions` 只作披露，runner 不负责满足。

### 3.7 编码阶段

1. 仅当测试用例已获批准后开始编码。
2. 本版本所有 Plan 步骤**串行**执行，每个步骤依次完成：测试实现→红测→产品实现→绿测。Plan 的并行组只作依赖信息，不用于红绿循环。
3. 每个步骤流程：
   1. Skill 将 Plan 步骤置 `in_progress`，调用 `test-case-impl-agent`：
      - Unit/Integration `cases[]`：在授权测试根写测试/夹具，只通过 `runner.py` 执行本步骤 red profile，再用 `reducer.py` 生成 summary。
      - Integration `checks[]` / Static Analysis / Build Verification（checks-only，含 `docs` 步骤）：不写测试文件，只通过 runner 执行测试用例文档批准的 `exit-code` red profile 记录基线，不声称 TDD 红测。
      - 返回 manifest 哈希、summary 路径/SHA-256、run_id、`result_sha256`、`red_ok` 与 `red_results`；`red_ok` 只由本步骤 `RED_OK` 得出。
   2. Skill 校验 summary 裁决与批准的预期。`RED_INVALID`、意外通过或回归意外失败时，按归属回退（测试实现/测试设计/Plan），不进入产品实现。
   3. 调用 `state-agent record-implementation`，`evidence_phase: red`，写入 summary/result 哈希与测试指纹；步骤保持 `in_progress`。
   4. 调用对应产品实现代理（`dotnet-agent` / `vue-agent` / `python-agent`）。代理只写 Plan 授权的产品文件，使用 red summary 作为前置条件，不修改测试/manifest/证据；可运行构建/typecheck 自检，但自检不是正式证据。
   5. 调用 `test-case-execution-agent`（`phase: green`）：核对 red summary、测试指纹与范围，只通过 runner 重跑本步骤 green profile 并生成 summary。
   6. 步骤 `GREEN_OK` 且 reducer 未报错：`state-agent record-implementation`，`evidence_phase: complete`，步骤置 `done`；`state-agent` 用 `state_evidence.py --write` 更新 TEST-EVIDENCE 块。`FAIL`/`BLOCKED`/`INCOMPLETE`：产品行为回产品代理；测试代码/夹具回 `test-case-impl-agent`；用例/profile/adapter/命令/预期回 `test-case-design-agent` 并重新 freeze/lint/hash 与 Gate 5；测试文件被改或指纹不一致由 reducer 阻止通过。
4. 实现代理只修改 Plan 授权的产品文件；需要越界或改测试时返回 `blocked`，由 Skill 回到 Plan/设计/测试设计处理，不得自行扩大范围。
5. `docs` 步骤由 Skill 执行，只更新 Plan 授权文档；测试实现代理通过 runner 运行 `TC-SA-*` red profile（不写文件），执行代理用 green/final profile 独立检查文档同步。历史变更记录与已批准 ADR 不得改写。
6. Skill 用 Edit 同步 Plan「步骤总览」的步骤状态（开始 `in_progress`、`GREEN_OK` 后 `done`、阻塞 `blocked`）。全部步骤完成且每步 summary 为 `RED_OK`/`GREEN_OK` 后，索引 `next_stage: verification`。
7. 分步绿测不能替代最终验证：最终 `FINAL_PASS` 只能由执行代理在 `phase: final` 独立运行 runner + reducer 后得出。

### 3.8 验证阶段

1. 调用 `test-case-execution-agent`（`phase: final`），只通过 runner 独立执行 manifest 中全部已批准 final profile（覆盖全部 required 四类 TC：Unit/Integration cases、Integration checks、Static Analysis 的 typecheck/lint/静态契约与文档一致性检查、Build Verification 的编译/构建/打包检查，以及 `test-plan.md` 映射到四类的回归），再用 reducer 生成 `evidence-summary.json`，输出 `FINAL_PASS / FAIL / BLOCKED / INCOMPLETE` 与验证明细。
2. reducer 核对 manifest 哈希、Gate 5 批准哈希、argv/cwd、required/unknown/duplicate ID、expected、retry、测试文件指纹（red/green/final）、artifact 哈希与最终时间顺序；任何不一致按 summary 裁决。`latest_attempt_complete: false` 或 summary 缺失即 `BLOCKED`；测试文件指纹不一致即 `FAIL`。执行代理不信任分步红/绿报告。
3. 执行代理只读源码与 State，不修改代码、测试、manifest、result 或 summary；按技术栈与代理归属返回失败项。
4. 失败时 Skill 最多进行 3 轮修复：产品行为回产品代理；测试代码/夹具回 `test-case-impl-agent`；用例/profile/adapter/命令/预期回 `test-case-design-agent` 并重新 freeze/lint/hash 与 Gate 5；功能拆分缺口回 `feature-workflow` 并重新 Gate 2；设计/Spec/需求缺口分别经 `design-workflow` / `spec-workflow` / `requirements-workflow` 按其门禁重新审批；Plan 缺口回 `plan-agent`。修复后重新记录实施证据并独立验证。同一失败重复 2 次或达到 3 轮仍未通过，标记 `blocked`，用 `AskUserQuestion` 让用户选择「继续修复 / 调整设计 / 终止」。
5. 不允许把未执行或未验证项当作通过；缺少工程/adapter/profile/前置条件、四类覆盖缺口或用例缺陷记 `BLOCKED`，final profile 未全部运行记 `INCOMPLETE`，并在 summary 的 progress/blockers 中体现；不存在手工用例或 `UNVERIFIED` 测试结论。必需验收仅有人工项、四类之外覆盖或缺少 required 类型覆盖时判 `BLOCKED` 并路由测试设计或上游。
6. 每次裁决通过 `state-agent record-test` 回填 `test-cases.state.md`（summary 路径、SHA-256、`final_result_sha256`、verdict），并由 `state_evidence.py --write` 更新 TEST-EVIDENCE 块；不得手写。

### 3.9 收尾

1. Skill 依据 `test-case-execution-agent` 的最终 summary 与实现证据回填变更记录 §10 最终实施结果（manifest 哈希、summary 路径/SHA-256、`final_result_sha256`、verdict）、§11 文档更新记录，并同步受影响的当前有效文档。
2. 将 Plan 与测试用例文档状态改为「已完成」；变更记录状态改为「已完成」。
3. 调用 `state-agent record-test`（如尚未记录最终 `FINAL_PASS`）与 `finalize`：校验 6 个 State 的完成条件（含 feature 文档与 Gate 2 审批、每步 `RED_OK`/`GREEN_OK` summary、最终 `FINAL_PASS`、`latest_attempt_complete: true`、`progress.unverified == 0`、`progress.blocked == 0`），并用 `state_evidence.py --verify` 校验两个 TEST-EVIDENCE 块；全部满足后置为 `done`。不得为通过 finalize 重新生成或手改受保护块。
4. 输出最终报告：变更编号、文件清单、profile 与 run_id、summary/result 哈希、验证结果、TDD 限制、偏差、遗留问题、State 路径。
5. 若无法执行某些验证，必须如实说明原因，不得标记完成。

## 4. 轻量流程（Lightweight Mode）

```text
自然语言（bug）
  └─ 适用性预检 → AskUserQuestion：选择上游文件（0～N，只读）/ 不选择
  └─ plan-agent（带入 upstream_files）──► 变更记录草案 + <NNNN-slug>.plan.md
       │（无 Spec；无 Plan 门禁；复现/根因/范围/风险在 Plan 内；未调用上游工作流 Skill）
       ▼
     test-case-design-agent ► <NNNN-slug>.test-cases.md（含测试实现映射）
                             <NNNN-slug>.test-manifest.json（freeze/lint/hash）
       │ 唯一 HITL（测试用例 + 测试实现映射 + manifest）
       ▼
   每个 Plan 步骤（串行）：
     test-case-impl-agent ─► 写测试/夹具 → runner(red) → reducer summary(RED_OK) ─► record-implementation(red)
       ▼
     单一技术栈产品实现代理（只写产品文件）
       ▼
     test-case-execution-agent(green) ─► runner(green) → summary(GREEN_OK) ─► record-implementation(complete)
       ▼
     全部步骤完成：test-case-execution-agent(final) ─► runner(final) + reducer
                                                     FINAL_PASS / FAIL / BLOCKED / INCOMPLETE
       ▼
     state-agent ────► 回填并 finalize（校验 TEST-EVIDENCE 块）
```

Lite State：`plan`、`test-cases`（2 个）。

### 4.1 适用判断与硬停止

启动前 Skill 必须确认：属于既有模块/Feature 内的缺陷修复，范围明确、单一代码技术栈，且不改变当前有效需求/设计/test-plan 语义。若属于新功能、需要功能拆分或功能扩张、跨模块/跨应用、架构/ADR、公开契约/数据结构/权限行为变化、数据库迁移、新依赖/测试框架/工程、无法复现且根因不明或范围不清，**停止**并建议 `coding-workflow-full`。Lite 不读取、不创建变更级功能拆分文档，也没有 feature State 或 Gate 2；不调用上游工作流 Skill、不创建上游 State 或 Gate 1～4；升级 Full 后由 `requirements-workflow` 从需求阶段开始，随后必须经过 Gate 2。

Lite 不存在「接受风险继续」的人工路径。Plan 阶段由 `plan-agent` 再次执行适用性检查；命中风险条件时返回 `blocked` 与 `upgrade_recommended: true`，Skill 硬停止，不得继续创建 Plan/State，也不得把停止伪装成审批。

### 4.1.1 可选上游文件选择（只读）

适用性预检通过后、调用 `plan-agent` 前，Skill 使用 `AskUserQuestion` 询问上游文件：

- 「选择上游文件」：用户提供 0～N 个仓库内已存在文档路径（`requirements.md`、`design.md`、`test-plan.md`、变更记录或独立模式上游产出文档等；多选或路径输入）。
- 「不选择，直接按自然语言进入 Plan」。

若用户在请求中已显式给出上游文件路径，仍须确认，不得静默忽略。Skill 校验所选文件存在、非空、可读；校验失败返回 `needs_input`，让用户重新选择或不选择，不得猜测路径或代为创建/修改文档。选中文件作为 `upstream_files`（0～N 个，只读）传入 `plan-agent`，Plan 头部「关联上游」与问题分析如实记录路径与只读引用约束，`plan.state.md` 的 `source_docs` 记录所选路径（未选择为 `[]`），`depends_on: []`。所选文件仅作只读参考：不修改、不回写链接、不登记为已批准上游，也不要求上游 State/审批或创建上游 State；不调用 `requirements-workflow`/`feature-workflow`/`spec-workflow`/`design-workflow`。若所选文件内容显示需要新功能、功能拆分/扩张、跨模块、架构/ADR、公开契约/数据/权限变化、新依赖/测试框架/工程等越界条件，仍按 §4.1 硬停止并建议以新变更编号升级 Full，不得放宽硬检查。

### 4.2 Plan 阶段（吸收诊断）

1. 调用 `plan-agent`，不经过 Spec，传入 `upstream_files`（用户选择的上游文件路径列表，只读；未选择为「无」）。Plan 必须包含：现象与期望、可复制复现步骤与证据、复现状态、影响范围、根因（确认或假设）、适用性结论（含已复核所选上游文件）、最小修复策略、步骤与验证方式；头部「关联上游」与问题分析如实引用所选上游文件与只读约束（未选择写「未选择」）。
2. `plan-agent` 通过适用性检查后，按强制模板创建 Lite 变更记录草案（`FUNC-CHG-NNNN`，状态「待评审」），再写入 `changes/<NNNN-slug>.plan.md`。`change_id` 的 `NNNN` 必须在全仓库同前缀内唯一，因为它是 State 目录名。若所选上游文件缺失、空、不可读或需新上游文档，返回 `needs_input` / `blocked`，不得猜测或修改文件。
3. 调用 `state-agent` 创建 `plan.state.md`，`in_progress`、`approval_required: false`；`source_docs` 记录所选上游文件路径（0～N 个，未选择为 `[]`），`depends_on: []`。所选文件只读参考，不创建上游 State、不要求上游审批、不回写链接，也不影响变更记录 §12（仅记录本次 Lite 的 Plan/State）。
4. 无 Plan 风险门禁；发现风险或范围扩张只能硬停止并建议 Full。

### 4.3 测试用例与唯一门禁

1. 调用 `test-case-design-agent` 写入 `changes/<NNNN-slug>.test-cases.md` 与 `<NNNN-slug>.test-manifest.json`；仅使用四类测试（`TC-U-*` / `TC-I-*` / `TC-SA-*` / `TC-BV-*`），必须重点覆盖缺陷复现用例（预期先失败）、负向、边界与回归（覆盖意图标签），并给出测试实现映射（覆盖类型/执行载体、cases 的测试根/文件/夹具、checks 无文件与 `preconditions`、red/green/final profile、adapter/artifact、预期结果、runner 指纹范围）。行为验收只能由 Unit/Integration 覆盖；四类无法覆盖的必需验收返回 `needs_input`（若需新测试框架/工程则硬停止并建议 Full）；只使用已注册 adapter。
2. Skill 在仓库根执行 `manifest.py freeze`、`lint`、`hash`；lint 失败回传设计代理修订。冻结后的 `manifest_sha256` 是唯一 HITL 批准对象。
3. 调用 `state-agent` 创建 `test-cases.state.md`，`waiting_approval`、`approval_required: true`；审批记录写入 `manifest_sha256`。
4. **唯一 HITL**：Skill 展示修复摘要、用例、四类覆盖、manifest/profile、adapter/artifact、测试文件范围、阻塞缺口与基础设施限制，`AskUserQuestion` 选项：
   - 「批准测试用例，进入编码」
   - 「需要修改」
   - 「转完整流程」
   - 「暂停」
5. 批准：`state-agent record-approval` 记录 `manifest_sha256`；Skill 将变更记录状态改为「进行中」，注明「用户请求授权、轻量流程；测试用例与 manifest 已确认」；测试用例文档状态改为「已批准」。
6. 修改：回传设计代理修订，重新 freeze/lint/hash 并重新唯一 HITL。
7. 转完整流程：将轻量变更记录标记「已拒绝」，取消 `plan`、`test-cases` 中未完成 State，停止；用户以新变更编号启动 Full，由 `requirements-workflow` 从需求阶段开始并必须经过 Gate 2 功能拆分。
8. 暂停：保留 `waiting_approval` 并报告。

### 4.4 编码与验证

1. Lite 按 Plan 步骤串行，每个步骤执行：`test-case-impl-agent` 写测试/夹具并通过 runner 执行 red profile、reducer 生成 summary → `record-implementation(red)` → 单一技术栈产品实现代理只写产品文件 → `test-case-execution-agent(green)` 通过 runner 执行 green profile、reducer 生成 summary → `record-implementation(complete)`。证据目录由 runner 运行时创建。
2. 测试代码只由 `test-case-impl-agent` 编写；产品实现代理不得修改测试、夹具、快照、测试配置、manifest 或证据；不得修改 Plan、测试用例或扩大范围。
3. Skill 同步 Plan「步骤总览」的步骤状态；全部步骤完成且每步 summary 为 `RED_OK`/`GREEN_OK` 后进入 `verification`。
4. 调用 `test-case-execution-agent(final)`，通过 runner 独立执行全部 final profile（覆盖全部 required 四类 TC：Unit/Integration cases、Integration checks、Static Analysis、Build Verification，以及 `test-plan.md` 映射到四类的回归），由 reducer 生成 summary；只有 `FINAL_PASS`（`latest_attempt_complete: true`、`progress.unverified == 0`、`progress.blocked == 0`）才算通过。
5. `FAIL`/`INCOMPLETE` 时按归属回派：产品行为回同一产品实现代理；测试代码/夹具回 `test-case-impl-agent`；用例/profile/adapter/命令/预期回 `test-case-design-agent`，重新 freeze/lint/hash 并重新唯一 HITL。最多 3 轮；仍失败则 `record-test` 标记 blocked 并停止报告。`BLOCKED` 时区分为用例缺陷（回退设计并重新唯一 HITL）与工程/命令/adapter/profile 缺失（停止）。Lite 不额外新增审批门禁。
6. 命中风险条件（模块边界、跨应用、迁移、公开契约等）时硬停止并建议 Full；不得在 Lite 中继续。

### 4.5 收尾

1. 全部步骤完成、final summary 为 `FINAL_PASS`、`latest_attempt_complete: true`、`progress.unverified == 0`、`progress.blocked == 0`、无范围外改动后，Skill 回填变更记录 §10（含 manifest 哈希、summary SHA-256、`final_result_sha256`）/§11，状态改为「已完成」；Plan 与测试用例文档状态改为「已完成」。
2. Skill 调用 `state-agent record-test` 与 `finalize`；Lite 的 `plan`、`test-cases` 两个 State 全部置 `done`，finalize 用 `state_evidence.py --verify` 校验两个受保护块。
3. 若轻量修复实际需要改变需求/设计语义，必须停止并转 Full；不得以轻量流程完成语义变更。

## 5. 文档路径与关联

| 产物 | 路径 |
| --- | --- |
| Feature 当前有效文档 | `docs/modules/<module>/features/<feature>/{requirements.md, design.md, test-plan.md, api-contract.yaml}` |
| Feature 变更记录 | `docs/modules/<module>/features/<feature>/changes/<NNNN-slug>.md` |
| Feature 变更级功能拆分 / Spec / Plan / 测试用例 / manifest | 与变更记录同目录的 `<NNNN-slug>.features.md`、`<NNNN-slug>.spec.md`、`<NNNN-slug>.plan.md`、`<NNNN-slug>.test-cases.md`、`<NNNN-slug>.test-manifest.json`（features 仅 Full；manifest 随测试用例） |
| 模块设计变更 | `docs/modules/<module>/changes/`；多 Feature 时建立专门变更 Feature |
| 架构变更（需求 + 技术设计） | `docs/architecture/changes/<NNNN-slug>.md` |
| 架构变更功能拆分 / Spec / Plan / 测试用例 / manifest | `docs/architecture/changes/<NNNN-slug>.features.md`、`.spec.md`、`.plan.md`、`.test-cases.md`、`.test-manifest.json`（features 仅 Full） |
| ADR | `docs/architecture/decisions/<NNNN-slug>.md`；已接受 ADR 不得修改，只能新 ADR 取代 |
| State | `.claude/workflow/state/<change-id>/`（仅 `state-agent` 写入） |
| 测试运行证据 | `.claude/workflow/evidence/<change-id>/`（仅 runner 运行时创建；result/log/artifact/summary 不可手改） |

关联规则：

- 每份需求/功能拆分/Spec/设计/Plan/测试用例文档必须有「关联文档」区，双向链接上游、下游与变更记录；独立模式（`invocation_mode: standalone`）的上游关系如实写「未承接（独立模式）」，只链接变更记录、模块/Feature 文档与下游占位，不虚构上游链接。下游尚未创建时标注「待创建」，由后续阶段补齐。
- 上游阶段文档头部标注 `调用模式：<Full 子工作流（承接上游） / 独立（承接上游） / 独立（未承接上游）>` 与 `关联上游：<上游文档路径 或 未承接（独立模式）>`；独立模式（未承接上游）的来源/追踪/覆盖区如实写「不适用（独立模式，来源：用户输入）」并给出用户输入摘要，不得编造 `FR-*`/`AC-*`/`FS-*` 或上游路径。
- Lite Plan 头部「关联上游」与问题分析记录用户选择的上游文件（`upstream_files`，0～N 个，只读引用）与既有文档、变更记录；未选择写「未选择」。`plan.state.md` 的 `source_docs` 记录所选路径（未选择为 `[]`）、`depends_on: []`；所选文件不修改、不回写链接，不视为已批准上游，不要求上游 State/审批。
- 功能拆分文档是变更级上游拆分基线（Full Gate 2），不替代模块/Feature 的当前有效文档；Traceability 为 `FR/AC → FS → Spec 章节/AC-S → 设计 → Plan 步骤/TC`。
- 模块设计变更的 Spec/Plan/测试用例与对应变更记录同目录；涉及多个 Feature 时放入专门变更 Feature。
- 变更记录 §8 链接 Plan（不拆任务、不链接任务文档），§9 链接测试用例文档；§10/§11 由收尾回填。
- 架构变更的 requirements 与 design 落在同一变更记录的不同章节；Spec/Plan/测试用例使用点号后缀，State 与审批仍按阶段分开。
- 不得把历史 `changes/` 文档当作当前有效文档修改；当前有效文档描述最新状态，历史保留在变更记录中。
- `test-plan.md` 是 Feature/模块长期测试策略，由 `tech-agent` 在 Full 设计阶段维护；`test-cases.md` 是本次变更的具体、可执行用例与验收映射。Lite 默认不修改 `test-plan.md`。

## 6. State 契约

### 6.1 目录与文件

```text
.claude/workflow/state/<change-id>/
├── _index.state.md          # 模式、阶段列表、overall_status、next_stage、updated_at
├── requirements.state.md    # full
├── feature.state.md         # full
├── spec.state.md            # full
├── design.state.md          # full
├── plan.state.md            # full + lightweight；含编码实施进度
└── test-cases.state.md      # full + lightweight；含独立验证证据
```

`stage` 只覆盖有文档的阶段：`requirements | feature | spec | design | plan | test-cases`（Full 6 个）；Lite 只用 `plan | test-cases`。编码（`coding`）、验证（`verification`）与收尾（`closure`）是执行阶段，仅出现在 `next_stage`，不创建 State 文件。架构变更的 `features` / `spec` / `plan` / `test-cases` 使用 `.features.md` / `.spec.md` / `.plan.md` / `.test-cases.md` 点号后缀。

`change_id` 是 State 目录名，必须在全仓库内唯一（含类型前缀与序号）；不同 Feature 不得复用同一 `FUNC-CHG-NNNN`，变更记录文件名使用相同序号。分配编号时扫描全部 `docs/**/changes/`。

State 是派生进度视图，可从文档、审批记录与验证证据重建；不得替代变更记录。实施证据写入 `plan.state.md`，测试证据写入 `test-cases.state.md`。

独立模式（`invocation_mode: standalone`）上游阶段（`feature` / `spec` / `design`，以及直接调用的 `requirements`）：仅创建当前阶段 State 并登记到索引 `stages`，`depends_on: []`、`source_docs: []`，备注/状态历史记录「独立模式：未承接上游」。这是合法的部分 Full State：`scan` 不把未创建的其他上游阶段或缺失上游依赖报告为错误，但仍校验已存在字段、状态、索引与本阶段审批；不得调用 `finalize`，也不改变阶段集合、文件结构、frontmatter 字段、状态枚举、`record-approval` 或 `next_stage` 规则。Lite `plan` 的 `source_docs` 可记录用户选择的上游文件路径（0～N，只读），`depends_on` 仍为 `[]`，不要求上游 State/审批。

### 6.2 Frontmatter

```yaml
workflow_mode: full | lightweight
change_id: FUNC-CHG-0002
feature: <module>/<feature 或架构变更标记>
stage: requirements | feature | spec | design | plan | test-cases
status: pending | in_progress | waiting_approval | blocked | done | cancelled
owner_agent: <agent-name>
approval_required: true | false
depends_on: []
source_docs: []
change_record: docs/.../changes/<NNNN-slug>.md
created_at: YYYY-MM-DD
updated_at: YYYY-MM-DD
```

`depends_on` 使用阶段名；`source_docs` 使用上游文档路径（不是阶段名；独立模式上游阶段为 `[]`；Lite `plan` 可为所选只读上游文件路径）。`document` 为当前阶段文档路径。独立模式的 `depends_on: []` 与 `source_docs: []` 属合法取值，不新增字段或枚举。

状态含义：

- `pending`：已登记，尚未开始产出。
- `in_progress`：正在编写、实施或验证。
- `waiting_approval`：草案已就绪，等待人工审批；批准前不得进入下一阶段。
- `blocked`：存在未解决的失败、缺口或冲突。
- `done`：该阶段完成条件全部满足。
- `cancelled`：用户终止或转流程，不计入完成。

审批结果记录在「审批记录」区（时间、审批人、结论、意见），不以 `approved` 作为状态。状态历史 append-only，不覆盖历史条目；同一阶段多轮审批按时间追加，当前有效性以最新结论为准。

### 6.3 Owner 与依赖

| stage | owner_agent |
| --- | --- |
| requirements | `manage-agent` |
| feature | `feature-agent` |
| spec | `spec-agent` |
| design | `tech-agent` |
| plan | `plan-agent` |
| test-cases | `test-case-design-agent` |

`depends_on`：

- Full：requirements→`[]`，feature→`[requirements]`，spec→`[feature]`，design→`[spec]`，plan→`[design]`，test-cases→`[plan]`。
- Full 独立模式上游阶段（`invocation_mode: standalone`，仅当前阶段 State）：`depends_on: []`、`source_docs: []`，备注/历史注明「独立模式：未承接上游」；`scan` 不将其缺上游阶段/依赖视为错误。
- Lite：plan→`[]`，test-cases→`[plan]`；`plan` 的 `source_docs` 可为所选只读上游文件路径（0～N），`depends_on` 仍为 `[]`。

`depends_on` 只校验上游文档存在、必要审批已记录且无阻塞，**不要求上游 State 已 `done`**；各 State 通常在 finalize 前保持 `in_progress`。独立模式上游阶段与 Lite `plan` 的上游文件不适用本条依赖校验（不要求上游 State/审批）。

### 6.4 初始状态与审批

| 模式 | stage | 初始状态 | approval_required |
| --- | --- | --- | --- |
| Full | requirements / feature / spec / design / test-cases | `waiting_approval` | true |
| Full | plan | `in_progress` | false |
| Lite | plan | `in_progress` | false |
| Lite | test-cases | `waiting_approval` | true |

审批通过后，对应 State 从 `waiting_approval` 转为 `in_progress`；finalize 才统一置 `done`。

### 6.5 `next_stage`

`next_stage` 取值：`requirements | feature | spec | design | plan | test-cases | coding | verification | closure | none`。

- Full `record-approval`：requirements→`feature`，feature→`spec`，spec→`design`，design→`plan`，test-cases→`coding`。
- Lite `record-approval`：test-cases→`coding`；Lite 的 Plan 无审批。
- `record-implementation`：`evidence_phase: red`、尚有未完成步骤或存在阻塞→`coding`；`evidence_phase: complete` 且全部步骤完成、每步 red/complete 证据齐备→`verification`；存在失败/越界/指纹不一致/证据缺失→plan 置 `blocked`，`next_stage: coding`。
- `record-test`：PASS→`closure`；FAIL→`coding`；BLOCKED→保持 `verification`（plan 保持当前状态，不因 BLOCKED 清除既有阻塞；或按 Skill 指令暂停）。
- `finalize` 或全部 `cancelled`→`none`。

### 6.6 完成条件

各阶段 State 只有满足条件才能置为 `done`：

1. 对应文档存在、非空、包含必需章节与「关联文档」链接。
2. 需要审批的阶段有最新的人工批准记录。
3. Full requirements/feature/spec/design：范围与上游一致，无未解决阻塞。
4. plan：全部步骤完成；`实施进度` 含每步 summary 路径与 SHA-256、`result_sha256`、产品文件、`RED_OK`/`GREEN_OK` 裁决与 reducer 校验通过的指纹；TEST-EVIDENCE 块由工具生成且 `--verify` 通过；无阻塞。
5. test-cases：final summary 为 `FINAL_PASS`、`latest_attempt_complete: true`、`progress.unverified == 0`、`progress.blocked == 0`；`验证证据` 记录 manifest 哈希、summary 路径/SHA-256、`final_result_sha256` 与验收矩阵；TEST-EVIDENCE 块由工具生成且 `--verify` 通过。
6. 变更记录状态为「已完成」，§10/§11 已回填，§12 引用 State 路径。
7. 无阻塞项；范围外改动已记录并经批准，或不存在。
8. 任一阶段仍为 `pending` 或 `waiting_approval` 时不得 finalize；先完成文档与审批。
9. 独立模式（`invocation_mode: standalone`）创建的部分 Full State（仅单个上游阶段）不得 finalize；`state-agent finalize` 必须返回 `blocked` 并说明需由 `coding-workflow-full` 完成 Full 6 个阶段（Lite 仍需 2 个）。

`state-agent finalize` 统一校验；不得把未验证项标为完成。

### 6.7 收敛规则

- `record-implementation`：只在 `test-cases` 已批准后写入 `plan.state.md`，不写 test-cases 证据。每个步骤分两次：`evidence_phase: red` 只写本步骤 summary/result 哈希与测试指纹，且 summary 中本步骤必须为 `RED_OK`、profile errors 为空，步骤保持 `in_progress`；`evidence_phase: complete` 只接受步骤 `GREEN_OK`、`red_verdict: RED_OK`、`green_verdict: GREEN_OK`、`errors: []`，才能置 `done`。red/green 指纹与时间一致性由 reducer 校验，State 不信任手写指纹。不把实现/红测报告当成独立验证。
- `record-test`：只写 `test-cases.state.md` 并同步 `plan` 的阻塞状态；只消费执行代理的 final summary，接受 `FINAL_PASS / FAIL / BLOCKED`，不得接受 `INCOMPLETE` 为完成；`FINAL_PASS` 要求 `latest_attempt_complete: true`、required 全部通过、无未验证/阻塞项、summary 中 change_id 与 manifest 哈希匹配。
- 受保护块：`plan.state.md` 与 `test-cases.state.md` 的 `TEST-EVIDENCE` 块只由 `state_evidence.py --write` 生成；`state-agent` 不得手改，`finalize` 必须用 `--verify` 校验 current summary SHA-256 与块内记录一致；不匹配或缺失即拒绝完成，不得重新渲染掩盖篡改。
- 验证 FAIL：`state-agent` 把 test-cases 与 plan 标记 `blocked`，记录归属；修复并通过后清除阻塞。BLOCKED 只把 test-cases 置 `blocked`，不清除 plan 既有阻塞。
- `state-agent` 不得自行填写审批记录，不得把 `waiting_approval` 推进为 `in_progress/done`，不得把未验证项标为完成，不得伪造或改写 result/summary/manifest 哈希；State 阶段、文件与动作集合以本节架构定义为准（Full 6 个阶段、Lite 2 个），不得自行新增集合外的阶段、文件或动作；独立模式上游阶段仅创建当前阶段、`depends_on: []`、`source_docs: []`，不调用 `finalize`，不改变 `next_stage`/`finalize` 规则；Lite `plan` 的 `source_docs` 可记录所选上游文件但不创建上游 State/审批；`record-implementation` 只使用 `evidence_phase: red | complete`。

## 7. 测试用例文档要求

测试用例文档是**变更级历史产物**，与 Plan 同目录、双向关联，不替代 Feature 的长期 `test-plan.md`。规则写入本节与模板，不另建独立契约文件；模板见 [test-cases.md 模板](../../.claude/workflow/templates/test-cases.md)。

必须包含：

- 头部：变更编号/名称、模式（Full/Lite）、关联需求/功能拆分（Full）/Spec/设计/Plan/变更记录、文档状态与审批记录引用。
- 测试策略与基础设施现状：按 Unit Test、Integration Test、Static Analysis、Build Verification 四类说明当前真实能力（Vue 仅应用根 `typecheck`/`build`、无应用单测；.NET/Python 无可构建工程时如实说明；`vendor/vben` 测试不算应用测试）；runner/reducer 的职责边界与已注册 adapter 能力；`preconditions` 只作披露（runner 不负责满足）。
- 验收追踪矩阵：FR/AC/FS（Full）/设计章节/Plan 步骤 → 测试用例 → manifest ID/profile；每条验收标准与每个 `FS-*` 至少由四类之一的 TC 覆盖；每个 Plan 步骤至少一个 TC；行为验收只能由 Unit Test 或 Integration Test 覆盖（不得用 Static Analysis/Build Verification 替代）；`docs` 步骤至少一个 `TC-SA-*`；可构建步骤映射 `TC-BV-*`。
- **测试实现映射（测试实施契约）**：Plan 步骤 → TC → 覆盖类型/执行载体（Unit/Integration cases：测试根/测试文件/夹具；Integration checks/Static Analysis/Build Verification：不写文件、单一 `exit-code` 检查、Integration check 写明 `preconditions`）→ 覆盖意图标签 → required/expected → red/green/final profile → adapter/artifact → 受影响回归（映射四类之一 + `regression` 意图）→ runner 指纹覆盖的测试文件（checks-only 可为空）；与 Plan 产品文件所有权分离。
- **Test Manifest**：`<NNNN-slug>.test-manifest.json` 按 schema 记录 manifest 版本、change_id、source/approval、cases/checks（`kind`：case `unit | integration`；check `integration | static_analysis | build_verification`）、owner step、`required_ids`、`expected`（case red `fail | pass`；check red `fail | pass | not_applicable`；green/final 必须 `pass`）、profiles（argv/cwd/adapter/artifact/timeout/retries）、测试文件指纹与 docs。同一 profile 的 required 项 `kind` 必须一致；`junit-xml` / `trx` 仅 cases、`exit-code` 恰好一个 check；每个 `cases[].test_file` 必须被 `fingerprints.include` 按路径模式覆盖（不要求测试文件已存在于磁盘），checks-only manifest 与混合 manifest 中的 checks-only profile 允许空 `fingerprints.include` / 空指纹；指纹采集跳过隐藏目录与构建产物/依赖目录（`bin`、`obj`、`node_modules`、`dist`、`__pycache__`；ARCH-CHG-0011），只覆盖测试源文件。每个代码步骤至少 red + green profile，final profile 覆盖全部 required；四类之外（`manual`、浏览器/E2E、性能等）不得写入且会被 lint 拒绝。写完后由 Skill `freeze/lint/hash`，规范哈希作为 Gate 5 / Lite 唯一 HITL 批准对象。
- 用例总览与详情：TC ID 按四类型编号 `TC-U-*`（Unit Test）、`TC-I-*`（Integration Test）、`TC-SA-*`（Static Analysis）、`TC-BV-*`（Build Verification）；正向/负向/边界/回归/一致性为覆盖意图标签（`functional / negative / boundary / regression / consistency`）；包含 manifest ID、覆盖类型与执行载体、技术栈、目标行为/文件、前置环境、profile、adapter/artifact、`expected`、证据要求。
- 执行顺序与串行安全说明：每个步骤按「测试实现（cases 写测试；checks 只跑 red 基线）→runner red→产品实现→runner green」串行，全部步骤完成后由执行代理运行全部 final profile 做最终独立验证。
- 四类无法覆盖的必需验收/`FS-*`/步骤及原因：设计代理必须返回 `needs_input`，不得进入 Gate 5；不得用人工用例、`UNVERIFIED` 结论或四类之外方式绕过。实现或最终验证阶段发现覆盖缺口时，执行代理记 `BLOCKED` 并路由测试设计或上游。
- 人工确认记录引用：审批结论写入 `test-cases.state.md`，并记录 `manifest_sha256`；Full Gate 5 / Lite 唯一 HITL 同时批准测试实现映射与 manifest，批准后用例、profile/argv/cwd、adapter、artifact、预期结果或测试文件范围实质变化必须重新 freeze/lint/hash 并重新审批。
- 不涉及范围；禁止擅自引入测试框架、依赖、adapter 或工程脚手架。

测试执行只能通过 `.claude/workflow/tools/test-evidence/runner.py`；裁决只能来自 `reducer.py` 的 `evidence-summary.json`。测试文件与夹具只由 `test-case-impl-agent` 编写；产品实现代理不得修改测试、manifest 或证据。若编码或验证发现用例错误、命令不存在、预期结果/覆盖不足、测试根错误或 adapter 不适用，由 Skill 回退 `test-case-design-agent` 修订并重新 freeze/lint/hash 与 Gate 5（Lite 为唯一 HITL）；若为测试代码/夹具缺陷，回退 `test-case-impl-agent` 修复并重新 red；若暴露 Plan/Spec/设计/功能拆分缺口，回退对应代理并按顺序重新审批。工具契约与限制见 [.claude/workflow/tools/test-evidence/README.md](../../.claude/workflow/tools/test-evidence/README.md)。

## 8. 与变更管理的关系

- 所有实质变更必须先有变更记录。Full 由 `manage-agent`、Lite 由 `plan-agent` 使用 [change-record.md 模板](../../.claude/skills/change-management/templates/change-record.md) 创建草案。
- 变更记录是变更事实来源；State 只是进度视图。两者在 §12 与 frontmatter `change_record` 中双向引用。
- 变更记录状态：`待评审 → 已批准 → 进行中 → 已完成`。
  - Full：Gate 1 后「已批准」，Gate 4 后「进行中」，收尾后「已完成」。
  - Lite：Plan 创建后保持「待评审」，测试用例门禁批准后「进行中」，收尾后「已完成」；转 Full 时「已拒绝」。
- 完成后由 Skill 回填 §10/§11；未完成验证不得标记「已完成」。
- 模块设计变更与架构变更仍按 [AGENTS.md](../../AGENTS.md) 第 4 节判断层级，不得用工作流替代变更分类。

## 9. 编码、TDD 与验证

- 每个 Plan 步骤按已批准测试实现映射执行：Unit/Integration `cases[]` 由 `test-case-impl-agent` 在授权测试根写测试/夹具，并通过 `runner.py` 执行 manifest 中本步骤 red profile；Integration `checks[]` / Static Analysis / Build Verification（checks-only，含 `docs` 步骤）不写文件，执行批准的 `exit-code` red profile 记录基线（typecheck / lint / 静态一致性 / 构建 / 集成检查），不得称为 TDD 测试红测。runner 记录运行前后测试文件 SHA-256、锁、日志与 artifact 哈希，`reducer.py` 生成确定性 summary；`state-agent` 以 `evidence_phase: red` 写入 summary/result 哈希与裁决。红测是实施侧证据，不是独立验证。
- 预期初始结果由 manifest 的 `expected` 表达：case red 仅 `fail | pass`（新行为 `fail`，回归/特征化 `pass`）；check red 为 `fail | pass | not_applicable`（red 只记录基线，profile 仍须执行并写入结果）；所有项的 green 与 final 必须为 `pass`。case 红测意外通过或回归意外失败使 summary 判 `RED_INVALID`，不得进入产品实现，按测试设计/测试实现归属修复后重新 red。checks-only 步骤无测试文件，指纹为空/`N/A`。
- 产品实现代理只写 Plan 授权的产品文件；不得创建/修改测试文件、夹具、快照、测试配置、manifest、依赖或锁文件，不得执行 runner 作为正式证据。可运行构建/typecheck 自检，但自检不是正式测试证据。
- `test-case-execution-agent` 执行步骤绿测（`phase: green`）与最终独立验证（`phase: final`）：只通过 runner 执行已批准 profile，再用 reducer 生成 summary；不接受直接命令、手写哈希或自报 PASS。`GREEN_OK` 要求步骤 red/green 指纹与时间一致（checks-only 无指纹）；`FINAL_PASS` 要求 `latest_attempt_complete: true`、required 四类全部通过且 `progress.unverified == 0`、`progress.blocked == 0`。summary 缺失或最新尝试未完成即 `BLOCKED`，指纹不一致即 `FAIL`；Integration check 的 `preconditions` 不满足即 `BLOCKED`。
- runner 是唯一测试执行入口：`argv` 以 `shell=False` 执行，只允许 manifest 中已批准的命令与 cwd，artifact 必须位于证据目录内；`preconditions` 只作披露，runner 不满足环境前提。
- 不得引入测试框架、工程脚手架、adapter 或新依赖；确需引入时必须在上游阶段列为范围并重新审批（Lite 命中该条件直接停止并转 Full）。测试实现代理不得通过 `package.json`、锁文件或配置新增框架。
- 前端：在应用根目录执行 `corepack pnpm typecheck`（可映射 `TC-SA-*`）、`corepack pnpm build`（可映射 `TC-BV-*`）；当前无应用单元测试框架，不得虚构 `TC-U-*`/`TC-I-*` cases、`pnpm test` 或组件测试；行为验收无可用 Unit/Integration 设施时测试设计返回 `needs_input`，无真实可执行 Integration check 时不得用静态/构建检查替代。禁止修改 `vendor/vben`（除非 Plan 明确授权并遵循 VENDOR.md 约定）；`vendor/vben` 的测试不算应用测试。
- .NET：遵循 `aspnet-core/AGENTS.md`（完善前遵循根 AGENTS.md）与 ABP 模块化约定；仅在存在 solution/project 时执行 `dotnet build`，否则如实报告无法验证。当前无可构建工程，`dotnet test` 不可用。
- Python：限定 `fast-api/knowledgebase/`，遵循 FastAPI 与 API 契约；仅在存在项目配置与测试基础设施时执行验证，否则如实报告；当前目录为空，不得假设 pytest 可用。
- `test-case-execution-agent` 只读独立验证，不修改代码、测试、manifest、result 或 summary；证据不足、profile 未执行、指纹不一致或范围不符时判 FAIL/BLOCKED，不得推断通过。
- `test-case-design-agent` 不执行命令；其声明的 `argv` 必须通过阅读 README/脚本确认存在。`test-case-impl-agent` 与执行代理的 Bash 仅限 `runner.py`、`reducer.py` 与只读查看证据；不得直接运行测试/构建命令或手工计算指纹作为证据。

## 10. 人工审批与风险升级

### 10.1 Full

- Gate 1 需求、Gate 2 功能拆分、Gate 3 Spec、Gate 4 技术设计、Gate 5 测试用例必须由主对话使用 `AskUserQuestion` 完成；子代理只提交问题和审批摘要。Gate 1～4 由上游工作流 Skill 在主对话执行（Full 调用时作为子工作流；用户直接调用时由该 Skill 自身执行），Full 通过统一交接摘要校验审批结果。
- 审批选项固定包含「批准并继续 / 需要修改 / 暂停」（用户直接调用上游 Skill 时为「批准本阶段文档 / 需要修改 / 暂停」）；修改后重新产出并再次审批。
- Plan 无人工门禁。
- 任何审批结论必须同步到 State 审批记录与对应文档状态；不得以「用户之前同意过」替代本次明确批准。
- 上游实质变化使下游旧批准失效：需求→功能拆分/Spec/设计/测试用例；功能拆分→Spec/设计/测试用例；Spec→设计/测试用例；设计→测试用例；Plan 实质变化→测试用例。必须按顺序重新审批。Plan 本身无审批，重做时保持 `plan` State `in_progress` 并重跑 `plan-agent`；完成判定以当前 Plan 步骤为准。跨阶段失效级联由 `coding-workflow-full` 负责（上游子工作流只报告 `stale_downstream` 并提示用户直接调用时自行重跑下游 Skill，不自动改写下游文档/State）。
- Gate 5 同时批准测试用例文档中的测试实现映射与 `test-manifest.json` 的规范 `manifest_sha256`（测试根/文件/夹具、profile/argv/cwd、adapter/artifact、required/expected、指纹范围）；测试实现、red、green 与最终验证不新增人工门禁。审批后 manifest 实质变化必须重新 freeze/lint/hash 并重新 Gate 5。
- 失败升级可使用 `AskUserQuestion` 让用户选择继续修复、调整设计或终止。

### 10.2 Lite

- 唯一人工门禁是测试用例确认（同时确认测试实现映射与 `manifest_sha256`），选项包括「批准测试用例，进入编码 / 需要修改 / 转完整流程 / 暂停」。
- 不设 Spec 门禁、Plan 风险审批；Plan 阶段命中风险条件必须硬停止并建议 Full，不允许「接受风险继续」。
- 测试用例是 Lite 唯一可承载剩余风险与基础设施限制披露的决策点；用户选择继续不代表风险条件被豁免。
- 升级 Full 时轻量变更记录标记「已拒绝」，未完成 State 取消，新流程使用新变更编号。

## 11. 失败、重试与恢复

- 修复轮次：每个失败项最多 3 轮；同一失败重复 2 次时提前升级（Full 由用户裁决；Lite 停止并报告）。
- 越界改动、缺失验证命令、无法复现、设计缺口、用例缺陷均视为阻塞，先返回问题，不得继续推进。
- 恢复：Skill 启动时扫描 `.claude/workflow/state/`，读取 `_index.state.md`；若存在未完成变更，向用户确认是继续已有变更还是新建。继续时调用 `state-agent action: scan`，按 `next_stage` 与各阶段状态恢复：
  - 文档阶段（`requirements | feature | spec | design | plan | test-cases`）：文档缺失或不完整时重跑对应阶段——上游 `requirements` / `feature` / `spec` / `design` 必须调用对应上游工作流 Skill（`requirements-workflow` / `feature-workflow` / `spec-workflow` / `design-workflow`，传 `invocation_mode: chained`、`caller: full`、已有文档/State 与恢复上下文），`plan` 调用 `plan-agent`，`test-cases` 调用 `test-case-design-agent`；不得绕过上游 Skill 直接调用上游代理。`waiting_approval` 时按 Gate 1–5 重新审批（上游阶段重新调用对应子工作流展示并记录审批），Lite 的 `waiting_approval` 只可能出现在 test-cases，重新展示唯一 HITL；Lite 的 `plan` State 为 `in_progress` 时从 `plan.state.md` 的 `source_docs` 恢复用户选择的上游文件（只读；为空/未记录视为未选择），Plan 已就绪则继续测试用例，否则带保留的 `upstream_files` 重跑 `plan-agent`（不重复询问，除非用户要求更改）。Plan 已完成但测试用例未创建时，从测试用例阶段继续。
  - `coding`：按 Plan 串行重跑未完成步骤；读取 plan State 的 summary/result 哈希与 red/green 裁决，续跑「测试实现→runner red→产品实现→runner green」；缺少 `RED_OK` 证据、summary/result 哈希不匹配或只有产品代码无证据时，从测试实现重做。已有证据需由 reducer 重新核对指纹与时间。
  - `verification`：重新调用 `test-case-execution-agent`（`phase: final`），通过 runner 重新执行全部 final profile 并生成新 summary；不得沿用旧 result。
  - `closure`：执行收尾与 finalize；finalize 用 `state_evidence.py --verify` 校验受保护块，失败时补齐证据而非手改。
  - `overall_status: blocked` 或阶段状态为 `blocked`：先处理阻塞；越界风险按升级规则处理。
- 会话并发：当前不做硬锁；若 State 的 `updated_at` 与当前文档明显不一致，或疑似另一会话在运行，先询问用户，不得覆盖。
- 新建/修改的 Skill 与 Agent 需要新会话才能加载；静态校验通过不等于加载成功。

## 12. 完成定义

一次工作流只有同时满足以下条件才算完成：

- Full：`requirements`、`feature`、`spec`、`design`、`plan`、`test-cases` 六个 State 均为 `done`；Lite：`plan`、`test-cases` 两个 State 均为 `done`。
- `_index.state.md` 的 `overall_status` 为 `done`，`next_stage` 为 `none`。
- 变更记录为「已完成」，§10/§11 已回填，§12 引用 State 路径。
- 最终 `evidence-summary.json` 为 `FINAL_PASS`、`latest_attempt_complete: true`、required 全部通过、`progress.unverified == 0`、`progress.blocked == 0`；变更记录 §10 记录 `manifest_sha256`、summary SHA-256 与 `final_result_sha256`。
- `plan.state.md` 与 `test-cases.state.md` 的 TEST-EVIDENCE 受保护块由工具生成，且 `state_evidence.py --verify` 通过。
- 当前有效文档已同步，未涉及范围未被突破。
- 无 `blocked` 项或未批准的偏差。

## 13. 已知限制

- 前端暂无应用单元测试框架；当前仅可设计 `TC-SA-*`（typecheck）与 `TC-BV-*`（build）检查或真实可运行的 Integration check，由测试实现代理通过 runner 执行红基线（不写测试文件），不称为 TDD 测试红测；行为验收缺少 Unit/Integration 设施且需新增框架/工程时返回 `needs_input` / `BLOCKED`。
- .NET 与 Python 目录当前无可构建工程，相关必需步骤会如实在验证阶段记 `BLOCKED`；行为验收缺 Unit/Integration 设施且需新增工程时设计返回 `needs_input`，不得为测试实现新增工程。
- 仓库未初始化 Git，无法基于 diff 做自动范围审计；依赖 Plan/测试用例映射、代理文件清单、runner 指纹与执行代理只读核对。
- 测试指纹与哈希只能证明测试文件、manifest、result/summary 未被事后改动，不能证明测试质量或命令语义；测试有效性仍由设计评审、执行代理与人工 Gate 5（Lite 唯一 HITL）保障。哈希无签名，无法防御拥有仓库写权限者的系统性伪造。
- 不存在手工用例或 `UNVERIFIED` 结论；四类无法覆盖的必需验收应在测试设计阶段返回 `needs_input`，实现/最终验证阶段发现覆盖缺口记 `BLOCKED` 并阻止 finalize。runner 不负责满足 `preconditions`（如服务已启动、环境变量），只按 manifest 披露执行；不满足时执行代理判 `BLOCKED`。
- 测试类型封闭为 Unit Test、Integration Test、Static Analysis、Build Verification 四类；当前 adapter 为 `junit-xml`、`trx`（cases）与 `exit-code`（checks，恰好一个 check）；浏览器/E2E、性能、覆盖率、视觉、可访问性、安全渗透等四类之外的测试不在流程范围内，需后续经架构变更决策，不得在变更中临时引入。
- runner 不提供逐用例实时进度或事件总线；状态只在运行结束后的 result/summary 中体现。
- 多代理调用增加 token 成本；默认串行、按步骤切片、限制重试。
- 跨会话并发没有硬锁，恢复时需人工确认。
- 编码中途中断时，步骤可能只完成 red checkpoint；恢复时按 Plan、red checkpoint 与最近绿测证据续跑，不得跳过红测或绿测。产品文件可能在中断时缺少测试证据，需重新执行对应步骤验证。
- Lite 无 Plan 门禁，适用性完全依赖预检与 `plan-agent` 硬停止；发现误判必须立即停止并转 Full。
- 新建/修改的 Skill/Agent 需新会话加载；本次交付未做新会话发现冒烟。
- 上游四个工作流 Skill 作为 `coding-workflow-full` 子工作流的嵌套 `Skill` 加载未在新会话中验证，仅做静态校验与纸面走查；若运行环境不支持嵌套加载，按 §3.0 回退原则在主对话执行同一生命周期并披露。
- 独立模式（`invocation_mode: standalone`）上游阶段只创建当前阶段 State，属合法部分 Full State，不单独 finalize；需由 `coding-workflow-full` 完成 Full 6 个阶段（Lite 2 个）。用户直接调用上游 Skill 时审批后停止，不自动串联下游，也不自动级联重置下游文档/State（仅报告 `stale_downstream`）。
- Lite 上游文件为只读参考，非已批准上游，不创建上游 State/审批、不回写链接；其内容若显示越界仍硬停止升级 Full。

## 14. 文件索引

- 完整流程入口：[../../.claude/skills/coding-workflow-full/SKILL.md](../../.claude/skills/coding-workflow-full/SKILL.md)
- 轻量流程入口：[../../.claude/skills/coding-workflow-lightweight/SKILL.md](../../.claude/skills/coding-workflow-lightweight/SKILL.md)
- 需求工作流 Skill（Gate 1）：[../../.claude/skills/requirements-workflow/SKILL.md](../../.claude/skills/requirements-workflow/SKILL.md)
- 功能拆分工作流 Skill（Gate 2）：[../../.claude/skills/feature-workflow/SKILL.md](../../.claude/skills/feature-workflow/SKILL.md)
- Spec 工作流 Skill（Gate 3）：[../../.claude/skills/spec-workflow/SKILL.md](../../.claude/skills/spec-workflow/SKILL.md)
- 技术设计工作流 Skill（Gate 4）：[../../.claude/skills/design-workflow/SKILL.md](../../.claude/skills/design-workflow/SKILL.md)
- Plan 契约：[plan-contract.md](plan-contract.md)
- Plan 模板：[../../.claude/workflow/templates/plan.md](../../.claude/workflow/templates/plan.md)
- 功能拆分模板：[../../.claude/workflow/templates/features.md](../../.claude/workflow/templates/features.md)
- Spec 模板：[../../.claude/workflow/templates/spec.md](../../.claude/workflow/templates/spec.md)
- 测试用例模板：[../../.claude/workflow/templates/test-cases.md](../../.claude/workflow/templates/test-cases.md)
- State 模板：[../../.claude/workflow/templates/state-file.md](../../.claude/workflow/templates/state-file.md)
- 测试设计阶段 Skill：[../../.claude/skills/test-case-design/SKILL.md](../../.claude/skills/test-case-design/SKILL.md)（简版，待完善）
- 测试实现阶段 Skill：[../../.claude/skills/test-case-impl/SKILL.md](../../.claude/skills/test-case-impl/SKILL.md)（简版，待完善）
- 测试执行阶段 Skill：[../../.claude/skills/test-case-execution/SKILL.md](../../.claude/skills/test-case-execution/SKILL.md)（简版，待完善）
- 测试证据工具：[../../.claude/workflow/tools/test-evidence/README.md](../../.claude/workflow/tools/test-evidence/README.md)
- 测试 manifest schema：[../../.claude/workflow/schemas/test-manifest.schema.json](../../.claude/workflow/schemas/test-manifest.schema.json)
- 测试 result schema：[../../.claude/workflow/schemas/test-run-result.schema.json](../../.claude/workflow/schemas/test-run-result.schema.json)
- 变更管理：[change-management.md](change-management.md)
- 代理目录：[../../.claude/agents/](../../.claude/agents/)
