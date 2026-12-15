# 变更记录

## 1. 基本信息

- 变更编号：ARCH-CHG-0003
- 变更名称：AI 编码工作流改版（Spec 前置、Lite 直入 Plan、测试用例门禁）
- 变更类型：架构变更（工程流程与 AI Coding 工具链）
- 当前状态：已完成
- 创建时间：2026-12-13
- 关联变更：ARCH-CHG-0002（被本变更调整的上一版工作流；本变更不改写其历史正文）
- 关联架构决策（ADR）：无（遵循 ADR-0001，不修改）

## 2. 变更背景与原因

上一版工作流（ARCH-CHG-0002）存在以下与最新工作流图不一致之处：

- Full 流程把技术设计放在 Spec 之前，且 Spec 无人工确认门禁；最新图要求 **需求 → Spec（HITL）→ 架构/技术设计（HITL）→ Plan → 测试用例（HITL）→ 编码**。
- Lightweight 流程保留了 Spec 阶段与 Plan 风险门禁；最新图要求 **自然语言（bug）直接进入 Plan agent**，由 Plan 吸收复现、根因、范围与风险判断，Lite 只保留测试用例 HITL。
- 上一版有独立任务阶段与 `task-agent`；最新图不再有任务阶段，实施契约由 Plan 文档承担。
- 上一版已有测试用例与人工确认需求，但未形成独立、可执行的变更级测试用例文档与 State 轨道；最新图要求测试用例文档在编码前经人工确认，测试通过后由 state-agent 递归收敛 State。

目标：按最新图重建两个入口 Skill、Agent 协作、文档链路与 State 契约，使“所有 State 完成”成为可验证的交付标准，同时保持变更管理、模块边界和文档同步约束。

## 3. 变更内容

- 重写 `coding-workflow-full`：
  - 阶段：manage（Gate 1 需求）→ requirements → spec（Gate 2）→ design/技术设计（Gate 3）→ plan → test-cases（Gate 4）→ coding → test-agent → closure。
  - Full State：`requirements`、`spec`、`design`、`plan`、`test-cases`。
  - Plan 无人工确认门禁；Spec 新增 HITL。
- 重写 `coding-workflow-lightweight`：
  - 阶段：plan（自然语言 bug 直接进入，吸收复现/根因/范围/风险分析）→ test-cases（唯一 HITL）→ coding → test-agent → closure。
  - Lite State：`plan`、`test-cases`；无 Spec 文档与 State。
  - 不设独立 Plan 风险审批；发现越界时硬停止并建议改用 Full。
- 新增 `test-case-agent`（HITL 用例设计，只写测试用例文档，不使用 Bash）；保留 `test-agent` 为只读独立验证代理。
- 修改 `spec-agent` 为 Full 专用；修改 `plan-agent` 为 Full/Lite 共享并吸收原任务契约与 Lite 诊断职责。
- 删除 `task-agent`、tasks 模板与 tasks State；Plan 文档成为唯一实施契约。
- 新增共享模板 `.claude/workflow/templates/spec.md`、`plan.md`、`test-cases.md`；更新 `state-file.md`。
- `docs/development/task-contract.md` 重命名为 `docs/development/plan-contract.md` 并改写为 Plan 契约。
- 重写 `docs/development/workflow.md`；更新 `AGENTS.md` 工作流入口与链接。
- 创建本变更记录。
- 不修改任何业务代码、既有模块/架构文档、历史变更记录或 ADR。

## 4. 变更范围

### 4.1 涉及范围

- 涉及模块：无（开发工具链与流程文档）
- 涉及功能：AI 编码工作流 Full/Lite、Spec/Plan/测试用例/编码/TDD/State 收敛
- 涉及组件：`.claude/skills/**`、`.claude/agents/**`、`.claude/workflow/**`、`docs/development/workflow.md`、`docs/development/plan-contract.md`、`AGENTS.md`
- 涉及 API：无
- 涉及数据库：无
- 涉及基础设施：无运行时基础设施；仅本地 Claude Code 工具配置与工作流文档

