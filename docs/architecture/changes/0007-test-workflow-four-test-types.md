# 测试流程收口为四类测试与测试代理/Skill 优化

> 变更编号：ARCH-CHG-0007
> 状态：已完成（2026-12-14 批准并实施，静态验证与工具自测通过）
> 设计范围：将工作流测试类型唯一收口为 Unit Test、Integration Test、Static Analysis、Build Verification 四类；同步优化测试相关 Agent、Skill、模板、manifest schema/lint 与当前有效文档。
> 前提约束：保留 ARCH-CHG-0004/0005/0006 建立的三测试代理职责边界、Full 五道门禁 / Lite 唯一 HITL、Full 6 / Lite 2 个 State、按 Plan 步骤串行 TDD、runner 唯一执行、reducer 裁决与 `TEST-EVIDENCE` 受保护区块。
> 已确认决策（2026-12-14 人工确认）：① manifest 四值枚举并同步收紧 schema/lint 校验与工具自测；② 用例按四类型编号 `TC-U / TC-I / TC-SA / TC-BV`，正向/负向/边界/回归/一致性作为覆盖意图标签；③ 手工验证移出测试流程，不再产生 `manual` 用例或 `UNVERIFIED` 结论。

## 1. 基本信息

- 变更编号：ARCH-CHG-0007
- 变更名称：测试流程收口为四类测试与测试代理/Skill 优化
- 变更类型：架构变更（AI 编码工作流 / 测试类型契约、测试代理与阶段 Skill）
- 当前状态：已完成（2026-12-14 获人工批准，按 §8 实施并完成 §9 静态验证与工具自测）
- 创建时间：2026-12-14
- 关联变更：
  - ARCH-CHG-0004：建立 `test-case-design-agent`、`test-case-impl-agent`、`test-case-execution-agent` 三代理、按 Plan 步骤的红绿循环与测试文件指纹。
  - ARCH-CHG-0005：建立 Full 五道人工门禁、六个 State 与功能拆分。
  - ARCH-CHG-0006：建立 manifest/runner/reducer、`junit-xml` / `exit-code` adapter、运行结果快照、State 受保护证据区与最终校验；本次在其之上**收窄并封闭测试类型契约**，不改变运行结果快照、reducer 裁决枚举与 State 证据区格式。
- 关联架构决策（ADR）：无。本变更不新增 ADR，不修改既有 ADR。
- 已确认决策：
  1. **Manifest 强制枚举 + 工具校验**：`kind` 仅允许四类值；更新 `test-manifest.schema.json` 与 `manifest.py`，校验类型与 adapter/expected/指纹组合，并补工具自测。
  2. **用例按四类型编号**：`TC-U-*`（Unit）、`TC-I-*`（Integration）、`TC-SA-*`（Static Analysis）、`TC-BV-*`（Build Verification）；正向/负向/边界/回归/一致性保留为覆盖意图标签。
  3. **手工移出测试流程**：测试只含四类；无法由四类覆盖的必需验收由设计代理返回 `needs_input`，不得用 Gate 5 批准绕过，不再产生 `manual` 用例或 `UNVERIFIED` 测试结论。
- 备注：本记录已获人工批准并完成实施；实际实施结果、差异与验证结果见 §10/§11。

## 2. 变更背景与原因

### 2.1 现状

ARCH-CHG-0006 完成后，测试证据链为：`test-case-design-agent` 产出测试用例文档与 manifest → Skill `freeze/lint/hash` → Gate 5 批准 → `test-case-impl-agent` 写测试并经 runner 执行 red profile → 产品代理实现 → `test-case-execution-agent` 经 runner 执行 green/final profile → reducer 生成 `evidence-summary.json` → `state-agent` 写 State 证据。

但当前「测试类型」存在多套并行且不一致的表述：

- 用例分类 ID：`TC-A-*`（自动化/构建/类型检查）、`TC-F-*`（功能正向）、`TC-N-*`（负向/错误/安全）、`TC-B-*`（边界/兼容性）、`TC-R-*`（回归）、`TC-D-*`（文档/静态一致性）。
- 模板与代理中的「层级」：单元 / 集成 / typecheck / build / 手工。
- manifest 的 `kind` 为开放字符串（示例含 unit/component/browser/e2e/api/contract/build/typecheck/lint/docs/manual）。
- 文档中的 `applicability: applicable | not_applicable` 与「替代基线」概念。
- 面向未来能力的 TODO：浏览器测试、性能、视觉、可访问性、安全等 adapter 扩展，以及 `manual` 用例与 `UNVERIFIED` 结论。

### 2.2 问题

1. **测试类型不封闭**：`kind` 开放且缺少类型、adapter、expected 组合校验，设计代理或 manifest 可以引入四类之外的测试类型，工具无法机械拒绝。
2. **多套分类互相漂移**：TC ID 前缀、层级、manifest `kind`、adapter、`applicability` 各自表达，同一用例在不同文件里分类可能不一致，Agent 与 Skill 维护成本高。
3. **`not_applicable` / 替代基线语义模糊**：无测试基础设施时容易把静态检查或构建基线当成行为验收依据，或让文档步骤与代码步骤使用不同规则，削弱「行为由 Unit/Integration 验证」的约束。
4. **手工/不可验证项占据流程但不可核验**：`manual` 不计 required、保持 `UNVERIFIED`，但仍出现在模板、代理、Skill 与验证清单中，容易让审批者误解为可接受的通过路径。
5. **Agent/Skill 内容冗长且含过时规划**：三个测试代理、三个阶段 Skill 与九个栈 reference 重复旧分类、`TC-D`、`not_applicable`、`TC-D` 基线、浏览器/性能等未来 TODO，与 0006 的 runner/reducer 契约不完全一致。

### 2.3 设计目标

- 以四类测试作为**唯一、封闭、可被 lint 机械校验**的测试类型集合。
- 让每类测试在 manifest 载体、adapter、测试代码归属、expected 语义与执行责任上完全确定。
- 移除手工/不可验证用例与四类之外的测试类型表述，堵住绕过路径。
- 精简并统一测试代理、阶段 Skill、模板与当前有效文档；不改变门禁、State、证据工具链的既有核心机制。
- 保留已验证的栈事实：Vue 应用当前只有 `typecheck` / `build`，无应用单测框架；.NET/Python 目录暂无工程；不得虚构命令或框架。

## 3. 变更内容

### 3.1 四类测试唯一分类

