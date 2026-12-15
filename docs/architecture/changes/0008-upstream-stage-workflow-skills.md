# 上游阶段独立为工作流 Skill 与 Full 子工作流编排

> 变更编号：ARCH-CHG-0008
> 状态：已完成（2026-12-15 设计获人工「审阅通过」，T1–T5 实施并完成静态审计与纸面走查）
> 设计范围：把 Full 上游四个阶段（需求、功能拆分、Spec、技术设计）改为可独立调用的工作流 Skill；每个 Skill 支持「承接上游（选择上游产出文档，已存在则覆盖）」与「不承接上游（直接输出文档）」两种执行方式；`coding-workflow-full` 以引入子工作流的方式串起完整流程；`coding-workflow-lightweight` 启动时也询问用户是否选择上游文件。
> 前提约束：保留 ARCH-CHG-0004/0005/0006/0007 建立的三个测试代理与工具链、Full 五道门禁 / Lite 唯一 HITL、Full 6 / Lite 2 个 State、按 Plan 步骤串行 TDD、runner 唯一执行、reducer 裁决与 `TEST-EVIDENCE` 受保护区块。

## 1. 基本信息

- 变更编号：ARCH-CHG-0008
- 变更名称：上游阶段独立为工作流 Skill 与 Full 子工作流编排
- 变更类型：架构变更（AI 编码工作流 / 阶段 Skill 边界与 Full 编排方式）
- 当前状态：已完成（2026-12-15 设计获人工审阅通过，T1–T5 实施并完成静态审计、工具回归测试与纸面走查；运行态未验证限制见 §10.3）
- 审批记录：2026-12-15 用户在主对话回复「审阅通过」，批准本设计及 §待确认决策的全部推荐方案，授权实施 T1–T5。
- 创建时间：2026-12-15
- 关联变更：
  - ARCH-CHG-0005：建立 Full 五道人工门禁、六个 State 与功能拆分；本次把四个上游阶段从 Full Skill 内部步骤抽离为独立子工作流 Skill。
  - ARCH-CHG-0006 / ARCH-CHG-0007：测试证据工具链与四类测试契约；本次不改变测试代理、manifest/runner/reducer、模板测试字段与 Plan 契约。
  - ARCH-CHG-0004：三测试代理与红绿循环；不变。
- 关联架构决策（ADR）：无。本变更不新增 ADR，不修改既有 ADR。
- 备注：设计已于 2026-12-15 获人工「审阅通过」，按本节及 §待确认决策推荐方案实施；实施结果与验证见 §10/§11。

## 2. 变更背景与原因

### 2.1 现状

当前上游四个阶段（需求 `manage-agent`、功能拆分 `feature-agent`、Spec `spec-agent`、技术设计 `tech-agent`）的调用参数、结果校验、文档关联、State 创建与人工门禁流程都直接写在 `.claude/skills/coding-workflow-full/SKILL.md` 的阶段 1～4 中：

- 用户无法单独调用某个上游阶段的工作流；只能运行整个 Full 流程，或在无 Skill 编排的情况下直接调用单个 Agent（缺少 State、门禁与标准交接）。
- 上游阶段逻辑与 Full 编排强耦合，阶段规则修改需要改动 500 余行的 Full Skill。
- 文档之间只在完整 Full 流程推进时由 Full Skill 补齐关联；独立产出或覆盖已有上游文档时缺少统一契约。

### 2.2 新工作流要求（图 #7）

- 上游四个节点（绿框：manage agent、feature agent、Spec agent、Architecture / Technical Design agent）各自成为一个**单独的工作流 Skill**。
- 每个独立 Skill 执行时有**两种方式**：
  1. **承接上游**：要求用户选择上游的产出文档，再产出自己的文档；目标文档已存在则覆盖。
  2. **不承接上游**：直接输出文档。
- `Full Mode Skill` 以**引入子工作流**的方式执行完整流程；`Lightweight Mode Skill` 仍以自然语言进入 Plan，但启动时同样询问用户是否选择上游文件（2026-12-15 补充确认）。
- 每份产出文档通过 `state-agent` 形成 State 文件；文档内部建立上游/下游/变更记录关联；最终目标为「所有 State 完成」。
- Plan、测试用例、编码/TDD 节点不在绿框内，留在 Full / Lite Skill 中编排，不拆为独立 Skill；Lite 不引入四个上游子工作流 Skill。

### 2.3 设计目标

- 四个上游阶段成为职责单一、可单独调用、也可被 Full 复用的工作流 Skill；阶段规则有唯一来源，Full Skill 不再重复维护阶段 1～4 细节。
- 明确两种独立执行方式的输入来源、目标路径、关联维护、覆盖语义、审批与 State 行为。
- Full Skill 只做全局编排（预检、子工作流串行调用、跨阶段回退与失效链、下游 Plan→测试→编码→验证→收尾、finalize），保持五道门禁与六个 State 的既有契约。
- 不改变测试证据工具链、Lite 的唯一门禁/2 个 State/硬停止语义、产品/测试实施契约与模块边界；Lite 仅新增可选上游文件询问作为 Plan 输入参考。

## 3. 变更内容

### 3.1 新增四个独立工作流 Skill

在 `.claude/skills/` 下新增四个用户可调用（`/<name>`）的工作流 Skill，每个封装「阶段 Agent 调用 → 产出校验 → 文档关联 → State 创建/更新 → 人工门禁 → 审批记录 → 摘要返回」的完整单阶段生命周期：

| Skill（拟定名） | 阶段 | 调用的 Agent | 产出 | 门禁 | 对应 State |
| --- | --- | --- | --- | --- | --- |
| `requirements-workflow` | 需求 | `manage-agent` | `requirements.md`（架构变更为变更记录需求章节）+ 变更记录草案 | Gate 1 | `requirements.state.md` |
| `feature-workflow` | 功能拆分 | `feature-agent` | 变更级 `<NNNN-slug>.features.md`（`FS-*`） | Gate 2 | `feature.state.md` |
| `spec-workflow` | Spec | `spec-agent` | 变更级 `<NNNN-slug>.spec.md` | Gate 3 | `spec.state.md` |
| `design-workflow` | 技术设计 | `tech-agent` | Feature `design.md` 或架构变更设计章节、`api-contract.yaml`、`test-plan.md`、必要 ADR | Gate 4 | `design.state.md` |

- 四个 Skill 均为主对话编排型 Skill（非内部阶段参考），通过 `Skill` 工具被用户直接调用或被 `coding-workflow-full` 作为子工作流调用。
- 子代理边界不变：子代理仍不能向用户提问、不能审批、不能再派生代理；人工交互与 `AskUserQuestion` 只在主对话（由子工作流 Skill 执行）。State 仍只由 `state-agent` 写入。

### 3.2 两种执行方式与入口判定

每个上游 Skill 有一个统一的 `invocation_mode` 参数：`chained`（承接上游/由 Full 传入）或 `standalone`（独立调用）。

- **由 Full 子工作流调用**：Full 显式传入 `invocation_mode: chained` 与已批准上游路径，不再询问用户选择模式。
- **用户直接调用**：Skill 启动时用 `AskUserQuestion` 选择执行方式（`requirements-workflow` 无上游文档，见下文）：
  - **承接上游**：要求用户选择上游产出文档；沿文档内部关联链读取更上游文档；校验文档存在、非空且状态「已批准」；从上游文档/变更记录推导 `change_id`、变更记录、目标文档路径。
  - **不承接上游**：不选择也不要求上游产出文档，直接基于用户提供的自然语言上下文与仓库现有文档产出本阶段文档。
- **Lite 的独立询问**：`coding-workflow-lightweight` 不调用上游子工作流，但在适用性预检后、调用 `plan-agent` 前用 `AskUserQuestion` 询问用户是否选择上游文件（可选）；规则见 §3.5.1。

阶段差异：

- `requirements-workflow` 没有上游文档：无论独立调用还是 Full 调用，均从自然语言需求开始（Full 可传升级信息、建议变更编号等）。独立调用不需要在两种模式间选择；`manage-agent` 负责分配编号并创建变更记录草案。
- `feature-workflow` / `spec-workflow` / `design-workflow`：用户直接调用时提供「承接上游 / 不承接上游」二选一；Full 调用时固定走承接上游。

