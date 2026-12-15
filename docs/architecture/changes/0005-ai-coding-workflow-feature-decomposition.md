# 变更记录

## 1. 基本信息

- 变更编号：ARCH-CHG-0005
- 变更名称：AI 编码工作流功能拆分阶段（feature-agent、Gate 2 与 5 道门禁）
- 变更类型：架构变更（工程流程与 AI Coding 工具链）
- 当前状态：已完成
- 创建时间：2026-12-13
- 关联变更：ARCH-CHG-0004（测试三代理与逐步骤红绿循环；本变更保留其测试架构，只调整后续新变更的阶段与门禁编号）
- 关联架构决策（ADR）：无（遵循 ADR-0001，不修改）

## 2. 变更背景与原因

ARCH-CHG-0004 完成后，Full 流程为「需求（Gate 1）→ Spec（Gate 2）→ 技术设计（Gate 3）→ Plan → 测试用例（Gate 4）→ 按步骤 TDD → 最终验证」，Full 有 4 道 HITL 门禁与 5 个 State。

用户提供的新架构图（图 #5）在需求与 Spec 之间新增「功能拆分」阶段：

```text
manage agent（需求，HITL）
  → feature agent（功能拆分，HITL）
  → Spec agent（HITL）
  → Architecture/Technical Design agent（HITL）
  → plan agent
  → test agent（测试用例，HITL）
  → coding（.Net / vue / python agent）→ Test(TDD)
  → state-agent 递归更新
```

现有工作流没有功能拆分文档、`feature-agent`、feature State 或对应门禁，导致：

- 已批准需求无法在进入 Spec 前形成可评审的功能切片基线；
- 需求到 Spec、设计、Plan 与测试用例之间缺少 `FR/AC → FS → Spec/AC-S → Plan/TC` 的追踪链；
- 无法在编码前以人工门禁确认功能范围、模块/Feature 归属、跨模块依赖与新契约风险；
- 新图的 5 个 HITL 节点与现有 4 道门禁不一致，State 阶段集合与完成判定需要同步扩展。

目标：新增变更级功能拆分文档与 `feature-agent`，把 Full 重排为 5 道门禁与 6 个 State，保留三个测试代理与逐步骤 TDD 循环，Lite 保持 2 个 State、1 道门禁。功能拆分文档是上游拆分基线，不引入第三个实施契约。

## 3. 变更内容

- 新增 `feature-agent`：
  - 仅用于 Full，位于需求之后、Spec 之前；
  - 基于已批准需求生成 `FS-*` 功能切片、模块/Feature 映射、边界/依赖、覆盖矩阵、风险与不涉及范围；
  - 只写变更级 `<NNNN-slug>.features.md`，不写 Spec/设计/Plan/测试用例/代码/State/变更记录；
  - 不创建目录、不修改当前模块/Feature 文档、不自行批准、不使用 Bash。
- 新增功能拆分模板 `.claude/workflow/templates/features.md`，包含架构变更专用的「功能影响 / 不做拆分」章节。
- 功能拆分文档路径：
  - 功能/模块变更：`docs/modules/<module>/features/<feature>/changes/<NNNN-slug>.features.md`；
  - 架构变更：`docs/architecture/changes/<NNNN-slug>.features.md`。
- Full 门禁重排为 5 道：
  - Gate 1 需求、Gate 2 功能拆分、Gate 3 Spec、Gate 4 技术设计、Gate 5 测试用例；
  - Plan 仍无人工门禁；
  - Gate 1 批准后变更记录为「已批准」，Gate 4 批准后为「进行中」，Gate 2/3/5 保持当前状态。
- Full State 扩展为 6 个：`requirements`、`feature`、`spec`、`design`、`plan`、`test-cases`。
  - `feature` 的 owner 为 `feature-agent`，初始 `waiting_approval`、`approval_required: true`；
  - `depends_on`：`feature→[requirements]`、`spec→[feature]`，其余顺延；
  - `next_stage` 增加 `feature`，Full 批准推进为 `requirements→feature→spec→design→plan→test-cases→coding`；
  - `finalize` 要求 6 个 State 与 feature 文档/Gate 2 审批。
- 追踪链与失效链：
  - 需求、功能拆分、Spec、设计、Plan、测试用例之间建立 `FS-*` 双向关联；
  - 需求变化使功能拆分、Spec、设计、测试用例失效；功能拆分变化使 Spec、设计、测试用例失效；Spec/设计/Plan 变化按现有链级联。