- **Unit Test**（`unit`）：单元级确定性行为，`cases[]` + `junit-xml`，由测试实现代理编写测试代码。
- **Integration Test**（`integration`）：跨组件/模块/API/存储/外部边界协作；可为 `cases[]` + `junit-xml`（有测试代码），或 `checks[]` + `exit-code`（已有批准的集成/API 检查命令）。
- **Static Analysis**（`static_analysis`）：typecheck、lint、静态契约/架构边界、文档链接与一致性检查；`checks[]` + `exit-code`，不写测试代码。
- **Build Verification**（`build_verification`）：编译、打包、产物与入口可构建；`checks[]` + `exit-code`，不写测试代码。

不再有 `manual`、浏览器/E2E、性能、视觉、可访问性、覆盖率、安全渗透等独立测试类型；四类之外的测试不得进入本流程。

### 3.2 Manifest schema 与 lint 封闭四类

- `test-manifest.schema.json`：`case.kind` 枚举 `unit | integration`；`check.kind` 枚举 `integration | static_analysis | build_verification`。
- `manifest.py`：校验 `kind` 枚举、expected 组合、类型与 adapter 兼容、profile 类型同质、`cases[].test_file` 被 `fingerprints.include` 覆盖；删除 `manual` 特例规则。
- 更新工具自测（原 `manual` 测试改为拒绝测试，新增枚举/expected/adapter/指纹等测试）。

### 3.3 用例文档与模板

- TC ID 改为按类型编号：`TC-U-*`、`TC-I-*`、`TC-SA-*`、`TC-BV-*`；覆盖意图改为标签 `functional / negative / boundary / regression / consistency`。
- 移除 `TC-A/F/N/B/R/D`、`TC-D`、`CHK-*`、`applicability` / `not_applicable`、手工用例与 `UNVERIFIED` 语义。
- 重构 `test-cases.md` 模板的测试策略、测试实现映射、用例总览/详情、执行顺序、阻塞/未覆盖规则。
- 同步 `plan.md`、`spec.md`、`state-file.md` 模板中的测试类型与映射表述。

### 3.4 测试相关 Agent 优化

- 三个测试代理保留名称、工具边界与核心分工；统一采用四类测试模型，精简重复与过时条款。
- `state-agent`、`plan-agent`、`tech-agent` 同步测试类型、`record-implementation` 输入字段与 `test-plan.md` 结构表述；不改变 State 格式、审批校验与产品边界。
- 产品实现代理（`dotnet-agent` / `vue-agent` / `python-agent`）的写入边界与红测前置不变，原则上不修改。

### 3.5 测试 Skill 与栈 reference 优化

- `test-case-design`、`test-case-impl`、`test-case-execution` 三个阶段 Skill 按四类测试重写要点。
- 九个 `references/<stack>.md` 统一为「四类测试现状 + 规则 + TODO」，删除 `not_applicable`、浏览器测试等过时内容。

### 3.6 手工/不可验证项移出流程

- 不再有 `manual` 用例、`UNVERIFIED` 测试结论或人工用例章节。
- 必需验收标准或 `FS-*` 无法由四类测试覆盖时，设计代理返回 `needs_input`；Gate 5 不得批准绕过；执行阶段发现覆盖缺失按 `BLOCKED` 处理。
- 工具 summary 的 `progress.unverified` 字段**保留**（它表示 adapter 结果状态，不专属于手工用例），State 仍要求其为 0。

### 3.7 保留不变

- Full 五道门禁（需求 / 功能拆分 / Spec / 技术设计 / 测试用例）与 Lite 唯一 HITL。
- Full 6 个 State、Lite 2 个 State 与 `state-agent` 写入边界。
- 三测试代理名称、数量、工具边界；测试代码只由 `test-case-impl-agent` 编写；执行代理只读。
- runner 唯一执行入口、`shell=False` 与批准 argv/cwd、运行结果快照、reducer 裁决枚举（`RED_OK / RED_INVALID / GREEN_OK / FAIL / BLOCKED / INCOMPLETE / FINAL_PASS`）、`TEST-EVIDENCE` 受保护区块与 finalize 校验。
- Gate 5 批准对象仍为测试用例文档 + 冻结 manifest 的规范 `manifest_sha256`。
- 仅注册 `junit-xml` 与 `exit-code` 两个 adapter；不新增 adapter。

### 3.8 当前有效文档同步

- `docs/development/workflow.md`、`docs/development/plan-contract.md`、`AGENTS.md`、工具 README 与模板同步为四类测试口径。
- 历史变更记录（0001～0006）、ADR 与历史讨论正文保持原样。

## 4. 变更范围

### 4.1 涉及范围

- **Schema 与工具**：
  - `.claude/workflow/schemas/test-manifest.schema.json`
  - `.claude/workflow/tools/test-evidence/manifest.py`
  - `.claude/workflow/tools/test-evidence/tests/`（受影响 fixture 与用例；新增校验测试）
  - `.claude/workflow/tools/test-evidence/README.md`
- **模板**：
  - `.claude/workflow/templates/test-cases.md`（主要重构）
  - `.claude/workflow/templates/plan.md`、`spec.md`、`state-file.md`（术语与字段同步）
- **Agent**：
  - `.claude/agents/test-case-design-agent.md`、`test-case-impl-agent.md`、`test-case-execution-agent.md`（主要优化）
  - `.claude/agents/state-agent.md`、`plan-agent.md`、`tech-agent.md`（同步表述）
- **Skill**：
  - `.claude/skills/test-case-design/`、`test-case-impl/`、`test-case-execution/`（各含 `SKILL.md` 与 3 个栈 reference）
  - `.claude/skills/coding-workflow-full/SKILL.md`、`coding-workflow-lightweight/SKILL.md`（校验清单与术语同步）
- **当前有效文档**：
  - `docs/development/workflow.md`、`docs/development/plan-contract.md`、`AGENTS.md`
  - 本变更记录（实施后回填 §10/§11）

### 4.2 不涉及范围

- 不新增或修改业务代码、前端应用、.NET/Python 工程、API 契约或数据库。
- 不新增测试框架、依赖、adapter、CI/CD、容器、部署配置或工程脚手架。
- 不修改 `.claude/settings.json`，不初始化 Git，不创建运行态 `.claude/workflow/state/` 或 `.claude/workflow/evidence/`。
- 不新增顶层目录、Agent、Skill、门禁或 State 阶段；不重命名已有 Agent/Skill。
- 不修改 `runner.py` 的执行语义、`reducer.py` 的裁决规则、`state_evidence.py` 的区块格式与 `test-run-result.schema.json`。
- 不引入四类之外的测试类型（手工、浏览器/E2E、性能、视觉、可访问性、安全渗透等）。
- 不修改 `docs/excalidraw/*`、`docs/development/testing-strategy.md`、ARCH-CHG-0001～0006 历史正文、既有 ADR 或其他历史变更记录。
- 不为旧 `kind` 值提供兼容迁移；仓库当前不存在已落盘 manifest。