### 3.3 `invocation_mode: chained`（承接上游）契约

1. **上游选择**：用户通过 `AskUserQuestion` 或显式提供路径选择直接上游产出文档（feature←requirements 或架构变更记录需求章节；spec←features 文档；design←spec 文档）。Skill 沿「关联文档」读取更上游链（如 spec 需读取 features 对应的 requirements）。选择存在歧义时要求用户确认。
2. **前置校验**：上游文档必须存在、非空且状态为「已批准」；对应上游 State 已有有效审批记录（若缺失/未批准，返回 `needs_input`/`blocked`，提示先完成上游 Skill 的审批，不在本 Skill 内绕过门禁）。变更记录必须存在。
3. **调用阶段 Agent**：传入 `invocation_mode: chained`、上游文档路径、变更记录、State 路径、人工意见（如有），由 Agent 按现有上游规则产出文档（状态「待批准」）。
4. **目标文档已存在则覆盖**：
   - 生成前检测目标路径是否已存在；若存在，用 `AskUserQuestion` 明确提示「将覆盖已有文档并重置本阶段审批/State」，用户确认后执行；用户取消则结束，不改写任何文件。
   - 覆盖后目标文档状态重置为「待批准」；由 `state-agent` 将本阶段 State 重置为 `waiting_approval`（保留历史审批与状态历史，不删除）；旧批准视为历史无效。
   - 不自动删除或改写下游文档；检查同一变更已存在的下游文档/State，返回 `stale_downstream` 列表并提示必须重新运行下游 Skill（Full 模式由 Full 按失效链级联处理，见 §3.6）。
5. **关联维护**：更新新文档「关联文档」指向上游/变更记录/下游（待创建）；仅在「关联文档」表向上游文档补回新文档链接，不改写上游规范性内容；在变更记录 §12（或约定的关联节）记录当前文档路径。
6. **State 与人工门禁**：
   - 调用 `state-agent action: create`，`stage` 为对应阶段、`status: waiting_approval`、`approval_required: true`、`document` 为目标文档、`source_docs` 为上游路径（含链上文档）、`change_record` 为变更记录。
   - 展示 `approval_summary`，用 `AskUserQuestion` 给出「批准本阶段（Full 中继续下一阶段）/ 需要修改 / 暂停」；批准选项在独立模式下为「批准本阶段文档」。
   - 批准：调用 `state-agent action: record-approval`；将文档状态改为「已批准」；按既有规则更新变更记录状态（requirements 批准后改「已批准」，design 批准后改「进行中」，feature/spec 保持当前状态）。
   - 需要修改：把意见回传阶段 Agent 修订并重新走本门禁；暂停：保持 `waiting_approval` 并结束。
7. Skill 在当前阶段审批完成后**停止并返回交接摘要**；是否继续下一阶段由 Full 决定或用户另行调用下游 Skill，独立模式不自动串联其他 Skill。

### 3.4 `invocation_mode: standalone`（不承接上游）契约

适用于用户直接调用 `feature-workflow` / `spec-workflow` / `design-workflow` 并选择「不承接上游」：

1. **上下文收集**：通过 `AskUserQuestion` 收集最小必要上下文：变更编号/已有变更记录路径、模块/Feature（或架构变更标记）、变更目标与约束的自然语言说明。**变更记录必须已存在**（可由 `requirements-workflow` 生成或用户提供）；缺失时返回 `needs_input` 并建议先创建/选择变更记录，不自行创建变更记录、不猜测编号。目标文档路径按变更记录同目录与阶段后缀（或所选模块/Feature 现有设计文档）确定，需向用户确认。
2. **不要求上游文档**：不读取、不链接、不验证上游阶段文档；不检查上游 State 审批。上游关系在文档头部/关联文档中明确写「上游：未承接（独立模式）」并说明原因，不虚构 `FR-*`/`AC-*`/`FS-*` 或上游路径。
3. **调用阶段 Agent**：传入 `invocation_mode: standalone` 与用户提供的上下文、变更记录、模块/Feature 文档；Agent 按现有职责与模板结构产出文档，但放宽上游文档前置校验（见 §3.7）。模板中原本要求上游编号的追踪/覆盖区在独立模式下如实标注「不适用（独立模式）」并记录用户输入来源，不得伪造编号或覆盖关系。
4. **目标文档覆盖、关联、State、门禁**：覆盖确认与重置、State 创建/审批、人工门禁流程与 §3.3 第 4～6 步一致；`source_docs: []`（未承接上游），`depends_on: []`，State 历史/备注记录「独立模式：未承接上游」；文档仅关联变更记录、模块/Feature 文档与下游占位（无上游链接）。覆盖已有文档同样重置本阶段审批/State 并列出受影响下游。
5. 审批完成后停止并返回摘要；不自动触发其他阶段 Skill。

### 3.5 Full Skill 以子工作流方式编排

`.claude/skills/coding-workflow-full/SKILL.md` 调整为全局编排者，阶段 1～4 的细节移入四个子工作流 Skill：

```text
coding-workflow-full
  ├─ 预检 / 模式与变更层级确认 / State 恢复扫描
  ├─ 引入子工作流 requirements-workflow（chained）
  │     └─ Gate 1（子工作流内完成，返回交接摘要）
  ├─ 引入子工作流 feature-workflow（chained）
  │     └─ Gate 2
  ├─ 引入子工作流 spec-workflow（chained）
  │     └─ Gate 3
  ├─ 引入子工作流 design-workflow（chained）
  │     └─ Gate 4
  ├─ Plan（plan-agent）→ test-cases（test-case-design-agent + manifest freeze/lint/hash）→ Gate 5
  ├─ 编码（逐步骤 test-case-impl-agent red → 产品代理 → test-case-execution-agent green）
  ├─ 独立验证（test-case-execution-agent final）
  └─ 收尾（变更记录 §10/§11、state-agent record-test / finalize；6 个 State 全部 done）
```

- **调用方式**：Full Skill 在主对话通过 `Skill` 工具加载对应子工作流 Skill，并传入统一调用上下文（见 §3.6）；子 Skill 执行本阶段完整生命周期后返回交接摘要。不在 Full Skill 内重复写子阶段的 Agent 参数、校验清单与门禁步骤。
- **全局职责保留在 Full**：
  - 预检（读取规则、扫描 State、模式选择、从 Lite 升级的信息）；
  - 五道门禁的顺序与跨阶段失效/回退链（需求→功能拆分→Spec→设计；后者发现上游缺口时回退对应子工作流并按链重置下游 State/审批）；
  - Plan、测试用例、编码、验证、收尾各阶段与工具链调用；
  - State 恢复：`next_stage` 为 `requirements | feature | spec | design` 时调用对应子工作流（`chained`，传入已有文档/State 与恢复上下文）继续或重新展示待审批；其余阶段流程不变；
  - 最终「所有 State 完成」由 `state-agent finalize` 判定，规则不变。
- **子工作流失败/暂停处理**：子工作流返回 `waiting_approval`（用户暂停）或 `blocked/failed` 时 Full 停止并报告；返回 `needs_input` 若指向更上游缺口，Full 按失效链调用对应上游子工作流修订并重新审批，再重新调用当前子工作流；不得绕过 Gate。
- 阶段 5～9 不做子工作流拆分（保持原样）。

### 3.5.1 Lightweight 的可选上游文件选择

`coding-workflow-lightweight` 在适用性预检通过后、调用 `plan-agent` 前，用 `AskUserQuestion` 询问用户是否选择上游文件：

1. **选项**：
   - 「选择上游文件」：用户提供一个或多个仓库内已存在的上游文档路径（如 `requirements.md`、`design.md`、`test-plan.md`、相关变更记录，或独立工作流已产出的既有文档）；可多选或由用户填写路径。
   - 「不选择，直接按自然语言进入 Plan」：保持现有 Lite 路径，不引用上游文件。
   - 若用户已在请求中显式给出上游路径，仍确认使用这些路径，不静默忽略。