- 保留 ARCH-CHG-0004 的三测试代理与按 Plan 步骤循环：
  - `test-case-design-agent` 对应 Gate 5 的测试用例与测试实现映射；
  - `test-case-impl-agent` 红测 → 产品代理 → `test-case-execution-agent` 绿测/最终验证；
  - Plan 仍是产品实施契约，测试实现映射仍是测试实施契约。
- Lite 不变：仍为 Plan → 唯一测试用例 HITL → 按步骤 TDD → 最终验证；不读取/创建功能拆分文档。命中功能拆分、新功能或跨 Feature 扩张时硬停止并升级 Full，新变更从需求阶段开始并必须经过 Gate 2。
- 更新 State 代理/模板、上游代理、测试代理、两个工作流 Skill、`workflow.md`、`plan-contract.md`、`AGENTS.md` 与 spec/plan/test-cases 模板。

## 4. 变更范围

### 4.1 涉及范围

- 涉及模块：无（开发工具链与流程文档）
- 涉及功能：Full 流程的功能拆分、5 道门禁、6 个 State、FS 追踪与失效链；Lite 的功能扩张硬停止说明
- 涉及组件：
  - 新增：`.claude/agents/feature-agent.md`、`.claude/workflow/templates/features.md`、本变更记录
  - Agent：`state-agent`、`manage-agent`、`spec-agent`、`tech-agent`、`plan-agent`、`test-case-design-agent`、`test-case-impl-agent`、`test-case-execution-agent`
  - Skill：`coding-workflow-full`、`coding-workflow-lightweight`、`test-case-design`（如 `test-case-impl`/`test-case-execution` 存在 Gate 引用则同步）
  - 模板：`state-file.md`、`spec.md`、`plan.md`、`test-cases.md`
  - 文档：`docs/development/workflow.md`、`docs/development/plan-contract.md`、`AGENTS.md`
- 涉及 API：无
- 涉及数据库：无
- 涉及基础设施：无运行时基础设施；仅本地 Claude Code 工具配置与工作流文档

### 4.2 不涉及范围

- `apps/`、`aspnet-core/`、`fast-api/` 的任何业务代码、运行配置、工程或依赖
- 既有模块/架构设计、API 契约、Feature 当前有效文档、历史变更记录、已批准 ADR
- 新增模块、Feature 目录、顶层目录或业务文件
- 新增测试框架、测试工程、测试依赖、CI/CD、容器或部署配置
- 修改三个测试代理的职责、工具边界、逐步骤红绿循环、测试指纹或两个实施契约
- 改变 Lite 的 2 个 State、唯一门禁或升级语义（仅补充功能扩张硬停止说明）
- `docs/development/testing-strategy.md` 内容、`docs/excalidraw/*`
- 初始化 Git、修改或创建 `.claude/settings.json`、创建运行态 `.claude/workflow/state/`
- 为 ARCH-CHG-0005 自举生成 features/Spec/Plan/测试用例/State，或执行真实功能开发

## 5. 影响分析

- 架构影响：不改变系统运行时架构与模块边界；在工程流程层新增一个功能拆分阶段、一个代理、5 道门禁与 6 个 State，属于 AI Coding 工具链变更。
- 模块依赖影响：无代码依赖。feature-agent 只读需求/模块/架构文档，只写变更级功能拆分文档；不引入模块间耦合。
- API 兼容性影响：无。
- 数据结构及数据迁移影响：无业务数据。State 是派生进度视图，当前不存在运行态 State 目录，无需迁移；新变更使用 6 阶段 schema。
- 现有功能影响：无运行时行为变化；后续 Full 变更多一次功能拆分产出与 Gate 2 审批，Lite 行为不变。
- 权限与安全影响：feature-agent 无 Bash，不能创建目录、修改当前 Feature 文档或自行批准；跨模块、新契约与安全风险在 Gate 2 由人工裁决。
- 性能影响：Full 每个变更增加一次代理调用与一次 HITL；token 成本上升。通过允许粗粒度单切片、控制文档篇幅与避免重复技术设计内容缓解。
- 可维护性影响：功能拆分集中在一个变更级文档，便于需求到测试的追踪；历史记录和 ADR 不回写。

## 6. 设计方案

### 6.1 Full 链路