## 5. 影响分析

- **架构影响**：测试类型契约从多套并行表述收口为四类唯一枚举，并由 schema/lint 机械校验；测试 Agent 与 Skill 的规则来源统一，减少文档与 manifest 漂移。门禁、State 与证据信任边界不变。
- **模块依赖影响**：无。仅涉及 `.claude/` 工具/代理/Skill/模板与 `docs/` 工作流文档，不触及 IAM / File / AI Knowledge 模块边界。
- **API / 数据兼容性影响**：`test-manifest.schema.json` 的 `kind` 收紧为枚举属于契约收紧；仓库内没有已批准或落盘 manifest，无需迁移代码。仍保持 `manifest_version: 1`；任何旧草稿 manifest 中 `manual`、`typecheck`、`build` 等值将被 lint 明确拒绝。runner/reducer/result schema 不变。
- **现有功能影响**：
  - 测试用例文档结构与 TC 编号变化；Gate 5 评审内容改为四类覆盖、类型/意图与阻塞项。
  - `test-case-design-agent` 失去 `applicability` / `not_applicable` / `manual` 出口；无可用基础设施且需新增框架时必须 `needs_input`。
  - 测试实现代理对 check-only 步骤（Static Analysis / Build Verification / Integration checks）只通过 runner 执行 red 基线，不写测试文件。
  - 手工验证不再作为测试项存在；只能通过四类之一覆盖，或作为阻塞项回到上游。
- **权限与安全影响**：无新增权限或信任假设；仍为本地 L2 机械复核。
- **性能影响**：无。

## 6. 设计方案

### 6.1 四类测试定义与边界

| 类型 | `kind` | 验证对象 | manifest 载体 | 允许 adapter | 是否编写测试代码 | red 语义 |
| --- | --- | --- | --- | --- | --- | --- |
| Unit Test | `unit` | 单个函数/类/模块的确定性行为；无外部服务依赖 | `cases[]`（`case_id`） | `junit-xml` | 是：`test-case-impl-agent` 在授权测试根写测试/夹具 | TDD 红测：新行为 `fail`，回归 `pass`；禁止 `not_applicable` |
| Integration Test | `integration` | 跨组件/模块/API/存储/外部边界的协作与公开契约 | `cases[]`（有测试代码）或 `checks[]`（已有集成/API 命令） | `junit-xml`（cases）/ `exit-code`（checks） | cases：是；checks：否，只执行已批准命令 | cases 同 Unit；checks 为检查型：`fail / pass / not_applicable` |
| Static Analysis | `static_analysis` | 类型检查、lint、静态契约/边界、文档链接与一致性 | `checks[]`（`check_id`） | `exit-code` | 否 | 非 TDD；red 仅基线：`fail / pass / not_applicable` |
| Build Verification | `build_verification` | 编译、打包、产物/入口可构建 | `checks[]`（`check_id`） | `exit-code` | 否 | 非 TDD；red 仅基线：`fail / pass / not_applicable` |

统一规则：

1. **cases 与 checks 的语义**：
   - `cases[]` 只承载 `unit` / `integration` 测试代码结果，由 `junit-xml` 产出逐用例状态；属于 TDD 红测模型。
   - `checks[]` 承载 `integration` / `static_analysis` / `build_verification` 聚合检查，由 `exit-code` 产出单个 check 状态；属于检查型模型，不称为 TDD 红测。
2. **expected 矩阵**（所有 required 项适用；非 required 项同形）：
   - `cases[]`：`red ∈ { fail, pass }`（新行为 `fail`，回归/特征化 `pass`）；`green = pass`；`final = pass`。
   - `checks[]`：`red ∈ { fail, pass, not_applicable }`；`green = pass`；`final = pass`。
   - 检查型 red 语义：`not_applicable` 表示 red 阶段只记录基线、结果状态不参与裁决（仍须执行 profile 并写入结果）；`fail` 表示实现前预期不满足（如待新增文档/契约的检查）；`pass` 表示回归基线。
3. **集成测试 `preconditions`**：只作声明披露，runner 不启动服务/准备数据；执行代理确认不满足时判 `BLOCKED`。
4. **四类之外**：没有 `manual`；浏览器/E2E、视觉、可访问性、性能、安全渗透、模糊测试等不是本流程测试类型；四类之外一律不得进入测试用例文档或 manifest。

### 6.2 类型选择与 Plan 步骤覆盖规则

1. **验收覆盖**：每条验收标准（`AC-*` / `AC-S*`）与每个 `FS-*`（Full）至少映射一个四类用例/检查；Lite 无 `FS-*`。
2. **步骤覆盖**：每个 Plan 步骤至少映射一个 TC（四类之一），并至少有一个 red 与一个 green profile；所有 required TC 被 final profile 覆盖。
3. **行为验收**：代码步骤的功能/行为验收只能由 **Unit Test 或 Integration Test** 覆盖（cases 或 integration checks）；不得仅用 Static Analysis / Build Verification 代替行为验收。
4. **静态验收**：类型、公开契约、模块边界、文档一致性、配置/链接等验收由 **Static Analysis** 覆盖；`docs` 步骤至少一个 `TC-SA-*`（文档/链接/一致性检查）。
5. **构建验收**：存在可构建工程且受本次变更影响的代码步骤映射 **Build Verification**，覆盖前端 `typecheck/build` 以外的构建能力及 .NET/Python 实际存在的构建命令；无可用命令时在基础设施现状披露，不得虚构。
6. **基础设施缺口**：若行为验收需要新增测试框架/测试工程/依赖，或仓库无可用 Unit/Integration 设施：
   - 设计代理不得虚构命令、创建工程或降级为手工；
   - 返回 `needs_input`，由 Skill 回到上游（Plan/技术设计/范围）决定是否批准新增测试基础设施或调整验收；Lite 命中「新测试框架/工程」直接停止并建议 Full。
7. **回归**：`test-plan.md` 中已有实际内容的回归项与受影响既有测试/检查映射到四类之一，意图标 `regression`；空 `test-plan.md` 不得当作已验证用例。
8. **覆盖意图**：正向 `functional`、负向 `negative`、边界 `boundary`、回归 `regression`、一致性 `consistency`；设计代理检查完整性，不适用时在文档中说明理由。

### 6.3 用例编号、意图与模板结构

#### 6.3.1 编号与意图