2. **校验与读取**：所选文件必须存在、非空且可读；缺失/为空时返回 `needs_input` 并请用户重选，不猜测路径、不创建或修改上游文件、不要求上游审批状态。
3. **传递与记录**：
   - 将所选路径作为 `upstream_files`（可选，0～N 个）传给 `plan-agent`；`plan-agent` 的 Plan 头部「关联上游」与缺陷/影响分析引用所选文件及其约束（只读，不改写所选文档），并记录来源路径；
   - `plan.state.md` 的 `source_docs` 填所选上游文件路径（未选择时为 `[]`），`depends_on` 仍为 `[]`；不创建上游阶段 State，不修改变更记录状态映射与 `next_stage` 规则；
   - 不自动向所选上游文档回写链接或修改其规范性内容；仅在 Plan 中建立只读引用。
4. **边界不变**：
   - Lite 仍只有 `plan` 与 `test-cases` 两个 State、唯一人工门禁（测试用例）与现有适用性硬检查；不引入四个上游子工作流 Skill、不引入 Gate 1～4、不引入功能拆分/Spec 文档。
   - 所选上游文件若显示需要新功能、功能拆分/功能扩张、跨模块/跨应用、架构/ADR、公开契约/数据结构/权限行为变化、数据库迁移、新依赖/测试框架/工程等，仍按现有规则**硬停止**并建议以新变更编号升级 `coding-workflow-full`；不得因选择了上游文件而放宽 Lite 范围。
   - 所选上游文件仅供 Plan 参考，不使其成为已批准上游阶段的替身；需要新上游文档时停止并建议 Full 或独立调用上游 Skill，不在 Lite 内自动生成。

### 3.6 子工作流统一调用/交接契约

每个子工作流 Skill 接受：

- `invocation_mode`: `chained | standalone`
- `caller`: `full | user`
- 上下文：仓库根、`change_id`（requirements 可由 Agent 分配）、变更层级、模块/Feature、用户输入原文、上游文档路径列表（`chained` 必填，`standalone` 为空）、变更记录路径、已有 State 路径、人工意见/修订意见（如有）

返回统一交接摘要（写入主对话输出，供 Full 校验与后续阶段使用）：

- `status`: `success | waiting_approval | needs_input | blocked | failed`（`success` 表示本阶段文档已产出、已获人工批准且审批记录已写入 State；用户暂停/需要后续等待时返回 `waiting_approval`）
- `invocation_mode`、`caller`、`change_id`、`stage`
- `files_written / files_modified`、`document_path`、`document_paths`（design 可能含 api-contract/test-plan/ADR）、`document_status`
- `state_path`、`state_status`、`approval`（批准/修改/暂停结论与审批人）、`gate`
- `overwritten`、`stale_downstream`（覆盖已有文档时受影响的同变更下游文档/State 路径）
- `questions`、`risks`、`next_actions`、`approval_summary`

Full 在调用每个子工作流后必须校验：`status == success`、`state_status` 为已记录审批（非 `waiting_approval`）、`document_status == 已批准`，然后才进入下一子工作流；否则停止/回退。子工作流返回的 `change_id`、`document_path` 等作为下游调用的上游路径。

### 3.7 上游 Agent 与 `state-agent` 适配

- `manage-agent`：调用来源描述由「`coding-workflow-full` 在需求阶段调用」改为「由 `requirements-workflow` 调用（Full 子工作流或独立调用）」；职责、输入、模板、禁止项不变。
- `feature-agent`、`spec-agent`、`tech-agent`：
  - 调用来源描述改为对应子工作流 Skill；
  - 输入契约新增 `invocation_mode: chained | standalone`；
  - `chained`：保留全部现有上游审批检查与缺口回退规则（需求/功能拆分/Spec 必须先批准）；
  - `standalone`：不要求上游文档与上游审批，只要求变更记录、模块/Feature、用户上下文；文档必须显式标注「上游：未承接（独立模式）」，追踪/覆盖区如实写「不适用（独立模式）」并列出用户输入来源，不得伪造上游编号或路径；其余写边界、模板章节、不自行批准、不修改 State/历史记录等约束不变。
- `state-agent`：
  - 调用来源描述补充四个上游工作流 Skill；
  - 不改变 State 阶段集合、文件结构、frontmatter 字段与状态枚举；上游阶段 State 仍使用 `workflow_mode: full` 的阶段文件；
  - `create` 支持 `invocation_mode`（或等价的 `standalone: true` 输入）：独立模式未承接上游时允许 `depends_on: []`、`source_docs: []`，并只创建当前阶段 State；历史/备注写明「独立模式：未承接上游」；`scan` 不对独立模式的空上游依赖误报；`record-approval` 行为与 `next_stage` 规则不变；独立模式不调用 `finalize`。
  - 不改变审批必须来自用户、`TEST-EVIDENCE` 与 finalize 规则。
- `plan-agent`：职责与 Full 接口不变；Lite 调用时新增可选输入 `upstream_files`（0～N 个已存在上游文件路径），Plan 头部「关联上游」记录来源路径并只读引用其约束，不改写所选文档、不改变 Plan 核心契约与产品/测试文件边界。
- 测试三代理、产品代理：不修改职责与接口；Full 仍直接调用 `plan-agent` 与测试代理。

### 3.8 模板与文档关联

- `features.md`、`spec.md` 模板头部/头部说明增加「调用模式 / 上游」标注规则：承接上游写上游路径，独立模式写「上游：未承接（独立模式）」；覆盖矩阵/追踪区允许在独立模式下如实标注「不适用（独立模式）」并给出用户输入来源，禁止伪造编号。
- 架构变更记录的设计章节与 Feature `design.md` 按现有结构补充同类上游标注规则（在模板说明或 `tech-agent` 规则中定义，不新建模板）。
- 文档关联仍遵守 `docs/development/workflow.md` §5：每份文档有「关联文档」区，双向链接上游、下游（待创建占位）与变更记录；独立模式无上游时上游链接标「不适用（未承接上游）」；覆盖已有文档时只替换当前目标文档并更新关联。
- `state-file.md` 模板结构不变；在模式说明中补充独立模式单阶段 State（`depends_on: []`/`source_docs: []`）的合法说明与 Lite `source_docs` 记录所选上游文件的说明。`spec.md` 测试相关字段、`test-cases.md` 不变。
- `plan.md` 模板仅在头部「关联上游」增加 Lite 可选上游文件引用说明（未选择时沿用现有表述；`depends_on: []` 与 Lite 2 State 结构不变）。

### 3.9 冲突、失效与回退

- 子工作流内用户选「需要修改」：回传对应阶段 Agent 修订，重新产出校验并再次门禁；State 保持 `waiting_approval` 或按规则记录。
- 子工作流返回上游缺口（如 `spec-workflow` 发现功能拆分遗漏 `FS-*`）：
  - Full 模式：Full 按既有失效链调用 `feature-workflow`（`chained`，带修改意见）重新产出并重新 Gate 2，然后按链用 `state-agent create` 将下游 State 置回 `waiting_approval`，文档状态回「待批准」，再重跑受影响下游子工作流；不得静默补下游。
  - 独立模式：返回 `needs_input` 并列出需重跑的上游 Skill 与路径，不自动调用其他 Skill。
- 覆盖已有文档的失效：子工作流返回 `stale_downstream`；Full 模式按既有失效链处理；独立模式报告并提醒用户重跑下游，不自动改写下游文档内容。
- 独立模式创建的 State 后续若接入 Full：Full 预检按现有恢复规则识别同一 `change_id` 的未完成 State/文档，调用对应子工作流续接；缺失的上游 State/文档由 Full 流程补齐，不把独立模式 State 当作已批准上游的替身。

### 3.10 保留不变