```text
manage-agent → requirements + 变更记录草案        Gate 1
feature-agent → <NNNN-slug>.features.md           Gate 2
spec-agent → <NNNN-slug>.spec.md                  Gate 3
tech-agent → design + api-contract/test-plan/ADR  Gate 4
plan-agent → <NNNN-slug>.plan.md                  无门禁
test-case-design-agent → test-cases + 映射          Gate 5
每个 Plan 步骤：impl 红测 → 产品实现 → execution 绿测
全部步骤：execution final → record-test/finalize
```

### 6.2 门禁与变更记录状态

| Gate | 阶段 | 批准对象 | 变更记录状态 |
| --- | --- | --- | --- |
| Gate 1 | requirements | 需求 + 变更记录草案 | 已批准 |
| Gate 2 | feature | `<NNNN-slug>.features.md` | 保持已批准 |
| Gate 3 | spec | `<NNNN-slug>.spec.md` | 保持已批准 |
| Gate 4 | design | 设计 + 契约/test-plan/ADR | 进行中 |
| Gate 5 | test-cases | 测试用例 + 测试实现映射 | 保持进行中 |

### 6.3 State schema

| stage | owner_agent | depends_on（Full） | 初始状态 | approval_required |
| --- | --- | --- | --- | --- |
| requirements | manage-agent | [] | waiting_approval | true |
| feature | feature-agent | [requirements] | waiting_approval | true |
| spec | spec-agent | [feature] | waiting_approval | true |
| design | tech-agent | [spec] | waiting_approval | true |
| plan | plan-agent | [design] | in_progress | false |
| test-cases | test-case-design-agent | [plan] | waiting_approval | true |

Full `record-approval` 推进：requirements→feature、feature→spec、spec→design、design→plan、test-cases→coding。Lite 仍为 `plan`、`test-cases` 两个 State。

### 6.4 功能拆分契约

- 文档只描述功能切片与边界，不描述技术方案、API schema、数据模型、Plan 步骤或测试用例。
- 每个 FR/AC 至少映射一个 `FS-*`；每个 `FS-*` 必须有来源；无法拆分的项必须说明原因。
- 模块/Feature 映射只引用现有文档；新模块、新目录、新契约作为待确认建议，不在 Gate 2 创建。
- 架构变更必须填写「功能影响 / 不做拆分」；不做拆分时给出理由与受影响模块/Feature 列表。
- 风险类型至少覆盖 `module_boundary`、`cross_module`、`new_contract`、`no_decomposition`、`scope`。

### 6.5 失效与恢复

- 需求实质变化：Gate 1 重审，feature/Spec/设计/测试用例失效，Plan 重做。
- 功能拆分实质变化：Gate 2 重审，Spec/设计/测试用例失效，Plan 重做。
- Spec 实质变化：Gate 3 重审，设计/测试用例失效，Plan 重做。
- 设计实质变化：Gate 4 重审，测试用例失效，Plan 重做。
- Plan 实质变化：测试用例与测试实现映射失效，重新 Gate 5。
- 失效 State 通过 `state-agent create` 置回 `waiting_approval`；旧审批保留为历史，不得绕过新一轮批准。
- 恢复时 `next_stage: feature` 重新 Gate 2；`finalize` 缺少 feature State 或审批时拒绝完成。

## 7. 约束与兼容性要求

- 必须保留的现有能力：变更管理模板与流程、模块边界、Feature/变更记录/ADR 目录结构、三个测试代理与逐步骤红绿循环、两个实施契约、Lite 的 2 个 State/1 道门禁。
- **不变量更新**：自 ARCH-CHG-0005 起，Full 流程以 **5 道 HITL 门禁（Gate 1–5）** 与 **6 个 State（requirements、feature、spec、design、plan、test-cases）** 为准。该约定取代 ARCH-CHG-0004 中「Full 4 道门禁、5 个 State」的当前约定，仅对 0005 之后启动的新变更生效；0004 及更早变更记录的历史正文保持原样，不回填、不改写。
- 不允许修改的模块或接口：业务代码、现有模块/架构设计、API 契约、历史变更记录、已批准 ADR、`.claude/settings.json`。
- 向后兼容要求：历史记录保留旧门禁编号与 State 数量的事实描述；新工作流从新变更开始生效。
- 必须遵循的架构决策：ADR-0001（每应用私有 vendor）；不得修改历史 ADR。
- 其他技术约束：
  - 中文 Markdown；Agent/Skill 名称小写连字符；Agent `model: inherit`；
  - feature-agent 工具集为 `Read, Glob, Grep, Write, Edit`，无 Bash；
  - 子代理不能派生代理或直接向用户提问；
  - 新增/修改的 Agent/Skill 需要新 Claude Code 会话加载；
  - 不新增 State 动作；`record-implementation` 仍只使用 `evidence_phase: red | complete`。