### 4.2 不涉及范围

- `apps/`、`aspnet-core/`、`fast-api/` 的任何业务代码或运行配置
- 现有模块设计、架构设计、API 契约、Feature 当前有效文档
- 既有变更记录（含 ARCH-CHG-0001、ARCH-CHG-0002、FUNC-CHG-0001）与已批准的 ADR
- 新增第三方依赖、前端测试框架、CI/CD、容器或部署配置
- 新增独立的测试用例契约文档（测试用例规则写入 workflow.md 与共享模板）
- 修改 `.claude/settings.json` 权限、初始化 Git 仓库
- 为本次改版自举生成 Spec/Plan/测试用例文档或运行态 State
- 实际执行一次真实功能开发或缺陷修复工作流

## 5. 影响分析

- 架构影响：不改变系统运行时架构与模块边界；调整 AI 编码工作流的阶段顺序、HITL 门禁、Skill/Agent 职责与 State 契约，属于工程流程层变更。
- 模块依赖影响：无。工作流只读取/写入文档与 State，不引入模块间代码依赖。
- API 兼容性影响：无。
- 数据结构及数据迁移影响：无；`.claude/workflow/state/` 当前不存在，无运行态 State 迁移。
- 现有功能影响：无运行时行为变化；后续开发任务按新流程生成文档、审批与 State。
- 权限与安全影响：`test-agent` 保持只读；`test-case-agent` 不授予 Bash，只写测试用例文档；所有 HITL 在主对话完成；不涉及密钥或生产数据。
- 性能影响：多代理调用增加 token 消耗；通过阶段边界调用、Plan 步骤切片、重试上限与共享模板控制。
- 可维护性影响：Spec/Plan/测试用例模板集中到 `.claude/workflow/templates/`；流程协议集中在 `workflow.md`；State 为派生视图，可从文档、审批与验证证据重建。

## 6. 设计方案

- **编排模型**：Skill 在主对话中充当状态机，按阶段调用子代理；`state-agent` 是唯一 State 写入者，不调度代理；人工审批由主对话 `AskUserQuestion` 完成，子代理只返回问题、风险与审批摘要。
- **Full 流程**：`manage-agent`（需求 + 变更记录草案，Gate 1）→ `spec-agent`（变更级 Spec，Gate 2）→ `tech-agent`（技术设计/架构文档、API 契约、test-plan、必要 ADR，Gate 3）→ `plan-agent`（实施契约）→ `test-case-agent`（测试用例，Gate 4）→ 实现代理（TDD）→ `test-agent`（只读独立验证）→ `state-agent` 回填 plan 进度与 test-cases 证据并 finalize。
- **Lite 流程**：自然语言 bug → `plan-agent`（复现、根因、范围、风险标记、最小修复计划、变更记录草案）→ `test-case-agent`（测试用例，唯一 HITL）→ 单一技术栈实现代理（TDD）→ `test-agent` → `state-agent` 收敛。
- **测试代理拆分**：`test-case-agent` 负责编码前的 HITL 用例设计，只写变更级测试用例文档；`test-agent` 只读执行测试用例、test-plan 回归、构建/类型检查与验收矩阵，不设计用例。
- **文档与关联**：Feature 当前有效文档保持 `requirements.md`、`design.md`、`test-plan.md`、`api-contract.yaml`；变更级 Spec/Plan/测试用例放在 `changes/` 下并与变更记录双向链接；架构变更的需求与设计写入 `docs/architecture/changes/<NNNN-slug>.md`，Spec/Plan/测试用例使用点号后缀。
- **State 契约**：`stage` 为 `requirements | spec | design | plan | test-cases`；Full 5 个 State，Lite 2 个（plan/test-cases）；`next_stage` 扩展 `coding/verification/closure/none`；编码进度写入 plan State，验证证据写入 test-cases State；所有 State 满足条件后 finalize 置 done。
- **HITL 与退回**：Full 四道门禁；Lite 仅测试用例门禁。任何上游实质变化使下游旧批准失效；Plan 实质变化必须重新审批测试用例；Lite 越界硬停止并建议 Full。
- **变更管理衔接**：Full 由 `manage-agent` 创建变更记录，Lite 由 `plan-agent` 创建；完成后由 Skill 回填 §10/§11，未验证不得标记完成。