- Full 五道门禁（1 需求、2 功能拆分、3 Spec、4 技术设计、5 测试用例）、Lite 唯一 HITL、Full 6 个 State / Lite 2 个 State。
- State 文件格式、状态枚举、`owner_agent` 映射、`depends_on` 默认关系、`next_stage` 与 finalize 规则。
- 三个测试代理及工具链（manifest/schema/runner/reducer/state_evidence）、四类测试契约、Plan 契约与 Gate 5 批准对象。
- 变更管理强制规则、模板与历史记录不改写。
- `coding-workflow-lightweight` 的核心流程、2 个 State、唯一 HITL、无 Spec/features 与硬停止/升级规则（不引入上游子工作流；升级 Full 时从 `requirements-workflow` 开始并走完 Gate 1～5）；启动时新增可选上游文件询问（§3.5.1），仅作为 Plan 输入参考，不引入上游 State 或门禁。
- 文档路径规则（功能/模块变更与架构变更的 `.features.md` / `.spec.md` 点号后缀等）。

## 4. 变更范围

### 4.1 涉及范围

- **新增 Skill**：
  - `.claude/skills/requirements-workflow/SKILL.md`
  - `.claude/skills/feature-workflow/SKILL.md`
  - `.claude/skills/spec-workflow/SKILL.md`
  - `.claude/skills/design-workflow/SKILL.md`
- **编排 Skill**：
  - `.claude/skills/coding-workflow-full/SKILL.md`（阶段 1～4 改为子工作流调用，保留预检、门禁规则、失效链、下游阶段、恢复与收尾）
  - `.claude/skills/coding-workflow-lightweight/SKILL.md`（新增启动时可选上游文件询问、Plan 传参与记录规则；同步「升级 Full 从 requirements-workflow 开始」等必要引用；Lite 2 State/唯一门禁不变）
- **上游/计划 Agent**：
  - `.claude/agents/manage-agent.md`、`feature-agent.md`、`spec-agent.md`、`tech-agent.md`（调用来源、`invocation_mode` 与独立模式规则）
  - `.claude/agents/plan-agent.md`（Lite 新增可选 `upstream_files` 输入、Plan 关联上游引用与不修改所选上游文档规则）
  - `.claude/agents/state-agent.md`（调用来源与独立模式单阶段 State 说明；不改阶段集合/格式/审批规则）
- **模板**：
  - `.claude/workflow/templates/features.md`、`spec.md`（调用模式/未承接上游标注与覆盖区说明）
  - `.claude/workflow/templates/plan.md`（Lite 头部关联上游支持可选上游文件引用）
  - `.claude/workflow/templates/state-file.md`（独立模式说明与 Lite `source_docs` 说明，不改结构）
- **当前有效文档**：
  - `docs/development/workflow.md`（角色、Full 流程、Lite 可选上游文件询问、文档关联、State 说明、文件索引、限制）
  - `AGENTS.md`（第 3 节流程入口、上游阶段 Skill 与 Lite 可选上游文件说明）
  - 本变更记录（实施后回填 §10/§11）
- **验证**：静态结构/链接/grep/范围审计与纸面走查（不新增测试框架或业务测试）。

### 4.2 不涉及范围

- 不新增或修改业务代码、前端应用、.NET/Python 工程、API 契约或数据库。
- 不新增测试框架、依赖、adapter、CI/CD、容器、部署配置或工程脚手架。
- 不修改 `.claude/workflow/tools/test-evidence/` 工具与测试、`test-manifest.schema.json`、`test-run-result.schema.json`、`test-cases.md` 模板与测试三代理职责。
- 不修改 `.claude/settings.json`，不初始化 Git，不创建运行态 `.claude/workflow/state/` 或 `.claude/workflow/evidence/`。
- 不新增或重命名 Agent、不新增 State 阶段、不新增门禁、不改变文档路径规则；不创建 `plan-workflow` / `test-workflow` 等下游独立 Skill。
- 不改变 `coding-workflow-lightweight` 的 2 个 State、唯一门禁、无 Spec/features 与硬停止/升级规则；Lite 只新增启动时可选上游文件询问（仅 Plan 只读参考，不引入上游 State/门禁/子工作流）；不改写所选上游文档，不改变核心 Plan 契约。
- 不修改 `docs/excalidraw/*`、`docs/development/testing-strategy.md`、`docs/architecture/changes/0001-0007*.md` 历史正文、既有 ADR 或其他历史变更记录。
- 不新建长期 Feature/模块文档，不创建新目录（新增 Skill 目录除外）。

## 5. 影响分析

- **架构影响**：上游阶段从 Full Skill 内嵌步骤抽离为四个可复用工作流 Skill；Full 由「阶段逻辑实现者」转为「子工作流编排者」。阶段规则的单一来源变为各子工作流 Skill + 对应 Agent；State 阶段与门禁契约不变。
- **模块依赖影响**：无。仅涉及 `.claude/` 代理/Skill/模板与 `docs/` 工作流文档。
- **API / 数据兼容性影响**：无外部 API；内部 Skill 调用面变化（新增 4 个用户可调用 Skill，Full 通过 Skill 工具调用它们）。State 文件结构、状态枚举与 `change_id` 规则不变；独立模式仅放宽 `depends_on`/`source_docs` 为空的单阶段场景。无已落盘 state（当前仓库无运行态 state 目录），无需迁移。
- **现有功能影响**：
  - 用户可直接调用四个上游 Skill 生成/覆盖单阶段文档；独立调用不自动串联下游，需手动调用或改走 Full。
  - Full 流程门禁、State、计划/测试/编码/验证/收尾行为保持；子工作流返回未批准/暂停时 Full 必须停止，避免旧 Full 中人工确认被绕过。
  - 需要人工确认的阶段 Skill 输出与交接摘要格式统一，便于 Full 校验。
  - Lite 启动在适用性预检后新增一次可选上游文件询问；选择的上游文件经存在/非空/可读校验后只读传给 `plan-agent` 并记入 `plan.state.md` 的 `source_docs`；未选择时行为与现流程一致。`plan-agent` 输入扩展不改变 Lite 2 个 State、唯一门禁、硬停止或升级规则，不新增上游子工作流/State。
- **权限与安全影响**：无新增权限或信任假设；子代理仍不能审批/提问/派生代理；人工审批仍只在主对话。
- **性能影响**：无。

## 6. 设计方案

### 6.1 目标结构

```text
用户直接调用（独立模式）
  /requirements-workflow  自然语言 ─► manage-agent ─► 需求文档 + 变更记录草案 ─► Gate 1 ─► State
  /feature-workflow       [承接上游: 选择需求文档 | 不承接上游] ─► feature-agent ─► 功能文档 ─► Gate 2 ─► State
  /spec-workflow          [承接上游: 选择功能文档 | 不承接上游] ─► spec-agent    ─► Spec 文档 ─► Gate 3 ─► State
  /design-workflow        [承接上游: 选择 Spec 文档 | 不承接上游] ─► tech-agent  ─► 技术文档 ─► Gate 4 ─► State

Full 编排（子工作流方式）
  /coding-workflow-full
    └─ Skill: requirements-workflow（chained）─ Gate 1
       └─ Skill: feature-workflow（chained）─ Gate 2
          └─ Skill: spec-workflow（chained）─ Gate 3
             └─ Skill: design-workflow（chained）─ Gate 4
                └─ Plan → 测试用例/Gate 5 → 编码/TDD → final → closure（原逻辑）
  goal：所有 State 完成（state-agent finalize 校验 6 个 State）

Lightweight（2 State / 1 HITL 不变）
  /coding-workflow-lightweight
    ├─ 适用性预检
    ├─ AskUserQuestion：是否选择上游文件？
    │    ├─ 选择上游文件（已存在文档，只读）→ 校验 → 作为 upstream_files 传入
    │    └─ 不选择 → 按自然语言进入
    └─ plan-agent（Plan；plan.state source_docs = 所选路径或 []）
       → 测试用例（唯一 HITL）→ 编码/TDD → final → closure
  （不调用四个上游子工作流，不创建上游 State/门禁）
```

### 6.2 独立 Skill 内部流程

四个 Skill 共享相同骨架，阶段差异由对应 Agent 与门禁参数决定：