| 类型 | 用例/检查 ID | 覆盖意图（标签） |
| --- | --- | --- |
| Unit Test | `TC-U-<n>` | functional / negative / boundary / regression |
| Integration Test | `TC-I-<n>`（cases 或 checks） | functional / negative / boundary / regression / consistency |
| Static Analysis | `TC-SA-<n>` | consistency / regression |
| Build Verification | `TC-BV-<n>` | regression / consistency |

- manifest 中 `case_id` / `check_id` 直接使用对应 TC ID；不再使用 `CHK-*` 或 `TC-A/F/N/B/R/D`。
- 工具 lint 不强制 ID 字符串前缀；前缀与意图标签由模板、设计代理与 Skill 校验清单约束。
- 历史变更记录中的旧分类保留，不回写。

#### 6.3.2 `test-cases.md` 模板调整

| 模板章节 | 调整 |
| --- | --- |
| 头部 | 保持路径、manifest 路径、审批记录引用不变 |
| §1 测试策略与基础设施现状 | 删除「手工验证」行；改为按四类逐栈列出已核对的基础设施与命令；声明「必需验收无法由四类覆盖 → `needs_input`」；保留不引入新框架/依赖规则 |
| §2 验收追踪矩阵 | 覆盖列改为 TC ID（四类前缀）；每个 AC/FS 至少一个 TC |
| §3 测试实现映射 | 列调整为：Plan 步骤 / 栈 / 覆盖类型 / 测试根·测试文件·夹具（仅 Unit/Integration cases）/ 覆盖 TC / red·green·final profile / adapter·artifact / 预期（red→green→final）/ 回归与意图 / runner 指纹范围；删除 `applicability` 与 `not_applicable` 行 |
| §3.1 Test Manifest 与运行 Profile | 改为四类枚举、expected 矩阵、adapter 兼容矩阵、profile 类型同质与指纹规则；删除 manual 行 |
| §4 用例总览 | 列为 ID / 类型 / 意图 / 技术栈 / 目标行为或文件 / 优先级 / 预期初始结果；用例分类说明改为四类；删除 `TC-A/F/N/B/R/D` |
| §5 用例详情 | 增加「测试类型」「覆盖意图」；`预期红测模式` 删除 `manual`，增加 `lint_error`、`command_failure`（检查型）；其余证据字段保留 |
| §6 执行顺序 | 明确 Unit/Integration cases 按 TDD（red→green），Integration checks / Static Analysis / Build Verification 为检查型基线；final 覆盖全部 required |
| §7 不可验证项与人工用例 | 改为「四类无法覆盖项（阻塞）」：列出无法覆盖的验收/步骤与 `needs_input` 原因，不产生测试用例、不计入 manifest；不得以人工方式绕过 |
| §8 人工确认记录 | 确认内容改为四类覆盖、类型/意图、manifest 哈希、基础设施缺口与阻塞项 |
| §9 / §10 | 保持不涉及范围与关联文档结构 |

#### 6.3.3 其他模板

- `plan.md`：步骤中的「预期红测 / 替代检查」改为「测试类型与预期（四类）」：覆盖 AC/FR/FS、预期覆盖类型、red profile 引用、非 TDD 检查说明；删除替代基线/`TC-D`/不得称为 TDD 的说法；`docs` 步骤说明改为 Static Analysis；回归范围改为回归意图（不预填 TC ID）。
- `spec.md`：验收语义表中的验证方式改为 `<Unit / Integration / Static Analysis / Build Verification>`，删除「手工」。
- `state-file.md`：「测试实现映射 / 适用性」改为「测试实现映射 / 覆盖类型」；其余 State 字段与 TEST-EVIDENCE 区块不变。

### 6.4 Manifest 契约与 lint 规则

#### 6.4.1 Schema 变更

- `$defs.case.properties.kind`：`enum: ["unit", "integration"]`。
- `$defs.check.properties.kind`：`enum: ["integration", "static_analysis", "build_verification"]`。
- `manifest_version` 保持 `1`；`run_profiles`、`expected`、`fingerprints` 字段结构不变。

#### 6.4.2 `manifest.py` 新增/调整校验

1. **类型集合**：`cases[].kind` 仅 `unit | integration`；`checks[].kind` 仅 `integration | static_analysis | build_verification`；`manual` 与任何未知值报错并提示四类名称。
2. **expected 组合**：按 §6.1 矩阵校验；例如 `cases[]` 的 red 为 `not_applicable` 报错，`checks[]` 的 green/final 非 `pass` 报错。
3. **adapter 与类型兼容**：`junit-xml` profile 的 `required_ids` 必须全部为 cases（沿用）；`exit-code` profile 必须恰好一个 check（沿用）；新增「同一 profile 的 `required_ids` 必须属于同一种 `kind`」校验。
4. **指纹覆盖**：每个 `cases[].test_file` 必须被至少一个 `fingerprints.include` 模式匹配；checks-only manifest 允许 `fingerprints.include` 为空，State 记 `N/A`。
5. **删除 manual 规则**：删除「manual case 不得 required」「profile 不得 require manual」特例；由枚举校验直接拒绝。
6. **保留原有校验**：ID/selector 唯一、required 被 profile 引用、`owner_step` 有 profile、artifact 位于证据目录、cwd 存在、adapter 已注册、无未知字段、测试用例文档哈希等全部保留。
7. **错误处理**：lint 失败由 Skill 回传 `test-case-design-agent` 修订；设计代理不得绕过或伪造 manifest 哈希。

#### 6.4.3 不改变的工具部分

- `runner.py`：执行语义、锁、超时、运行前后指纹、artifact 哈希、`running → complete/aborted/runner_error` 快照均不变。
- `reducer.py`：裁决枚举与计算规则不变；`expected.red = not_applicable` 的现有实现已满足检查型 red 基线语义。
- `state_evidence.py` 与 `test-run-result.schema.json` 不变。
- 旧 `kind` 值处理（仅作说明，仓库无已落盘 manifest）：
  - `unit` → `unit`；
  - `component` / `api` / `contract` / `e2e` / `browser` → 不再支持；只有同时满足 Integration Test 定义时才可改为 `integration`，否则移出范围或 `BLOCKED`；
  - `typecheck` / `lint` / `docs` → `static_analysis`；
  - `build` → `build_verification`；
  - `manual` → 移除；相关必需验收须由四类覆盖，否则 `needs_input`。

### 6.5 Agent 优化

#### 6.5.1 `test-case-design-agent`