## 7. 约束与兼容性要求

- 必须保留的现有能力：`change-management` 流程与模板、模块边界规则、Feature/变更记录/ADR 的现有目录结构、前端构建与验证命令。
- 不允许修改的模块或接口：业务代码、既有模块/架构文档、既有变更记录与 ADR、`.claude/settings.json` 权限。
- 向后兼容要求：新工作流为增量能力；历史变更记录保留旧阶段与旧名称的事实描述，不回溯改写。
- 必须遵循的架构决策：ADR-0001（每个前端应用私有 vendor）；不得因本变更修改或绕过。
- 其他技术约束：中文文档；skill/agent 名称小写连字符；不新增顶层目录；`model: inherit`；子代理不能派生代理或直接向用户提问；新建/修改的 Skill 与 Agent 需新会话加载。

## 8. 实施任务

1. 记录历史文件 SHA-256 基线；创建本变更记录。
2. 创建/移动共享模板：`spec.md`、`plan.md`、`test-cases.md`、`state-file.md`；删除 tasks 模板。
3. 将 `docs/development/task-contract.md` 重命名为 `plan-contract.md` 并改写；测试用例规则写入 `workflow.md` 与模板。
4. 更新/新增 Agent：`state-agent`、`spec-agent`、`plan-agent`、`test-case-agent`、`test-agent`、`manage-agent`、`tech-agent`、`dotnet-agent`、`vue-agent`、`python-agent`；删除 `task-agent`。
5. 重写两个 Skill：Full 四道 HITL；Lite 直入 Plan、仅测试用例 HITL。
6. 重写 `docs/development/workflow.md`，更新 `AGENTS.md` 与现行文件链接。
7. 执行静态校验、链接检查、历史基线复核与纸面走查；回填 §10/§11，更新状态。

## 9. 验证方案

- 单元测试：不适用（配置与文档变更，无运行时代码）。
- 集成测试：不适用。
- 回归测试：确认未修改任何业务代码、既有模块/架构文档、历史变更记录或 ADR；实施前后对以下文件做 SHA-256 基线复核：
  - `docs/architecture/changes/0001-frontend-apps-scaffold.md`：`cc80a103646647052b4d556922bf8420866ccce5356358702c22d31dce5f6062`
  - `docs/architecture/changes/0002-ai-coding-workflow.md`：`8ce59939ceb0ea7ad8f72a2c69315601c2f90f7e514b34d4cb3222b8b9327cd0`
  - `docs/architecture/decisions/0001-per-app-vben-vendoring.md`：`915dae714cec63fb3348ad328d468b5650abded9a49fbacd3a9bdb873c8bfe2e`
  - `docs/modules/frontend/features/sso-login/requirements.md`：`2e281e2e6a255ae7786fb6daef1d373bb5adc8abb1d1cd659c5d55eb2971c67d`
  - `docs/modules/frontend/features/sso-login/design.md`：`ebf746471621b12a3a60469d76bbffff45191b04e3f520145d46307f125cd5f2`
  - `docs/modules/frontend/features/sso-login/test-plan.md`：`5a1c4cb7ced7ec45a6ec69a0003169c109a53633978e7d4d1c46d9eef275f2de`
  - `docs/modules/frontend/features/sso-login/changes/0001-sso-mock-login.md`：`7aafe6c582de2bb2fbcd08597b750f2d67702f2d0e54caba2a4e7d49f4a07e76`