1. **入口/参数判定**：检查 `invocation_mode`、`caller`、上游路径、变更记录/State；来自 Full 的直接使用传入上下文；来自用户的按 §3.2/§3.3/§3.4 选择模式并收集上下文。
2. **前置校验**：变更记录存在；`chained` 校验上游文档存在、非空、已批准与上游 State 审批；`standalone` 校验变更记录与上下文（feature/spec/design 必须有变更记录）；`requirements` 校验自然语言需求与变更层级线索。
3. **覆盖检查**：目标文档存在时提示并确认覆盖，记录 `overwritten`，覆盖后重置状态与 State。
4. **调用 Agent**：通过 `Agent` 工具调用对应阶段代理，传入所有上下文与 `invocation_mode`；校验返回摘要 `status` 与产出文档完整性。
5. **文档关联**：按 §3.8 建立双向链接与变更记录关联；独立模式标明「未承接上游」。
6. **State 与门禁**：`state-agent create` → 展示 `approval_summary` → `AskUserQuestion` 审批 → `state-agent record-approval` → 更新文档状态与变更记录状态；"需要修改"回传 Agent 修订并重复步骤 4～6；"暂停"保持待审批并返回。
7. **交接摘要**：按 §3.6 返回；独立模式结束，Full 模式由 Full 继续下一子工作流。
8. **禁止**：不越权写其他阶段文档、不改写已批准上游实质内容、不自行批准、不伪造 State/审批/哈希、不在独立模式自动调用其他 Skill。

### 6.3 Full 编排与子工作流调用细节

- 阶段 1～4 在 Full Skill 中收缩为调用契约与校验，不再复制每个 Agent 参数清单、文档校验清单与 State 步骤（明细指向各子 Skill 与 Agent 文件）。
- Full 调用子工作流后必须检查：
  - 交接摘要 `status == success`；
  - 返回的 `change_id` 与当前变更一致（requirements 阶段为分配结果）；
  - `document_status == 已批准`、`state_status` 已批准且 `gate` 匹配预期 Gate；
  - 上游文档路径与 `source_docs` 与期望一致。
- 不满足则按 §3.5/§3.9 处理；不得静默继续到下一阶段。
- Full 的预检/恢复场景：
  - 新变更：Full 预检后调用 `requirements-workflow`（传入用户需求原文与升级信息等）。
  - 已有同变更未完成 State 且 `next_stage` 为上游阶段：调用对应子工作流（`chained`；已有文档/State 路径作为上下文），由子工作流按现有 State/审批恢复或重新展示审批。
  - `next_stage` 为 `plan` / `test-cases` / `coding` / `verification` / `closure`：保持现有 Full 逻辑。
- 失效链：门禁编号仍为 Gate 1～5；需求/功能拆分/Spec/设计实质变化仍按既有规则通过 `state-agent create` 重置下游 State 与文档状态，再重新调用受影响子工作流；子工作流本身不承担跨阶段级联。

### 6.3.1 Lightweight 可选上游文件流程

```text
/coding-workflow-lightweight
  1. 读取规则、适用性预检、硬停止检查（原有，不变）
  2. AskUserQuestion：
       - 选择上游文件 → 用户填写/选择 1～N 个仓库内既有文档路径
         → 校验存在、非空、可读；失败 → needs_input，请重选或改「不选择」
         → 追加适用性判断：若上游文件显示需新功能/功能拆分/跨模块/架构/ADR/
           契约/数据/权限/新依赖/测试框架等 → 仍硬停止并建议升级 Full
       - 不选择 → upstream_files = []
  3. 调用 plan-agent（传入 upstream_files，可选）
       → Plan 头部「关联上游」记录所选路径；只读引用，不改写所选文档
  4. state-agent create（Lite plan，2 State 契约不变）
       → plan.state.md source_docs = 所选路径（未选为 []），depends_on = []
  5. 测试用例（唯一 HITL）→ 逐步骤 TDD → final → closure（原逻辑不变）
```

- 不调用任何上游子工作流 Skill；不为所选上游文件创建/校验 State 或 Gate 1～4；不向所选上游文档回写链接或修改其内容。
- 所选上游文件只作为 Plan 输入参考与 `source_docs` 记录；Lite 的 `change_id`、变更记录、Plan 路径规则、适用性检查与升级规则保持原样。

### 6.4 State 与审批细节（独立模式）

- State 文件继续由 `state-agent` 写入 `.claude/workflow/state/<change-id>/<stage>.state.md`；`workflow_mode: full` 表示 Full 阶段集合中的阶段，不新增模式枚举或阶段。
- `standalone` + 未承接上游：
  - `source_docs: []`、`depends_on: []`（通过 `state-agent` 输入覆盖默认依赖）；
  - State 历史/备注写明「独立模式：未承接上游」；
  - 审批流程、`approval_required: true`、`waiting_approval → in_progress`、`record-approval` 与 `next_stage` 规则不变；
  - Index 仅登记已创建阶段；未创建的阶段不自动建 State。
- 独立 Skill 不调用 `finalize`；只有 `coding-workflow-full` 收尾执行 `finalize`，要求 6 个 State 全部存在且满足完成条件。独立模式 State 后续可被 Full 复用，但 Full 必须补齐缺失上游阶段并重新校验审批，不得把独立模式产出当作已批准上游。
- 独立模式承接上游时使用常规 Full `depends_on`/`source_docs`（上游路径），校验与 Full 子工作流一致。

### 6.5 覆盖已有文档与失效提示

- 覆盖动作仅在用户确认后执行；覆盖前的旧文档内容不在版本历史中保存（仓库未初始化 Git 时由用户自行备份），提示中明确这一点。
- 覆盖完成后：
  - 本阶段文档状态「待批准」、State `waiting_approval`，历史审批保留但不再有效；
  - 检测同一变更目录/State 下的下游阶段文档与 State（按阶段顺序：requirements→feature→spec→design），列入 `stale_downstream`；独立模式不自动重置或修改下游文档，仅提示需重跑；Full 模式按既有失效链调用 `state-agent create` 重置下游 State 并让对应文档回到待批准（由 Full 在下游子工作流调用前或回退时执行）。
- 文档内部关联：覆盖后新文档的关联区重新建立；上游文档指回新文档的链接保持不变/更新；下游文档若已存在，提示其引用可能需要重新生成，不自动改写下游内容。

### 6.6 独立模式模板与内容约束

- 文档头部新增（或沿用）字段行：`调用模式：<Full 子工作流（承接上游）/ 独立（承接上游）/ 独立（未承接上游）>`；`关联上游：<路径 或 未承接（独立模式）>`。
- `features.md`：独立模式无需求来源时，`来源 FR/AC` 与覆盖矩阵写「不适用（独立模式，来源：用户输入）」并保留用户输入摘要与切片来源说明；不得编造 `FR-*`/`AC-*`。
- `spec.md`：独立模式无需求/功能拆分时，头部关联需求/功能拆分写「未承接（独立模式）」，来源映射写「不适用（独立模式，来源：用户输入）」；仍有完整行为规格、验收标准 `AC-S*` 与边界/错误/权限章节。
- design（`design.md` 或架构记录设计章节）：关联上游写「未承接（独立模式）」；设计仍需覆盖影响范围、模块边界、失败路径、兼容性与四类测试验证方式，不虚构上游编号。
- 上述独立模式标注不影响正常 `chained`/Full 模式的严格追踪要求（`FR/AC → FS → Spec → 设计 → Plan → TC` 不变）。

### 6.7 失败与回退