## 8. 实施任务

1. 记录历史文件 SHA-256 基线；创建本变更记录。
2. 创建 `feature-agent` 与 `features.md` 模板。
3. 更新 `state-agent` 与 `state-file.md` 模板（6 阶段、枚举、依赖、推进、finalize）。
4. 更新 `manage-agent`、`spec-agent`、`tech-agent`、`plan-agent`。
5. 更新三个测试代理、`test-cases.md` 模板与 `test-case-design` 阶段 Skill。
6. 更新 Full Skill 的阶段、5 道门禁、恢复与失效链；补 Lite 的功能拆分硬停止说明。
7. 更新 `workflow.md`、`plan-contract.md`、`AGENTS.md`、`spec.md`、`plan.md` 模板。
8. 执行跨文件 Gate/State/枚举审计、链接检查、历史哈希复核与纸面走查。
9. 回填 §10/§11 并更新状态。

## 9. 验证方案

- 单元测试：不适用（配置与文档变更，无运行时代码）。
- 集成测试：不适用。
- 回归测试：确认未修改业务代码、既有模块/架构文档、历史变更记录或 ADR；实施前后复核以下 SHA-256 基线：
  - `docs/architecture/changes/0001-frontend-apps-scaffold.md`：`cc80a103646647052b4d556922bf8420866ccce5356358702c22d31dce5f6062`
  - `docs/architecture/changes/0002-ai-coding-workflow.md`：`8ce59939ceb0ea7ad8f72a2c69315601c2f90f7e514b34d4cb3222b8b9327cd0`
  - `docs/architecture/changes/0003-ai-coding-workflow-redesign.md`：`620efef05c4a9c93843d9fe6fd8b8e39a99835332350eee096a3cacf21aaad5b`
  - `docs/architecture/changes/0004-ai-coding-workflow-test-agents.md`：`f88cd8769ec4da3c6c7ab5c1c0c0f1052ee89ede02decb1c8956caaee1e19053`
  - `docs/architecture/decisions/0001-per-app-vben-vendoring.md`：`915dae714cec63fb3348ad328d468b5650abded9a49fbacd3a9bdb873c8bfe2e`
  - `docs/modules/frontend/features/sso-login/api-contract.yaml`：`c3e0e0f3b931d8db2fbd4d7a999b70146b45ce087c447a7adbab381c0b912e9e`
  - `docs/modules/frontend/features/sso-login/changes/0001-sso-mock-login.md`：`7aafe6c582de2bb2fbcd08597b750f2d67702f2d0e54caba2a4e7d49f4a07e76`
  - `docs/modules/frontend/features/sso-login/design.md`：`ebf746471621b12a3a60469d76bbffff45191b04e3f520145d46307f125cd5f2`
  - `docs/modules/frontend/features/sso-login/requirements.md`：`2e281e2e6a255ae7786fb6daef1d373bb5adc8abb1d1cd659c5d55eb2971c67d`
  - `docs/modules/frontend/features/sso-login/test-plan.md`：`5a1c4cb7ced7ec45a6ec69a0003169c109a53633978e7d4d1c46d9eef275f2de`
  - `docs/modules/file/features/tags/{api-contract.yaml,design.md,requirements.md,test-plan.md}`：空文件，SHA-256 均为 `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`