- 架构约束测试：检查模块边界文档未被修改；Skill/Agent 只依赖公开文档与路径；未引入新顶层目录或依赖。
- 功能验收标准：
  1. 3 个 Skill（含 `change-management`）与 10 个 Agent 的 frontmatter 可解析，名称与文件/目录名一致，必需字段齐全。
  2. `test-agent` 保持只读工具集；`test-case-agent` 仅 `Read/Glob/Grep/Write/Edit`，不含 Bash。
  3. Full 流程为 manage→requirements→spec→tech→plan→test-cases→coding；Lite 流程为 plan→test-cases→coding；无 tasks 阶段。
  4. Full 5 个 State、Lite 2 个 State；`next_stage` 包含 `coding/verification/closure/none`；Skill、workflow.md、state-agent、State 模板枚举一致。
  5. 现行文件中无残留 `task-agent`、`tasks.md`、`tasks.state.md`、`task-contract` 等实现引用（历史记录除外）。
  6. 所有修改文档的相对链接有效；模板迁移后的链接深度正确。
  7. 纸面走查通过：Full 新功能、Full 架构变更、Lite 修复、Lite 越界停止、半完成 State 恢复。
- 新会话加载冒烟：新建/修改的 Skill/Agent 需重启 Claude Code 后验证可发现与调度；本次不实际执行（需用户确认）。

## 10. 最终实施结果

### 10.1 实际变更内容

- 按新图完成两条编码工作流：
  - Full：`manage-agent`（需求 + 变更记录草案，Gate 1）→ `spec-agent`（Gate 2）→ `tech-agent`（Gate 3）→ `plan-agent`（无门禁）→ `test-case-agent`（Gate 4）→ 实现代理 TDD → `test-agent` 独立验证 → `state-agent` 收敛。
  - Lite：自然语言缺陷直入 `plan-agent`（吸收复现、根因、范围与风险分析）→ `test-case-agent`（唯一 HITL）→ 单一技术栈实现 → `test-agent` → `state-agent` 收敛；无 Spec、无 Plan 门禁；越界硬停止并建议 Full。
- Agent 集合调整为 10 个：新增 `test-case-agent`；将 `spec-agent` 限定为 Full、`plan-agent` 改为 Full/Lite 共用；更新 `state-agent`、`test-agent`、`manage-agent`、`tech-agent`、`dotnet-agent`、`vue-agent`、`python-agent`；删除 `task-agent`。
- 建立共享模板 `.claude/workflow/templates/spec.md`、`plan.md`、`test-cases.md`，更新 `state-file.md`；删除完整流程的 tasks 模板与轻量流程的本地模板。
- `docs/development/task-contract.md` 重命名并改写为 `docs/development/plan-contract.md`，Plan 成为唯一实施契约；测试用例规则写入 `workflow.md` 与共享模板，未新增独立测试用例契约文档。
- 重写 `docs/development/workflow.md`；更新 `AGENTS.md` 工作流入口与 `plan-contract.md` 链接；清理现行文件中的 task 实现引用。
- Full State 为 5 个（requirements/spec/design/plan/test-cases），Lite 为 2 个（plan/test-cases）；`coding/verification/closure` 仅作为索引 `next_stage` 的执行阶段，不创建 State 文件。

### 10.2 修改涉及的模块和文件

- 新增/迁移：`.claude/agents/test-case-agent.md`；共享模板 `.claude/workflow/templates/spec.md`、`plan.md`（由轻量流程模板迁移）、`test-cases.md`；`docs/development/plan-contract.md`（由 `task-contract.md` 重命名改写）；本变更记录。
- 更新：`.claude/agents/state-agent.md`、`.claude/agents/manage-agent.md`、`.claude/agents/spec-agent.md`、`.claude/agents/tech-agent.md`、`.claude/agents/plan-agent.md`、`.claude/agents/test-agent.md`、`.claude/agents/dotnet-agent.md`、`.claude/agents/vue-agent.md`、`.claude/agents/python-agent.md`、`.claude/skills/coding-workflow-full/SKILL.md`、`.claude/skills/coding-workflow-lightweight/SKILL.md`、`.claude/workflow/templates/state-file.md`、`docs/development/workflow.md`、`AGENTS.md`。
- 删除：`.claude/agents/task-agent.md`、`.claude/skills/coding-workflow-full/templates/tasks.md`、`.claude/skills/coding-workflow-lightweight/templates/spec.md`、`.claude/skills/coding-workflow-lightweight/templates/plan.md`、`docs/development/task-contract.md`。