- **保留**：角色、输出路径、Gate 5 批准摘要、无 Bash、只写测试用例文档与 manifest、不能伪造哈希、测试与产品所有权分离。
- **新增「四类测试设计模型」**：引用 §6.1 表、expected 矩阵、adapter 兼容规则与 §6.2 覆盖规则。
- **重写工作步骤**：
  - 步骤 2「核对真实测试能力」改为按四类逐栈核对（Unit/Integration 设施与命令、Static Analysis 命令、Build Verification 命令），只记录已验证事实。
  - 步骤 3 分类 ID 改为 `TC-U / TC-I / TC-SA / TC-BV`；意图标签替代旧分类；预期红测模式删除 `manual`；保留 `assertion_failure / compile_error / runtime_error / http_status / typecheck_error / lint_error / build_error / doc_check / command_failure / blocked`。
  - 步骤 4 测试实现映射：删除 `applicability`、`not_applicable`、`TC-D`、替代基线；按四类写载体（cases/checks）、adapter、expected、profile 与指纹范围。
  - 步骤 5 manifest：按 §6.4 约束生成；删除 manual 规则与浏览器/性能/视觉 adapter 限制说明；改为「四类之外不得设计、不得伪造 profile」。
  - 步骤 6 限制与阻塞：删除人工用例与 `UNVERIFIED`；必需验收/FS 无法由四类覆盖时返回 `needs_input`；无可用基础设施需新增框架/工程时返回 `needs_input`（Lite 建议升级 Full）。
- **输出调整**：`case_counts` 按四类统计；新增 `type_coverage`（步骤→覆盖类型）、`uncovered_requirements`（阻塞项）；删除 `manual_cases`、`applicability_matrix`；`approval_summary` 覆盖四类覆盖、类型/意图与阻塞项。
- **禁止**：设计四类之外的测试；以 Static Analysis / Build Verification 替代行为验收；以手工/不可验证项凑覆盖。

#### 6.5.2 `test-case-impl-agent`

- **保留**：测试代码唯一写入者（仅授权测试根内的 Unit/Integration 测试与夹具）、只通过 runner 执行已批准 red profile、不写产品代码、不执行 green/final、Bash 允许列表不变。
- **替换「适用性判定」为「按测试类型处理」**：
  - Unit/Integration **cases**：现有测试基础设施可用时写测试/夹具并运行 red profile；无基础设施返回 `needs_input`，不得创建工程/框架。
  - Integration / Static Analysis / Build Verification **checks**：不写测试文件或夹具；只通过 runner 执行本步骤已批准的 red profile；命令缺失或不可执行返回 `blocked`。
- **red 语义**：cases 按 TDD（新行为预期失败、回归预期通过）；checks 按检查型基线（`fail / pass / not_applicable` 对应 manifest），不得把检查型 `RED_OK` 称为 TDD 红测；`RED_OK` 仍只取自 summary。
- **删除**：`applicability`、`not_applicable`、`TC-D`/docs 步骤特例、手工用例与浏览器表述。
- **输出调整**：用 `coverage_types` 替代 `applicability`；`files_written` 仅含 Unit/Integration 测试与夹具；check-only 步骤 `test_file_hashes` 为 `N/A`；其余 summary/result 哈希与 `red_ok` 字段保留。

#### 6.5.3 `test-case-execution-agent`

- **保留**：只读、只通过 runner 执行 green/final、reducer 裁决、范围审计、失败归属框架、最终必须独立运行 final profile。
- **新增四类验证矩阵**：
  - Unit/Integration cases：核对逐用例结果与 required 全部通过，指纹由 reducer 校验。
  - Integration checks：核对退出码结果与 `preconditions` 是否满足（不满足 `BLOCKED`）。
  - Static Analysis：核对 typecheck/lint/静态契约/文档一致性 check 通过。
  - Build Verification：核对构建/打包 check 通过。
- **final 覆盖**：全部 required TC 覆盖四类；`test-plan.md` 回归必须映射到四类之一；若验收/步骤仅有人工项或四类之外覆盖，判 `BLOCKED` 并路由设计代理/上游，不得以 `UNVERIFIED` 计通过。
- **失败归属**：Unit/Integration case 失败 → 产品行为或测试代码；Integration check 失败 → 产品行为/契约或设计命令；Static Analysis / Build Verification 失败 → 产品代码（由本次变更引起）、测试设计命令/预期错误，或基础设施缺失 `BLOCKED`。
- **删除**：手工/不可验证项、`TC-D`、按前端 `typecheck/build` 硬编码的检查叙述、浏览器表述。
- **输出调整**：`case_results` 覆盖四类 TC（cases 与 checks）；`acceptance_matrix` 按四类汇总；其余字段保留。

#### 6.5.4 `state-agent`、`plan-agent`、`tech-agent`

- `state-agent`：
  - `record-implementation` 输入移除 `applicability`，改为 `coverage_types`（四类）。
  - red checkpoint 说明改为覆盖全部步骤 profile（含 Integration checks / Static Analysis / Build Verification），由 summary 的 `RED_OK` 判定；不将检查型 red 称为 TDD 红测。
  - `finalize` 移除「手工/未验证」表述；保留 `FINAL_PASS`、`latest_attempt_complete: true`、`progress.unverified == 0`、`progress.blocked == 0` 与 TEST-EVIDENCE `--verify` 校验；State 模板结构不变。
- `plan-agent`：
  - 步骤的「预期红测 / 替代检查」改为「测试类型与预期（四类）」：行为验收预期由 Unit/Integration 覆盖；`docs` 步骤预期 Static Analysis；可构建步骤预期 Build Verification；删除替代基线/`TC-D`/`applicability` 文案。
  - 仍不预填 TC ID 或 argv，由测试设计阶段分配。
- `tech-agent`：
  - `test-plan.md` 的长期测试策略按四类组织：各 Feature/模块的 Unit、Integration、Static Analysis、Build Verification 范围、已有命令、回归项与覆盖缺口；不写手工测试计划，不新增框架。
- 产品代理（`dotnet-agent` / `vue-agent` / `python-agent`）：无需修改；现有「red summary / `RED_OK` 前置、只写产品文件、自检不是正式证据」保持不变。

### 6.6 测试阶段 Skill 与栈 reference 优化