- 架构约束测试：检查现行文件中的代理/工具/Gate/State 引用一致性；确认未引入新顶层目录、测试框架、依赖或业务代码。
- 功能验收标准：
  1. 12 个 Agent 与 6 个 Skill 的 frontmatter 可解析；名称与文件名/目录一致；所有 Agent `model: inherit`。
  2. `feature-agent` 工具集为 `Read, Glob, Grep, Write, Edit`，无 Bash；测试三代理工具边界不变。
  3. 现行 Full 文档为 5 道门禁、6 个 State；`stage` 含 `feature`；Full `depends_on` 与 `next_stage` 与 §6.3 一致；无 Gate 6。
  4. 功能拆分文档在 manage/spec/tech/plan/test 代理、Full Skill、workflow、模板与 State 中均有输入/关联；`FS-*` 覆盖 FR/AC。
  5. Lite 仍为 2 个 State、1 道门禁，且明确不读取/创建 features 文档；升级 Full 从需求阶段开始并经过 Gate 2。
  6. 历史 0001–0004、ADR、模块 Feature 文档与 excalidraw 未被修改；业务代码未修改；`.claude/settings.json` 仍不存在；无运行态 State。
  7. 纸面走查：新 Full 功能、架构变更、需求/功能/Spec/设计/Plan 失效、Lite 缺陷、恢复、遗漏 FS、finalize 缺 State。
- 新会话加载冒烟：新增/修改的 Agent/Skill 需重启 Claude Code 后验证；本次不实际执行，需用户后续确认。

## 10. 最终实施结果

- 实际变更内容：
  - Full 流程新增 Gate 2 功能拆分阶段，链路调整为：需求 → 功能拆分 → Spec → 技术设计 → Plan（无门禁）→ 测试用例 → 逐步骤 TDD → 最终独立验证 → 收尾；Full 共 5 道 HITL 门禁、6 个 State，Lite 保持 `plan` / `test-cases` 2 个 State 与唯一 HITL。
  - 新增 `feature-agent` 与 `.claude/workflow/templates/features.md`；功能拆分文档是 Gate 2 批准的上游拆分基线，用于 `FR/AC → FS → Spec 章节/AC-S → 设计 → Plan 步骤/TC` 追踪，明确不是第三个实施契约。
  - State 代理与模板增加 `feature` 阶段、owner、`depends_on`、初始状态、`next_stage` 与 6 State finalize 条件；架构变更的 features 文档使用 `.features.md` 点号后缀。
  - 上游代理（manage/spec/tech/plan）、测试三代理、两个 coding-workflow Skill、`test-case-design` 阶段 Skill、`workflow.md`、`plan-contract.md`、`AGENTS.md` 与 spec/plan/test-cases 模板完成功能拆分输入、`FS-*` 追踪、Gate 重编号、失效链与失败归属接线。
  - 保留 ARCH-CHG-0004 的三测试代理、按 Plan 步骤红测/绿测循环、测试文件指纹与产品/测试两个实施契约。
- 修改涉及的模块和文件（共 21 个：3 个新增、18 个更新）：
  - 新增：`.claude/agents/feature-agent.md`、`.claude/workflow/templates/features.md`、`docs/architecture/changes/0005-ai-coding-workflow-feature-decomposition.md`。
  - 更新 Agent：`.claude/agents/state-agent.md`、`manage-agent.md`、`spec-agent.md`、`tech-agent.md`、`plan-agent.md`、`test-case-design-agent.md`、`test-case-impl-agent.md`、`test-case-execution-agent.md`。
  - 更新 Skill：`.claude/skills/coding-workflow-full/SKILL.md`、`.claude/skills/coding-workflow-lightweight/SKILL.md`、`.claude/skills/test-case-design/SKILL.md`。
  - 更新模板：`.claude/workflow/templates/state-file.md`、`test-cases.md`、`spec.md`、`plan.md`。
  - 更新文档：`AGENTS.md`、`docs/development/workflow.md`、`docs/development/plan-contract.md`。