### 10.3 测试与验证结果

- 静态结构校验：10 个 Agent 与 3 个 Skill（含 `change-management`）的 YAML frontmatter 解析成功；名称与文件名/目录名一致；所有 Agent 使用 `model: inherit`；`test-agent` 工具集为 `Read, Glob, Grep, Bash`；`test-case-agent` 工具集为 `Read, Glob, Grep, Write, Edit`（无 Bash）。
- 链接检查：扫描仓库 Markdown（排除 `vendor/` 与 `node_modules/`，忽略代码块），41 个相对链接全部可解析。
- 枚举一致性：`stage`、`status`、`next_stage` 在 Skill、`workflow.md`、`state-agent` 与 State 模板中一致；Full 5 个 State、Lite 2 个 State；执行阶段仅出现在 `next_stage`。
- 清理检查：现行工作流文件中无 `task-agent`、`tasks.md`、`tasks.state.md`、`task-contract` 的实现级残留；仅本记录和历史 ARCH-CHG-0002 保留描述。`.claude/workflow/state/` 不存在，未生成运行态 State。
- 历史基线复核：7 个历史文件（ARCH-CHG-0001/0002、ADR-0001、SSO Feature 的 requirements/design/test-plan/历史变更）SHA-256 与实施前基线全部一致，未改写历史记录或已批准 ADR。
- 范围复核：`apps/`、`aspnet-core/`、`fast-api/` 下排除 `node_modules/`、`vendor/`、构建产物与缓存后，未发现较本记录创建时间更晚的受管文件；现有模块/架构文档与 `docs/architecture/decisions/` 未被修改；`.claude/settings.json` 不存在，未初始化 Git。
- 纸面走查（静态推演，非真实执行）5 项全部通过：
  1. Full 新功能：Gate 1→2→3→Plan（无门禁）→Gate 4→编码→record-implementation→独立验证 PASS→closure→finalize。
  2. Full 架构变更：requirements 与 design 指向同一变更记录的不同章节、State 与审批分开；Spec/Plan/测试用例使用点号后缀；四道门禁顺序正确。
  3. Lite 无风险修复：Plan（无 Spec、无 Plan 门禁）→测试用例唯一 HITL→编码→验证→finalize；仅 2 个 State。
  4. Lite 越界：预检或 `plan-agent` 适用性检查硬停止，建议以新编号转 Full；无「接受风险继续」路径。
  5. 半完成恢复：test-cases 待审批、plan blocked、编码未验证等状态可经 `scan` 与 `next_stage` 区分并恢复到 gate/coding/verification/closure。
- 未执行：真实端到端工作流、新会话 Agent/Skill 发现与调度冒烟、前端构建/类型检查、.NET/Python 构建与测试。仓库当前无可用 .NET/Python 工程且前端无单测框架；本记录不声称这些验证通过。

### 10.4 与原计划的差异

以下为实施中发现并修正的契约缺口，均在已批准范围内，未扩大交付面：