| 文件 | 优化重点 |
| --- | --- |
| `test-case-design/SKILL.md` | 四类选择与覆盖规则、基础设施核对矩阵、manifest 枚举/expected/adapter 规则、阻塞（`needs_input`）规则；删除 `not_applicable`/`TC-D`/manual 与浏览器 TODO；TODO 改为四类命令矩阵与真实案例 |
| `test-case-impl/SKILL.md` | 按类型区分「写测试代码的 cases」与「只跑 red 基线的 checks」；red 语义与 runner/reducer 流程；删除 browser TODO |
| `test-case-execution/SKILL.md` | green/final 对四类的证据核对、final 覆盖与失败归属；删除人工与浏览器 TODO |
| `test-case-design/references/{dotnet,python,vue}.md` | 按「四类测试现状 + 设计规则 + TODO」重写；删除 `applicability: not_applicable` 与浏览器测试规划；保留 2026-12-13 核对的栈事实，实施时复核 |
| `test-case-impl/references/{dotnet,python,vue}.md` | 按四类写明可写测试的根/命令与只执行基线的边界；删除 `not_applicable` 与浏览器 TODO |
| `test-case-execution/references/{dotnet,python,vue}.md` | 按四类写明 green/final 执行与证据规则、缺失基础设施 `BLOCKED`；删除替代基线/人工/浏览器表述 |

- 三个阶段 Skill 继续保持简版内部参考定位，不新增用户入口 Skill 或新文件。

### 6.7 工作流文档与工具 README 同步

- `docs/development/workflow.md`：
  - §3.6 测试用例阶段：改为四类覆盖、TC ID、类型/意图、manifest 枚举与 expected/adapter 规则、`needs_input` 阻塞、Gate 5 展示内容。
  - §3.7 编码：区分 cases TDD 红测与 checks red 基线；删除 `not_applicable`/`docs`/`TC-D` 表述。
  - §3.8 验证：final 覆盖四类 required；删除手工/不可验证项。
  - §4.3 Lite：同步四类校验与 `docs` 步骤 Static Analysis。
  - §7 测试用例文档要求：重写用例分类、映射、模板字段与阻塞规则。
  - §9 测试规则：四类类型、adapter 映射、expected 约束、无手工路径。
  - §11 恢复、§13 限制：按四类更新；明确四类之外的测试类型不在本流程。
- `docs/development/plan-contract.md`：§5/§6/§7 同步四类测试契约与映射规则；删除 `applicability`、`not_applicable`、替代基线、`TC-D` 与手工表述；保留 Plan 产品契约与测试实施契约分离。
- `AGENTS.md`：在测试相关约束处补充「测试类型仅限四类，手工与其他类型不进入流程；必需验收无法覆盖时阻塞」；其余变更管理、门禁、State 规则不变。
- `.claude/workflow/tools/test-evidence/README.md`：更新 manifest 要点（`kind` 枚举、expected 矩阵、adapter 映射、指纹覆盖）、删除 manual 说明与浏览器/性能等未来 adapter 列表；保留命令/限制说明。
- `coding-workflow-full/SKILL.md`、`coding-workflow-lightweight/SKILL.md`：
  - 测试设计校验清单改为四类 ID、步骤覆盖、无 `not_applicable`/`TC-D`/manual；
  - `manifest.py lint` 说明改为四类枚举与组合校验；
  - 编码/验证措辞区分 cases 与 checks；final 要求覆盖四类；
  - 禁止事项改为「不得设计或批准四类之外的测试/手工绕过」。
  - 门禁数量、State 阶段、阶段顺序与人工确认流程不变。

### 6.8 状态与阻塞语义

| 场景 | 结果 | 处理 |
| --- | --- | --- |
| 必需 AC/FS/行为步骤无法由四类覆盖，或需新增测试框架/工程 | 设计阶段 `needs_input` | 不进入 Gate 5 批准；回上游决定是否扩范围（Lite 转 Full）或调整验收 |
| manifest 使用 `manual`/未知 `kind`，或 expected/adapter/指纹组合不合法 | `manifest.py lint` 失败 | Skill 回传 `test-case-design-agent` 修订，重新 freeze/lint/hash |
| 行为验收仅映射 Static Analysis / Build Verification | 设计文档与 Gate 5 校验拒绝 | 设计代理修订；工具仅校验类型与 manifest 组合，不替代人工评审语义 |
| 检查型 red `expected: not_applicable` | red profile 必须执行并落结果；结果状态不参与裁决；无其他错误时 `RED_OK` | 仅记录基线，不称为 TDD 红测 |
| 集成测试环境前置不满足 | `BLOCKED` | 执行代理如实报告，不伪造通过 |
| 源码/文档/测试缺失或未执行 | `BLOCKED` / `INCOMPLETE` | 按既有 reducer 语义处理 |
| final 缺少四类 required 覆盖或验收缺口 | `BLOCKED` | 执行代理路由测试设计/上游；不得以人工通过 |

### 6.9 兼容性与版本

- `manifest_version` 保持 `1`；仓库无已落盘/已批准 manifest，直接收紧 schema 与 lint，不写迁移代码。
- 旧 `kind` 映射见 §6.4.3；旧 TC 分类与 `TC-D`、`not_applicable`、`manual` 只保留在 ARCH-CHG-0001～0006 历史记录与历史讨论中，当前有效文档统一更新。
- State、`evidence-summary.json` 与 `TEST-EVIDENCE` 区块字段不变，`progress.unverified` 保留为通用结果状态。

## 7. 约束与兼容性要求

- **必须保留**：Full 5 门禁 / Lite 1 门禁；Full 6 State / Lite 2 State；三个测试代理的名称、工具边界与责任分工；Gate 5 同时批准测试用例文档与冻结 manifest 的规范 `manifest_sha256`；按 Plan 步骤串行「测试实现 → red → 产品实现 → green」；测试代码只由 `test-case-impl-agent` 编写；runner 唯一执行与 reducer 唯一裁决；测试文件 SHA-256 指纹；`TEST-EVIDENCE` 受保护区块与 finalize 校验；本地 L2 信任边界声明。
- **不允许**：新增四类之外的测试类型或 adapter；新增测试框架/工程脚手架；修改产品代码、runner/reducer 裁决规则或 State 结构；绕过 Gate 5 或手工伪造证据。
- **文档历史**：ARCH-CHG-0001～0006 正文、既有 ADR、`docs/development/testing-strategy.md`、`docs/excalidraw/*` 不改写。
- **工具改动最小化**：仅 `test-manifest.schema.json`、`manifest.py`、工具测试与 README；`runner.py`、`reducer.py`、`state_evidence.py`、`test-run-result.schema.json` 不改。
- **仓库当前事实**：Vue 应用仅有 `typecheck/build`，无应用单测框架；.NET/Python 目录无工程；实施时以实际仓库核对结果为准，不虚构命令。

## 8. 实施任务