| 场景 | 结果 | 处理 |
| --- | --- | --- |
| 独立调用 feature/spec/design 未承接上游且无变更记录 | `needs_input` | 提示先创建/选择变更记录或调用上游 Skill；不写文档/State |
| 承接上游所选文档不存在/非空失败/未批准 | `needs_input` / `blocked` | 提示先完成上游 Skill 审批；不生成文档 |
| 覆盖已有文档用户取消 | 无变更 | 返回原状态与路径 |
| 用户选择「需要修改」 | 重新生成并再门禁 | 循环直到批准/暂停/超过重试上限（2 次后暂停报告） |
| 用户暂停 | `waiting_approval` | 保留 State 与文档，Full 停止 |
| 上游缺口（下游子工作流返回 `needs_input`） | Full 回退上游子工作流并重置下游 | 重新审批；独立模式仅返回需重跑的 Skill 列表 |
| 子工作流发现模块边界/ADR/范围扩张风险 | `needs_input` / 暂停 | 主对话 `AskUserQuestion` 由用户裁决，不静默继续 |
| Full 调用子工作流返回非 `success` 或 State/审批校验失败 | 停止 | 报告缺口，补审批/修订，不进入下一阶段 |
| State 与文档不一致 | 以文档/审批记录为准 | 调用 `state-agent` 修正并追加历史，不伪造审批 |
| Lite 选择的上游文件不存在/为空/不可读 | `needs_input` | 请用户重选有效文件或改选「不选择，直接按自然语言进入 Plan」；不创建/修改文件或 State |
| Lite 所选上游文件显示超出 Lite 范围（新功能/功能拆分/跨模块/架构/契约/数据/权限/新依赖/测试框架等） | 硬停止 | 按现有规则建议以新变更编号升级 `coding-workflow-full`；不进入 Plan |

## 7. 约束与兼容性要求

- **必须保留**：Full 5 门禁 / Lite 1 门禁；Full 6 State / Lite 2 State；Stage State 格式、状态枚举与 `state-agent` 独占写入；Gate 5 批准对象与测试证据工具链；按 Plan 步骤串行 TDD；三个测试代理名称/工具边界；两个实施契约（Plan 产品契约、测试用例 + manifest 测试契约）；变更记录与模块边界规则；文档路径规则；`TEST-EVIDENCE` 受保护区块。
- **子工作流 Skill 不得**：绕过人工门禁、伪造审批/State/汇总、修改其他阶段规范性内容、自行创建变更记录（`requirements-workflow` 的 `manage-agent` 除外）、自动串联下游、创建未列出的新 Agent/State/门禁。
- **Full Skill 不得**：跳过子工作流直接重复其内部步骤而不经过其门禁校验；在子工作流未批准/暂停时继续下一阶段；把独立模式文档当作已批准上游。
- **Lite 可选上游文件不得**：触发上游子工作流、上游 State 或 Gate 1～4；改写所选上游文档或自动回写链接；跳过/放宽现有适用性硬停止检查；在所选的 0 个文件之外猜测或自动生成上游文件。
- **历史与范围**：ARCH-CHG-0001～0007 正文、既有 ADR、`testing-strategy.md`、`docs/excalidraw/*` 不改写；不初始化 Git、不创建运行态 State/evidence、不修改 `.claude/settings.json`。
- **兼容性**：现有 State 文件格式与读取器（`state-agent`、`state_evidence.py`）无需迁移；现有测试工具代码不改动，只需保证 69 项测试仍通过（回归验证）。上游 Agent 的新输入参数为可选语义扩展，不改变已有调用的 chained 行为。

## 8. 实施任务

| ID | 任务 | 交付物 | 验收 |
| --- | --- | --- | --- |
| T1 | 新建四个上游工作流 Skill | `.claude/skills/{requirements,feature,spec,design}-workflow/SKILL.md` | 每个 Skill 含 frontmatter、两种模式/入口判定、覆盖规则、关联、State/门禁、交接摘要；无 Bash 越权/审批伪造路径 |
| T2 | 改写 Full 与 Lite 编排 Skill | `.claude/skills/coding-workflow-full/SKILL.md`、`coding-workflow-lightweight/SKILL.md` | Full 阶段 1～4 改为子工作流调用并校验交接摘要；失效链/恢复/下游阶段保持；Lite 新增预检后「是否选择上游文件」询问、存在/非空/可读校验、`upstream_files` 传参、`source_docs` 记录与硬停止不变，仍为 2 State/1 门禁且不调用上游子工作流 |
| T3 | 适配上游 Agent、`plan-agent` 与 `state-agent` | `manage-agent.md`、`feature-agent.md`、`spec-agent.md`、`tech-agent.md`、`plan-agent.md`、`state-agent.md` | `invocation_mode` 与 standalone 规则清晰；chained 原有校验不回退；Plan 支持 Lite 可选 `upstream_files` 只读引用；State 阶段/格式/审批规则不变 |
| T4 | 模板与当前有效文档同步 | `templates/{features,spec,plan,state-file}.md`、`docs/development/workflow.md`、`AGENTS.md` | 调用模式/未承接上游标注、Lite 关联上游可选字段、独立 State 说明与文档索引同步；无旧矛盾表述 |
| T5 | 静态审计、纸面走查与回填 | 审计结果、变更记录 §10/§11 | 链接/frontmatter/JSON/grep 审计通过；历史文件未改；无运行态文件；纸面走查通过（含 Lite 选择/不选择上游文件两分支）；工具自测 69 项仍通过 |

依赖顺序：T1 → T2 → T3 → T4 → T5。

## 9. 验证方案

- **静态校验**：
  - 4 个新 Skill 与既有 Agent/Skill 的 frontmatter 可解析，`name` 与目录名一致；Agent 数量与工具边界不变；
  - 全仓链接检查（新增/修改文档相对链接 0 缺失）；
  - JSON 可解析（schema/registry 未改仍解析通过）；
  - grep 检查现行文档中新增说明一致（`invocation_mode`、承接上游/不承接上游、未承接上游、`stale_downstream` 等），无矛盾旧表述；
  - 范围检查：未修改业务代码/测试工具/历史记录/ADR/`docs/excalidraw/*`/`testing-strategy.md`；未创建 State/evidence/`.claude/settings.json`；仓库仍非 Git 仓库。
- **回归测试**：`python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests` 仍 69 项通过（本次不改工具，用于确认未破坏）。
- **纸面走查**：
  1. Full 新变更：Full → `requirements-workflow`（Gate 1）→ `feature-workflow`（Gate 2）→ `spec-workflow`（Gate 3）→ `design-workflow`（Gate 4）→ Plan → test-cases Gate 5 → 逐步骤 TDD → final → closure → 6 State done。
  2. 直接 `/requirements-workflow`：自然语言 → 需求文档 + 变更记录 → Gate 1 → `requirements.state.md`。
  3. `/feature-workflow` 承接上游：选择已批准需求 → 生成 features → 双向链接 → Gate 2；目标已存在且用户确认覆盖 → 状态重置待批准、State 回 `waiting_approval`、报告 `stale_downstream`。
  4. `/spec-workflow` 或 `/design-workflow` 不承接上游：已有变更记录 + 用户上下文 → 文档表头写未承接、覆盖矩阵/Traceability 标不适用 → Gate 3/4；不改写上游文档。
  5. 独立调用下游上游技能缺变更记录：返回 `needs_input`，不创建文档/State。
  6. 用户选需要修改/暂停：修订重走门禁；暂停保持 `waiting_approval` 且 Full 停止。
  7. Full 中途上游发现缺口：Full 回退对应上游子工作流重新审批，按失效链重置下游 State。
  8. 恢复：`next_stage: feature/spec/design` 调用对应子工作流续接；`coding/verification/closure` 走原逻辑。
  9. Lite（不选择上游文件）：适用性预检后询问是否选择上游文件，用户选「不选择」→ `upstream_files` 为空 → 按现有自然语言进入 Plan，`source_docs: []`、`depends_on: []`，仍为 2 State/1 门禁，不调用上游子工作流；升级 Full 后从 `requirements-workflow` 开始。
  10. Lite（选择上游文件）：用户选择 1～N 个已存在文档 → 校验存在/非空/可读 → 传给 `plan-agent` 并在 Plan 头部引用 → `plan.state.md source_docs` 记录所选路径、`depends_on: []` → 不创建上游 State/门禁、不改写所选文档；若所选文件显示功能拆分/跨模块/架构/契约等 → 硬停止并建议升级 Full；所选文件缺失/为空 → `needs_input` 请用户重选或改走「不选择」。
- **限制披露**：本次仍为工具链/文档/代理/Skill 变更，不运行真实业务测试或构建；不声称新会话中 Claude Code 对子 Skill 的嵌套加载/自动发现已验证，实施后建议重启会话并确认四个新 Skill 出现在可用 Skill 列表中、Full 能按名加载子 Skill；若当前客户端不支持在 Skill 内调用 Skill，需在实施前调整调用方式（见待确认风险）。