- 补充 Plan 步骤状态同步规则：Skill 在调度前置 `in_progress`、`record-implementation` 成功后置 `done`、阻塞置 `blocked`；实现代理不得修改 Plan。
- 修复审批与恢复死锁：`record-implementation` 与 `record-test` 允许「已有效批准且状态为 `in_progress` 或 `blocked`」的测试用例 State；`test-agent` 允许对上一轮 FAIL 后的 `blocked` 状态复验；避免验证失败后无法继续。
- 明确先记录证据再重置：实现阻塞先 `record-implementation` 写入 State，再改 Plan 状态；测试 BLOCKED 先 `record-test` 记录，再按需把 test-cases 置回 `waiting_approval`。
- 明确 Plan 重做不进入审批：上游变化导致 Plan 重做时，`plan` State 保持 `in_progress`，完成判定以当前 Plan 步骤为准。
- 强化 `change_id` 唯一性：按 `FUNC-CHG` / `MOD-CHG` / `ARCH-CHG` 前缀全仓库唯一，变更记录文件名使用同一序号。
- 澄清 State 字段语义：`depends_on` 使用阶段名，`source_docs` 使用上游文档路径；架构变更的 requirements/design 使用同一文件路径，章节锚点写入关联文档表。
- 消除 Plan 与测试用例的循环引用：Plan 只映射 `FR/AC` 与 Spec/设计章节，不预填尚不存在的 `TC-*`；测试用例由 `test-case-agent` 反向映射。
- 收紧 `finalize`：拒绝任何 `cancelled`/`blocked` 阶段以及仍为 `pending`/`waiting_approval` 的阶段；要求变更记录已完成且 §10/§11/§12 满足条件。
- 清理重复的恢复说明，区分 `overall_status: blocked` 与 `next_stage` 执行阶段；统一 State 模板枚举占位格式。

### 10.5 遗留问题

- 新建/修改的 Skill 与 Agent 需要新会话才能被 Claude Code 重新发现；本次仅做文件级静态校验，未执行新会话加载冒烟。当前会话的 Agent 列表仍显示旧条目，不能作为发现结果。
- 仓库未初始化 Git，无法基于 diff 自动审计改动范围；本次以文件清单、哈希基线与业务目录时间检查相互印证。
- `.NET` 与 `Python` 当前无可构建工程，前端无单元测试框架；真实实现验证需在后续具体变更中按 `test-agent` 与测试用例执行，本次不能替代。
- 手工用例缺少可核验证据机制；按新契约此类用例只能记为 `UNVERIFIED/BLOCKED` 并阻止 finalize，需在后续变更中逐步改为可自动验证。
- 本变更为工具链交付，未自举生成 ARCH-CHG-0003 的 Spec/Plan/测试用例文档或运行态 State；后续真实变更必须按新流程执行。

### 10.6 不涉及范围遵守情况

- 未修改 `apps/`、`aspnet-core/`、`fast-api/` 的业务代码、运行配置或依赖。
- 未修改现有模块/架构设计、API 契约或 Feature 当前有效文档。
- 未改写 ARCH-CHG-0001/0002、既有 Feature 历史变更或已批准的 ADR；基线哈希复核一致。
- 未新增第三方依赖、测试框架、CI、容器或部署配置；未新增独立测试用例契约文档。
- 未初始化 Git，未创建或修改 `.claude/settings.json`，未生成 `.claude/workflow/state/`。

## 11. 文档更新记录

- 2026-12-13：创建本变更记录与设计方案，记录历史文件 SHA-256 基线。
- 2026-12-13：重写 `docs/development/workflow.md`，新增 `docs/development/plan-contract.md`，更新 `AGENTS.md`；新增/更新两个入口 Skill、10 个 Agent 与共享 Spec/Plan/测试用例/State 模板；删除 task 阶段相关文件与旧契约。
- 2026-12-13：完成静态校验、链接检查、枚举一致性检查、历史哈希复核与 5 项纸面走查；回填本节与 §10，当前状态更新为「已完成」。

## 12. 关联信息

- 相关需求：用户提供的「编码工作流」新版设计图（Full：需求→Spec→技术设计→Plan→测试用例→编码；Lite：Plan→测试用例→编码）
- 相关架构决策：无（遵循 ADR-0001，未修改）
- Git 分支：未初始化 Git 仓库
- Pull Request：无
- Git Commit：无
- 工作流 State：本变更为工具链交付，不启动运行态 State 目录