| ID | 任务 | 交付物 | 验收 |
| --- | --- | --- | --- |
| T1 | 工具契约收口 | `test-manifest.schema.json`、`manifest.py`、工具测试、工具 README | 四类枚举/expected/adapter/指纹/同质校验生效；原有 59 项测试按新契约更新并新增覆盖；全部通过 |
| T2 | 模板改造 | `test-cases.md`、`plan.md`、`spec.md`、`state-file.md` | 模板无旧分类/手工/`applicability`/`TC-D`；四类映射与阻塞规则完整 |
| T3 | 测试代理优化 | 三个 `test-case-*-agent.md`、`state-agent.md`、`plan-agent.md`、`tech-agent.md` | 职责与工具边界不变；四类规则、输出字段、阻塞与失败归属一致 |
| T4 | 阶段 Skill 与栈 reference | 三个测试 Skill、九个 reference | 删除过时术语与浏览器 TODO；四类规则与代理/模板一致 |
| T5 | 编排 Skill 与当前有效文档 | `coding-workflow-full/lightweight`、`workflow.md`、`plan-contract.md`、`AGENTS.md` | 校验清单、Gate 5 说明、final 覆盖与禁止事项一致；门禁/State 不变 |
| T6 | 静态审计与回填 | 静态检查结果、本记录 §10/§11 | 链接/frontmatter/JSON/grep 审计通过；历史文件未改；无运行态文件；记录状态更新 |

依赖顺序：T1 → T2 → T3 → T4 → T5 → T6；T2 可与 T3 并行，但所有术语以 §6 为准。

## 9. 验证方案

- **工具测试**：`python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v`
  - 新增：拒绝 `manual`/未知 kind；case 不能为 `static_analysis` / `build_verification`；check 不能为 `unit`；case red `not_applicable` 拒绝；check red `not_applicable` 接受；green/final 非 `pass` 拒绝；adapter 与 kind 不兼容拒绝；profile 混合 kind 拒绝；case `test_file` 未被指纹覆盖拒绝；checks-only manifest 接受空指纹；check-only 步骤经 runner/reducer 得到 `RED_OK`/`GREEN_OK`/`FINAL_PASS`。
  - 回归：manifest freeze/lint/hash、runner、两 adapter、reducer 各裁决、State 证据区测试全部通过。
- **静态校验**：Schema/注册表/测试 JSON 可解析；修改的 Agent/Skill frontmatter 成对；相对链接 0 缺失；grep 检查当前有效文档中无旧 `TC-A/F/N/B/R/D`、`TC-D`、`CHK-*`、`applicability`、`not_applicable` 误用、`manual`、`浏览器`/`性能`测试 TODO；历史记录允许保留旧词。
- **范围检查**：未创建 `.claude/workflow/state/`、`.claude/workflow/evidence/`、`.claude/settings.json`；仓库仍非 Git 仓库；未修改业务代码、依赖、CI、历史记录与 ADR、`docs/excalidraw/*`、`testing-strategy.md`。
- **纸面走查**：
  1. Vue 文档步骤：`TC-SA-*` 静态一致性 check，red 基线→green pass→final pass；无测试文件，指纹 N/A。
  2. Vue 行为变更但无 Unit/Integration 设施：设计返回 `needs_input`，不得以 typecheck/build 通过替代行为验收，不得手工通过。
  3. .NET/Python 空工程的行为步骤：设计返回 `needs_input`/`BLOCKED`，不虚构 `dotnet test`/`pytest`。
  4. Unit 用例：`TC-U-*` + `junit-xml` cases，新行为 fail→pass→pass，指纹由 reducer 校验。
  5. Integration HTTP/API 检查：`TC-I-*` + `exit-code` check，red 基线→green/final pass。
  6. Static Analysis / Build Verification check-only 步骤：`TC-SA-*`/`TC-BV-*`，red `not_applicable` 基线仍须执行且 `RED_OK`，green/final pass。
  7. 非法 manifest：`manual`、`browser`、case red `not_applicable`、unit check 等被 lint 明确拒绝。
- **限制披露**：本变更为工具/文档/代理/Skill 变更；工具自测只证明契约与工具行为，不代表业务功能测试；不执行真实业务构建/测试 profile；不声称新会话 Agent 加载通过，实施后建议重启会话确认。

## 10. 最终实施结果

### 10.1 实际变更内容与文件清单

- **T1 工具契约收口**：
  - `.claude/workflow/schemas/test-manifest.schema.json`：`case.kind` 限定 `unit | integration`；`check.kind` 限定 `integration | static_analysis | build_verification`；新增 `caseExpected` / `checkExpected` 约束 red/green/final。
  - `.claude/workflow/tools/test-evidence/manifest.py`：新增 `CASE_KINDS`、`CHECK_KINDS`、`CASE_EXPECTED_RED`、`CHECK_EXPECTED_RED` 与类型/expected 校验；新增 profile `required_ids` 同质校验；新增 `cases[].test_file` 被 `fingerprints.include` 覆盖校验（checks-only 允许空指纹）；删除 `manual` 特例规则。
  - `.claude/workflow/tools/test-evidence/reducer.py`：仅调整空指纹阻塞条件为 `if not after and manifest.get("cases"):`（见 10.3 差异说明）。
  - `.claude/workflow/tools/test-evidence/tests/test_manifest.py`、`test_runner.py`：更新既有 fixture 以符合四类契约；新增拒绝 `manual`/未知/错位 `kind`、expected 矩阵、adapter 不兼容、profile 混合 `kind`、指纹覆盖、checks-only 空指纹及 check-only 端到端 `RED_OK`/`GREEN_OK`/`FINAL_PASS` 测试（共 69 项）。
  - `.claude/workflow/tools/test-evidence/README.md`：同步四类枚举、expected 矩阵、adapter 映射、指纹与前置条件说明，删除 manual 与未来 adapter 列表。
- **T2 模板改造**：`.claude/workflow/templates/test-cases.md`（按四类重写策略、追踪矩阵、映射、总览/详情、执行顺序、阻塞项）、`plan.md`、`spec.md`、`state-file.md` 同步四类术语与映射。
- **T3 测试代理与相关代理**：`.claude/agents/test-case-design-agent.md`、`test-case-impl-agent.md`、`test-case-execution-agent.md` 按四类模型改写；`state-agent.md`（`coverage_types`、检查型 red 说明、finalize 表述）、`plan-agent.md`（四类预期与步骤覆盖）、`tech-agent.md`（按四类组织 `test-plan.md`）同步；产品实现代理由未修改。
- **T4 阶段 Skill 与栈 reference**：`.claude/skills/test-case-design/`、`test-case-impl/`、`test-case-execution/` 各 `SKILL.md` 与 9 个 `references/{dotnet,python,vue}.md` 按「四类现状 + 规则 + TODO」重写，删除旧分类、`not_applicable` 与浏览器/性能 TODO。
- **T5 编排 Skill 与当前有效文档**：`.claude/skills/coding-workflow-full/SKILL.md`、`coding-workflow-lightweight/SKILL.md`、`docs/development/workflow.md`、`docs/development/plan-contract.md`、`AGENTS.md` 同步四类校验清单、Gate 5 展示、final 覆盖、Lite 硬停止与禁止事项；门禁数量、State 阶段、阶段顺序与人工确认流程不变。
- **T6 审计与回填**：完成链接/frontmatter/JSON/grep/范围审计，回填本 §10/§11 并更新状态。实施过程中产生的 `__pycache__` 已清理。