## 10. 最终实施结果

2026-12-15 按批准设计及 §待确认决策推荐方案实施完成（T1–T5）。本次为工作流工具链/文档/代理/Skill 变更，不涉及业务代码。

### 10.1 实际变更内容

- **T1 新增四个独立上游工作流 Skill**：
  - `.claude/skills/requirements-workflow/SKILL.md`（需求/Gate 1，调用 `manage-agent`，无上游模式选择，覆盖确认，State/审批/交接摘要）
  - `.claude/skills/feature-workflow/SKILL.md`（功能拆分/Gate 2，承接上游/不承接上游）
  - `.claude/skills/spec-workflow/SKILL.md`（Spec/Gate 3，承接上游/不承接上游）
  - `.claude/skills/design-workflow/SKILL.md`（技术设计/Gate 4，承接上游/不承接上游）
  - 四个 Skill 均实现：`invocation_mode: chained | standalone` 与 `caller: full | user`、`AskUserQuestion` 人工确认、上游校验、覆盖确认（`overwrite_confirmed`、`overwritten`、重置 `waiting_approval` 并保留历史）、`stale_downstream` 报告、文档关联、`state-agent create` / `record-approval`、统一交接摘要（`status` 规范值）。
- **T2 编排 Skill 改写**：
  - `coding-workflow-full/SKILL.md`：阶段 1～4 改为通过 `Skill` 工具引入四个上游子工作流（`invocation_mode: chained`、`caller: full`），交接摘要校验、失败/暂停/缺口回退、失效链级联、Plan/测试/编码/验证/收尾、恢复与禁止事项；新增「嵌套加载回退」原则；修正预检第 4 步为澄清结果随上下文交给 `requirements-workflow`，不直接调用上游代理。
  - `coding-workflow-lightweight/SKILL.md`：预检后新增可选上游文件询问（「选择上游文件」/「不选择，直接按自然语言进入 Plan」），存在/非空/可读校验、范围复核、`upstream_files` 传入 `plan-agent`、`plan.state.md source_docs` 记录与恢复时保留、未选择为 `[]`、`depends_on: []`；保持 2 State / 唯一 HITL / 硬停止 / 升级 Full 语义，不调用上游 Skill、不创建上游 State/审批、不修改/回写所选文件。
- **T3 Agent 适配**：
  - `manage-agent.md`、`feature-agent.md`、`spec-agent.md`、`tech-agent.md`：调用来源改为对应工作流 Skill，新增 `invocation_mode`/`caller` 输入、覆盖确认守卫（`overwrite_confirmed`）、`overwritten` 输出；`feature/spec/design` 独立模式要求已有变更记录（缺失 `needs_input`）、不读取/校验上游文档与 State、文档头部标注调用模式/关联上游、来源/覆盖区写「不适用（独立模式，来源：用户输入）」、不编造编号/路径、仅创建当前阶段 State 规则（技能侧传入）；缺口路由回对应 Skill。
  - `plan-agent.md`：Lite 新增可选只读 `upstream_files` 输入、校验/引用/不修改不回写/不视为已批准上游、Plan 关联上游与问题分析记录、返回列表；保持 Full 原有规则。
  - `state-agent.md`：新增 `invocation_mode` 输入说明；独立模式上游阶段仅创建当前阶段 State、`depends_on: []`、`source_docs: []`、备注/历史「独立模式：未承接上游」、`scan` 不将其视为错误、不调用 `finalize`；Lite `plan` `source_docs` 可记录所选上游文件；不改变阶段集合、格式、frontmatter 字段、状态枚举、审批与推进规则。
- **T4 模板与当前有效文档同步**：
  - `templates/features.md`、`spec.md`：头部新增「调用模式」「关联上游」、独立模式来源/覆盖/关联占位与自检说明。
  - `templates/plan.md`：Lite 可选只读 `upstream_files` 记录位置（头部/问题分析/关联文档）。
  - `templates/state-file.md`：独立模式上游阶段 State 说明与 Lite `plan` `source_docs` 说明，不改结构/枚举。
  - `docs/development/workflow.md`：新增 §2.2 上游工作流 Skill 与调用模式、§3.0 上游子工作流编排、§4.1.1 可选上游文件选择；更新 Full 阶段 1～4、下游缺口路由、Lite 流程、关联规则、State 说明（独立模式/Lite）、审批、恢复、已知限制、文件索引。
  - `AGENTS.md` 第 3 节：同步 Full 上游四个工作流 Skill 子工作流编排、独立模式承接/不承接上游、Lite 可选上游文件只读说明。

### 10.2 文件清单（19 个）

- 新增（4）：`.claude/skills/requirements-workflow/SKILL.md`、`.claude/skills/feature-workflow/SKILL.md`、`.claude/skills/spec-workflow/SKILL.md`、`.claude/skills/design-workflow/SKILL.md`
- 修改（15）：
  - `.claude/skills/coding-workflow-full/SKILL.md`、`.claude/skills/coding-workflow-lightweight/SKILL.md`
  - `.claude/agents/manage-agent.md`、`.claude/agents/feature-agent.md`、`.claude/agents/spec-agent.md`、`.claude/agents/tech-agent.md`、`.claude/agents/plan-agent.md`、`.claude/agents/state-agent.md`
  - `.claude/workflow/templates/features.md`、`.claude/workflow/templates/spec.md`、`.claude/workflow/templates/plan.md`、`.claude/workflow/templates/state-file.md`
  - `docs/development/workflow.md`、`AGENTS.md`、`docs/architecture/changes/0008-upstream-stage-workflow-skills.md`

### 10.3 验证结果

- **Frontmatter 与结构**：6 个工作流 Skill（4 新 + 2 既有）与 12 个 Agent 的 frontmatter 全部可解析，Skill `name` 与目录名一致；Agent 均为 `model: inherit`，工具边界未变（`feature-agent` 无 Bash；`test-case-design-agent` 无 Bash；`test-case-execution-agent` 为 Read/Glob/Grep/Bash；`test-case-impl-agent` 工具集不变）。
- **JSON**：`.claude/workflow/**/*.json` 3 个文件全部解析通过。
- **链接**：对 19 个变更/新增文件做相对 Markdown 链接检查，缺失 0。
- **关键词与一致性审计**：四个上游 Skill 均包含 `invocation_mode`、`chained`、`standalone`、`overwrite_confirmed`、`stale_downstream`、`overwritten`、`AskUserQuestion`、`state-agent`、交接摘要与 `caller`；`feature/spec/design` Agent 与模板均包含「调用模式」「关联上游」「未承接（独立模式）」「不适用（独立模式，来源：用户输入）」；`plan-agent` 与 Lightweight 均含只读 `upstream_files`/`source_docs`/`depends_on: []` 规则；现行文档无 `Gate 6`、「四道门禁」「4 道门禁」「5 个 State」残留；Full/Lite 中对上游 Agent 的引用仅为角色说明、禁例或子工作流内部描述，无绕过子工作流直接调用的执行步骤（审计发现并修正了 Full 预检第 4 步一处直接调用 `manage-agent` 表述）。
- **回归测试（工具未改）**：`python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests` → `Ran 69 tests ... OK`。测试运行产生的 `__pycache__` 已清理。
- **历史与范围复核**：`shasum -a 256 -c /tmp/nexus_arch_hist.sha` 13 个文件全部 `OK`（ARCH-CHG-0001～0007、ADR-0001、`testing-strategy.md`、4 个 `docs/excalidraw/*`）；无 `.git`、无 `.claude/settings.json`、无运行态 `.claude/workflow/state/` 或 `evidence/` 目录；未新增顶层目录；未改业务代码或测试工具源码。
- **纸面走查（静态核对，10 项）**：
  1. Full 新变更：Full 子工作流调用四个上游 Skill，交接摘要校验（`status == success`、`caller == full`、`invocation_mode == chained`、stage/gate/change_id、文档已批准、State 有审批）后进入 Plan→Gate 5→TDD→final→closure→6 State done —— 通过。
  2. 直接 `/requirements-workflow`：自然语言→需求/变更记录草案→Gate 1→`requirements.state.md`，审批后停止不自动串联 —— 通过。
  3. `/feature-workflow` 承接上游：选择已批准需求→产出 features→双向链接→Gate 2；目标已存在→`AskUserQuestion` 确认→`overwritten: true`、文档待批准、State 重置 `waiting_approval`（保留历史）、报告 `stale_downstream` —— 通过。
  4. `/spec-workflow` / `/design-workflow` 不承接上游：要求已有变更记录（缺失 `needs_input`），文档头部标注未承接、来源/覆盖/Traceability 写「不适用（独立模式，来源：用户输入）」，不编造 `FR/AC/FS`、不改写上游，走 Gate 3/4 —— 通过。
  5. 独立下游 Skill 缺变更记录：返回 `needs_input`，不创建文档/State —— 通过。
  6. 用户选择需要修改/暂停：修改回传 Agent 重走门禁；暂停保持 `waiting_approval` 且 Full 收到 `waiting_approval` 后停止并报告 —— 通过。
  7. Full 中途上游发现缺口：需求/功能拆分/Spec/设计缺口分别经对应上游 Skill（`chained`、`caller: full`）回退重审批并按失效链重置下游，Plan 重做、Gate 5 重走 —— 通过。
  8. 恢复：`next_stage` 为上游阶段时调用对应工作流 Skill（传 `chained`/`caller: full`/既有文档与 State）；`coding/verification/closure` 按原逻辑；Lite `plan` 从 `source_docs` 恢复 `upstream_files`（空=未选择），不重复询问 —— 通过。
  9. Lite 不选择上游文件：预检后询问→「不选择」→`upstream_files` 空→自然语言进入 Plan→`source_docs: []`、`depends_on: []`，仍 2 State/1 门禁，不调用上游 Skill；升级从 `requirements-workflow` 开始并必经 Gate 2 —— 通过。
  10. Lite 选择上游文件：校验存在/非空/可读→传 `plan-agent`→Plan 头部/分析只读引用→`plan.state.md source_docs` 记录所选路径、`depends_on: []`→不创建上游 State/门禁、不改写所选文件；所选文件显示越界→硬停止建议升级 Full；缺失/为空→`needs_input` 重选或改「不选择」 —— 通过。