- 测试结果：
  - 本次不涉及运行时代码，未运行单元/集成/端到端测试或构建；以下为实际执行的静态验证，不声称真实测试或新会话加载通过。
  - 结构：12 个 Agent 与 6 个 Skill 的 frontmatter 全部可解析，`name` 与文件名/目录一致，所有 Agent 为 `model: inherit`；`feature-agent` 工具集为 `Read, Glob, Grep, Write, Edit`（无 Bash）；测试三代理工具边界未变。
  - 门禁/State：现行文件仅出现 Gate 1–5，无 Gate 6；Full 为 5 道门禁、6 个 State，Lite 为 1 道 HITL、2 个 State；`stage` / `next_stage` 枚举含 `feature`，Full `depends_on` 为 feature→[requirements]、spec→[feature]，`next_stage` 推进与 §6.3 一致；`finalize` 要求 6 个 State 与 feature 文档/Gate 2 审批。
  - 功能拆分接线：manage/spec/tech/plan/state/测试三代理、Full Skill、workflow、plan-contract、AGENTS 与 spec/plan/test-cases/state 模板均包含 features 文档、`FS-*` 或 Gate 2 关联；`test-case-impl` 与 `test-case-execution` 阶段 Skill 未发现 Gate 引用，按计划保持原样。
  - 引用清理：grep 未发现 `requirements→spec` 旧链路、Gate 6、四道门禁/5 个 State 等现行残留；Gate 4 仅保留技术设计语义。
  - 链接：变更涉及的 Markdown 相对链接全部存在。
  - 历史与范围：188 个历史基线文件（ARCH-CHG-0001～0004、ADR-0001、SSO Feature 文档、空占位文档、excalidraw 等）SHA-256 全部一致；自基线以来仅上述 21 个计划内文件变更，`apps/`、`aspnet-core/`、`fast-api/`、`docs/excalidraw/`、`docs/development/testing-strategy.md`、既有模块/架构文档与 ADR 未修改；`.claude/settings.json`、运行态 `.claude/workflow/state/` 与 `.git` 均不存在；无新增顶层目录。
  - 纸面走查（均通过）：
    1. 新 Full 功能：Gate 1 → Gate 2 → Gate 3 → Gate 4 → Plan → Gate 5 → 每步 red/complete → final → finalize 6 State。
    2. 架构变更：requirements/design 同记录章节，features/spec/plan/test-cases 点号后缀，feature 文档含「功能影响 / 不做拆分」。
    3. 需求失效：feature/spec/design/test-cases 回 `waiting_approval`，Plan 重做。
    4. 功能拆分失效：Spec/设计/测试用例失效，Plan 重做；编码/验证发现缺口回 `feature-agent` + Gate 2。
    5. 多模块/新契约风险：feature-agent 仅在 Gate 2 提出建议，不创建目录、不修改当前 Feature 文档。
    6. Lite 缺陷：无 features 文档/feature State/Gate 2，仍 2 个 State；命中功能扩张硬停止并升级 Full（新编号、从需求阶段开始、必须经过 Gate 2）。
    7. 恢复：`next_stage: feature` 重新 Gate 2；`coding` 按 red checkpoint 续跑；`verification` 重新 final；缺少 feature State 或审批时 finalize 拒绝完成。
    8. 最终验证发现遗漏 `FS-*`：执行代理记 `BLOCKED`，回 `feature-agent` + Gate 2 并按失效链级联，不得直接补测试绕过。
- 与原计划的差异：
  - 无实质差异；21 个文件与计划一致。
  - `test-case-impl` 与 `test-case-execution` 阶段 Skill 经检查无 Gate 引用，按计划「无引用则不改」保持原样。
  - 新会话 Agent/Skill 加载冒烟按计划未执行，留待用户重启会话后确认。
- 遗留问题：
  - 新增/修改的 Agent 与 Skill 需新 Claude Code 会话加载，静态校验通过不等于加载成功。
  - 未进行真实业务构建或测试；本次仅工具链与文档变更，不涉及运行时代码。
  - ARCH-CHG-0001～0004 等历史记录保留旧门禁编号与 State 数量，属预期；新约定仅对 0005 之后启动的新变更生效。
  - 未创建运行态 State；新流程需在后续真实变更中首次完整走通。

## 11. 文档更新记录

- 2026-12-13：创建本变更记录；记录历史文件 SHA-256 基线。
- 2026-12-13：新增 `feature-agent` 与功能拆分模板；更新 State 代理/模板、上游代理、测试三代理、两个 coding-workflow Skill 与 `test-case-design` 阶段 Skill；重排 Full 为 5 道门禁、6 个 State 并接入 `FS-*` 追踪。
- 2026-12-13：更新 `AGENTS.md`、`docs/development/workflow.md`、`docs/development/plan-contract.md` 与 spec/plan/test-cases 模板；完成静态验证与纸面走查，回填 §10/§11，状态改为「已完成」。

## 12. 关联信息

- 相关需求：用户提供的功能拆分工作流架构图（图 #5；feature agent、5 道 HITL、coding TDD、state-agent 递归更新）
- 相关架构决策：无（遵循 ADR-0001，未修改）
- Git 分支：未初始化 Git 仓库
- Pull Request：无
- Git Commit：无
- 工作流 State：本变更为工具链交付，不启动运行态 State 目录；示例阶段集合见 §6.3