### 10.2 验证结果

- **工具自测**：`python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v` → `Ran 69 tests`，`OK`（含 manifest freeze/lint/hash、runner、`junit-xml`/`exit-code` adapter、reducer 各裁决、State 证据区与新增四类校验/check-only 端到端测试）。
- **静态校验**：
  - JSON 可解析：`test-manifest.schema.json`、`test-run-result.schema.json`、`adapters/registry.json`。
  - Agent/Skill frontmatter `name` 与文件名/目录名全部成对；修改的 28 个文档相对链接 42 处，0 缺失。
  - grep 审计：当前有效文档中 `TC-A/F/N/B/R/D-*`、`TC-D`、`CHK-*`、`applicability`、`替代基线` 0 命中；`manual`、`UNVERIFIED`、`浏览器`/`性能` 等命中均为禁止/拒绝/说明性上下文（含 manifest 枚举拒绝说明与 `not_applicable` 检查型 red 合法用法），无旧测试用例或 TODO 残留。
  - 范围检查：无 `.claude/workflow/state/`、`.claude/workflow/evidence/`、`.claude/settings.json`；仓库仍非 Git 仓库；`apps/`、`aspnet-core/`、`fast-api/` 无修改；ARCH-CHG-0001～0006、ADR-0001、`docs/development/testing-strategy.md`、`docs/excalidraw/*` 的修改时间保持实施前，未改写；新增文件仅本变更记录。
- **纸面走查**：按 §9 第 1～7 项核对文档与工具契约：Vue `docs` 步骤 `TC-SA-*`/`exit-code` 无测试文件且指纹 N/A；无 Unit/Integration 设施的行为验收返回 `needs_input`（Lite 硬停止）；.NET/Python 空工程不虚构 `dotnet test`/`pytest`；Unit case `junit-xml` `fail→pass→pass`；Integration check `exit-code` 基线；检查型 red `not_applicable` 仍执行并 `RED_OK`；非法 `kind`/expected 被 lint 拒绝。
- **限制披露**：本变更为工具/文档/代理/Skill 变更，未执行真实业务构建/测试 profile，未做新会话 Agent 加载冒烟；建议重启会话确认修改后的 Agent/Skill 可被重新加载。

### 10.3 与设计的差异及原因

- **`reducer.py` 单行调整（设计 §4.2、§6.4.3、§7 原要求不改）**：原实现中空指纹检查 `if not after:` 会使 checks-only manifest（设计 §6.4.2 明确允许 `fingerprints.include: []`）在 final 阶段因「no test file fingerprints recorded」被阻塞，与设计 §9 要求的 check-only `RED_OK`/`GREEN_OK`/`FINAL_PASS` 矛盾。调整为 `if not after and manifest.get("cases"):`，仅对无 cases 的 checks-only manifest 跳过空指纹阻塞；有 cases 时指纹规则、裁决枚举与计算逻辑均未改变，并新增端到端测试覆盖。
- **工具测试数量**：设计提及“原有 59 项测试”，实际基线测试经更新与新增后为 69 项，全部通过。
- 无其他设计差异。

### 10.4 遗留问题与不涉及范围复核

- 遗留问题：无阻塞遗留。后续如需支持四类之外的测试类型，须另立架构变更并新增批准 adapter，不在本流程内扩展。
- 不涉及范围复核：未新增/修改业务代码、前端应用、.NET/Python 工程、API 契约或数据库；未新增测试框架、依赖、adapter、CI/CD、容器或脚手架；未修改 `.claude/settings.json`、未初始化 Git、未创建运行态 State/evidence；未新增顶层目录、Agent、Skill、门禁或 State 阶段；未修改 `runner.py` 执行语义、`state_evidence.py` 区块格式与 `test-run-result.schema.json`；未改写历史变更记录、ADR、`testing-strategy.md` 与 `docs/excalidraw/*`；未提供旧 `kind` 兼容迁移。

## 11. 文档更新记录

- 当前有效文档：
  - `docs/development/workflow.md`：四类测试类型、TC 编号与意图标签、无手工/`UNVERIFIED`、测试用例阶段/manifest 校验、编码与验证语义、Lite 四类校验、测试用例文档要求、测试规则与限制。
  - `docs/development/plan-contract.md`：Plan 步骤「测试类型与预期（四类）」、测试实施契约与四类 manifest 约束、检查型基线与非 TDD 说明、失败归属。
  - `AGENTS.md`：§3 四类测试类型与编号/无手工说明；§8 必需验收无法由四类覆盖时 `needs_input`/Lite 硬停止。
- 工具说明：`.claude/workflow/tools/test-evidence/README.md`：四类 `kind` 枚举、expected 矩阵、adapter 映射、profile 同质、指纹覆盖与 checks-only 空指纹、preconditions、四类之外拒绝说明。
- 模板与 Agent/Skill：`.claude/workflow/templates/{test-cases,plan,spec,state-file}.md`；`.claude/agents/{test-case-design,test-case-impl,test-case-execution,state,plan,tech}-agent.md`；`.claude/skills/test-case-{design,impl,execution}/SKILL.md` 与 9 个栈 reference；`.claude/skills/coding-workflow-{full,lightweight}/SKILL.md`。
- 未更新（保持历史原样）：ARCH-CHG-0001～0006、ADR-0001、`docs/development/testing-strategy.md`、`docs/excalidraw/*`。

## 12. 关联信息

- 相关需求：用户 2026-12-14 提出的「测试流程只做 Unit Test、Integration Test、Static Analysis、Build Verification 四类」及三项人工确认。
- 相关架构决策：ARCH-CHG-0004、ARCH-CHG-0005、ARCH-CHG-0006；既有 ADR 不变，本变更不新增 ADR。
- Git 分支 / Pull Request / Git Commit：不适用（仓库未初始化 Git）。