- **限制与未验证项**：本次未运行真实业务测试/构建（工具链变更，无运行态变更实例）；未在新会话中验证 Claude Code 对四个新 Skill 的自动发现及 Full 内嵌套 `Skill` 加载（当前会话可用 Skill 列表尚未确认新 Skill 已被加载）；`state-agent` 的独立模式/State 规则为指令层约束，未做代码级状态机测试。这些限制已写入 `workflow.md` §13。按 §3.0 回退原则，若运行环境不支持嵌套加载，Full 在主对话按同一生命周期执行并披露；不声称端到端运行验证通过。

### 10.4 与设计的差异及原因

- 无实质功能/范围差异，未超出 §4.1 文件范围：未修改 `docs/development/plan-contract.md`（Lite 核心 Plan 契约不变；`upstream_files` 细节由 Skill、`plan-agent`、Plan 模板与 State 模板承载）。
- 实现细化：`workflow.md` 增补 §3.0 与 §4.1.1 小节承载子工作流编排与 Lite 上游文件流程；Full 预检中澄清后的上下文随调用传入子工作流，避免直接调用上游 Agent。
- 测试运行生成的 `__pycache__` 已清理，不影响工具源码（工具未改）。

### 10.5 不涉及范围复核

未修改业务代码/前端/后端/Python 工程；未新增依赖、测试框架、工具、adapter、schema、CI/容器/部署配置；未修改测试证据工具与测试三代理、`test-cases.md` 模板；未修改 `.claude/settings.json`；未初始化 Git；未创建运行态 State/evidence；未改写 ARCH-CHG-0001～0007、ADR、`testing-strategy.md`、`docs/excalidraw/*`；未新建长期 Feature/模块文档；除 4 个新 Skill 目录外未创建新目录。

## 11. 文档更新记录

- 当前有效文档：`docs/development/workflow.md`（§2.2、§3.0、§3.1～§3.6/§3.8、§4.1/§4.1.1/§4.2/§4.3、§5、§6、§10.1、§11、§13、§14）；`AGENTS.md`（§3 第 5 项）。
- 工作流 Skill：新增 `requirements-workflow`、`feature-workflow`、`spec-workflow`、`design-workflow`；更新 `coding-workflow-full`、`coding-workflow-lightweight`。
- Agent：更新 `manage-agent`、`feature-agent`、`spec-agent`、`tech-agent`、`plan-agent`、`state-agent`。
- 模板：更新 `features.md`、`spec.md`、`plan.md`、`state-file.md`。
- 变更记录：本记录状态与 §10/§11 回填。
- 未同步/保持原样：`docs/development/plan-contract.md`、`test-cases.md` 模板、测试证据工具/schema/测试、三个测试代理、历史变更记录 0001～0007、ADR、`testing-strategy.md`、`docs/excalidraw/*`（按不涉及范围及历史保护）。

## 12. 关联信息

- 相关需求：用户 2026-12-15 提供的图 #7「上游部分节点改为独立的工作流 SKILL，full mode 工作流以引入子工作流的方式执行完整的工作流」与黄色批注（承接上游/不承接上游两种方式、已存在则覆盖、文档内部建立关联）。
- 相关架构决策：ARCH-CHG-0004、ARCH-CHG-0005、ARCH-CHG-0006、ARCH-CHG-0007；既有 ADR 不变，本变更不新增 ADR。
- Git 分支 / Pull Request / Git Commit：不适用（仓库未初始化 Git）。

## 待确认决策（评审时请确认）

1. **Skill 命名**：拟定 `requirements-workflow`、`feature-workflow`、`spec-workflow`、`design-workflow`；是否采用其他命名？
2. **独立模式是否纳入变更记录与 State（推荐：是）**：
   - 推荐：四个 Skill 两种模式均要求变更记录、写对应阶段 State、走人工门禁并记录审批；`不承接上游` 时 `source_docs: []`、`depends_on: []`，State 仍为 `workflow_mode: full` 的对应阶段文件；Feature/Spec/Design 不承接上游时要求已有变更记录，缺失则 `needs_input`。
   - 另一方案：独立模式只产出文档草稿，不写 State/变更记录（需放弃该模式的审批记录与 State 追踪）。
3. **不承接上游时下游三技能缺少变更记录的处理**：推荐返回 `needs_input`，提示先运行 `requirements-workflow` 或提供已有变更记录；`requirements-workflow` 由 `manage-agent` 创建变更记录。是否同意？
4. **覆盖已有文档**：按图默认覆盖；推荐覆盖前用 `AskUserQuestion` 二次确认（提示旧内容不保留、本阶段审批/State 重置、列出受影响下游），确认后覆盖。是否同意？
5. **Full 子工作流调用机制**：推荐 Full Skill 在主对话通过 `Skill` 工具按名称加载子 Skill（保持人工交互在主对话）。若评审时确认当前客户端不支持 Skill 嵌套调用，请指定替代方式（例如在 Full Skill 中内联阶段协议并引用子 Skill 文件）。
6. **Lite 可选上游文件询问（推荐方案）**：
   - 推荐：在适用性预检通过后、调用 `plan-agent` 前用 `AskUserQuestion` 询问「选择上游文件 / 不选择，直接按自然语言进入 Plan」；可选择 1～N 个仓库内已存在的上游文档（需求/设计/test-plan/变更记录或独立工作流产出文档），校验存在/非空/可读后作为 `upstream_files` 只读传给 `plan-agent`，并记入 `plan.state.md` 的 `source_docs`（未选择为 `[]`）。
   - 边界：不调用上游子工作流、不创建上游 State/门禁、不改写所选文档、不改变 Lite 2 State/1 门禁/硬停止与升级规则；所选文件显示超出 Lite 范围时仍硬停止并建议升级 Full；已显式给出路径时确认后使用，不静默忽略。是否同意此范围？
