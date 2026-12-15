# 变更记录

## 1. 基本信息

- 变更编号：ARCH-CHG-0004
- 变更名称：AI 编码工作流测试代理体系（设计 / 实现 / 执行三代理与按 Plan 步骤红绿循环）
- 变更类型：架构变更（工程流程与 AI Coding 工具链）
- 当前状态：已完成
- 创建时间：2026-12-13
- 关联变更：ARCH-CHG-0003（被本变更接续的工作流；本变更不改写其历史正文）
- 关联架构决策（ADR）：无（遵循 ADR-0001，不修改）

## 2. 变更背景与原因

ARCH-CHG-0003 建立的工作流只有两个跨栈测试代理：

- `test-case-agent` 在编码前设计测试用例并接受 Gate 4 人工确认，只写变更级测试用例文档；
- `test-agent` 在全部编码完成后做只读独立验证。

该结构存在以下缺口：

- 测试实现没有独立归属。产品实现代理（`dotnet-agent`、`vue-agent`、`python-agent`）同时写产品代码、写测试并自行运行，无法保证「测试代码只由测试实现代理编写」。
- 测试执行只在最后发生；Plan 步骤没有「先红后绿」的逐步收敛，无法在步骤粒度证明测试先行。
- 用户提供的新测试 agent 架构图要求将测试拆分为设计、实现、执行三个阶段，并按技术栈提供参考；现有两代理命名与职责均不匹配。
- 仓库当前没有 Git，不能依赖 diff 审计测试文件是否被产品代理修改；需要显式测试文件指纹与范围审计。
- 仓库当前缺少前端单测框架、.NET/Python 工程与统一测试基础设施；新工作流不能假设这些能力存在，也不能擅自引入框架或脚手架。

目标：在保持变更管理、HITL 数量、State 阶段与模块边界不变的前提下，建立三个测试代理、阶段 Skill/栈参考、按 Plan 步骤的红绿循环、测试实现独占、测试指纹与失败归属。

## 3. 变更内容

- 新增三个测试代理：
  - `test-case-design-agent`：Gate 4 用例设计与测试实现映射，只写测试用例文档，不用 Bash；
  - `test-case-impl-agent`：自动化测试代码的唯一写入者，执行 applicable 红测或 docs/not_applicable 的批准替代基线，使用 Bash，但不写产品代码；
  - `test-case-execution-agent`：只读执行绿测和最终独立验证，不执行红测，不写文件。
- 删除旧 `test-case-agent`、`test-agent`；由设计代理与执行代理承接原职责。
- 新增三个阶段 Skill：`test-case-design`、`test-case-impl`、`test-case-execution`，各含 `references/dotnet.md`、`python.md`、`vue.md`。本次 Skill 为简版并标注「待完善」，Agent 文件为权威规则。
- 在两个工作流 Skill 中接入按 Plan 步骤的串行循环：
  - 测试实现（applicable 写测试并红测；not_applicable/docs 只跑批准替代/TC-D 基线）→ Skill 校验红测/基线 → 红测 checkpoint 写入 State → 产品实现代理写产品文件 → 执行代理绿测并核对指纹 → complete 记录；
  - 全部步骤完成后，执行代理做一次独立最终验证，State `record-test` 后进入 closure。
- 明确两个已批准实施契约：Plan 约束产品文件与步骤；已批准测试用例文档的「测试实现映射」约束测试文件、夹具、命令、预期结果与测试指纹。Gate 4 同时批准两者。
- 产品实现代理只写产品文件；不得创建/修改测试、夹具、快照或测试配置，不得运行测试套件作为正式证据；保留构建/类型检查自检。
- 测试实现代理在红测/基线后计算测试文件 SHA-256；执行代理绿测/最终验证重新计算并比对。仓库无 Git，指纹作为测试实现独占的主要可核验手段。
- `state-agent` 的 `record-implementation` 增加 `evidence_phase: red | complete` 输入（同一动作，不新增 stage/action），plan State 增加测试文件/指纹、产品文件、红测与绿测证据列；`record-test` 消费执行代理 final 报告；`finalize` 增加逐步骤 red/complete 与最终指纹条件。
- 更新 Plan、测试用例、State 模板与 `workflow.md`、`plan-contract.md`、`AGENTS.md`，接入三代理与两个实施契约。
- 不新增 HITL 门禁、State 阶段/文件/动作、测试框架、依赖、测试工程、CI 或业务代码。

## 4. 变更范围

### 4.1 涉及范围

- 涉及模块：无（开发工具链与流程文档）
- 涉及功能：Full/Lite 编码工作流的测试用例设计、测试实现、红测、绿测、最终独立验证、State 证据与失败归属
- 涉及组件：
  - `.claude/agents/**`（三个新测试代理；`state-agent`、`plan-agent`、`dotnet-agent`、`vue-agent`、`python-agent`、`tech-agent`）
  - `.claude/skills/**`（两个工作流 Skill；三个新阶段 Skill 及九个栈参考）
  - `.claude/workflow/templates/**`（`test-cases.md`、`plan.md`、`state-file.md`）
  - `docs/development/workflow.md`、`docs/development/plan-contract.md`
  - `AGENTS.md`
  - 本变更记录
- 涉及 API：无
- 涉及数据库：无
- 涉及基础设施：无运行时基础设施；仅本地 Claude Code 工具配置与工作流文档

### 4.2 不涉及范围

- `apps/`、`aspnet-core/`、`fast-api/` 的任何业务代码、运行配置、工程或依赖
- 既有模块/架构设计、API 契约、Feature 当前有效文档、历史变更记录、已批准 ADR
- 新增测试框架、测试工程、测试依赖、CI/CD、容器或部署配置
- 新增 HITL 门禁、State 阶段/文件/动作、执行 State 文件
- 浏览器测试维度（仅保留未来 `references/browser.md` 扩展点）
- `docs/development/testing-strategy.md` 内容、`docs/excalidraw/测试agent架构图.excalidraw`
- 初始化 Git、修改 `.claude/settings.json`、创建运行态 `.claude/workflow/state/`
- 为 ARCH-CHG-0004 自举生成 Spec/Plan/测试用例/State，或执行真实功能开发

## 5. 影响分析

- 架构影响：不改变系统运行时架构与模块边界；调整测试代理职责、测试实施契约、Plan 步骤循环与 State 证据结构，属于工程流程层变更。
- 模块依赖影响：无。代理只读写仓库文档与 State，不引入模块间代码依赖。
- API 兼容性影响：无。
- 数据结构及数据迁移影响：无；State 只是派生进度视图，不新增阶段或文件；`record-implementation` 输入增加 `evidence_phase`，历史 State 无需迁移。
- 现有功能影响：无运行时行为变化；后续开发任务按新的三代理与逐步骤红绿循环执行。
- 权限与安全影响：设计代理无 Bash；执行代理严格只读；实现代理的 Bash 仅限批准的红测/替代基线命令与 SHA-256 计算；产品代理不得运行会写测试或快照的命令。HITL 仍由主对话完成。
- 性能影响：每个 Plan 步骤增加测试实现、红测、绿测与两次 State 记录；代理调用与 token 消耗增加。通过串行步骤、重试上限、复用已批准映射与减少重复全量验证控制。
- 可维护性影响：测试实施契约集中在已批准测试用例文档；产品实施契约仍在 Plan；阶段 Skill 简版先建立骨架，后续按实际栈补全；State 证据可从文档与报告重建。

## 6. 设计方案

- **代理分工**：`test-case-design-agent`（Gate 4，文档与映射）→ `test-case-impl-agent`（测试文件 + red）→ 产品实现代理（产品文件）→ `test-case-execution-agent`（green/final）。产品实现代理不拥有测试文件。
- **逐步骤循环**：每个 Plan 步骤串行执行：Skill 置 `in_progress` → impl 写测试/夹具并执行红测（或 docs/not_applicable 替代/TC-D 基线）→ Skill 校验预期 → `record-implementation evidence_phase: red` → 产品代理 → 执行代理 green（核对指纹）→ `record-implementation evidence_phase: complete` → 步骤 `done`。全部步骤完成后执行代理 final，`record-test` → closure。
- **测试实现映射**：设计代理为每个 Plan 步骤与 TC 声明 `applicability`、测试文件/测试根、夹具、层级、预期初始结果（新行为 FAIL、回归/特征化 PASS、基础设施 BLOCKED）、预期红测模式、红/绿/最终命令与工作目录、回归范围、指纹策略；测试文件不得与 Plan 产品文件重叠。
- **能力感知回退**：不新增框架/工程。Vue 当前只有 `corepack pnpm typecheck`、`corepack pnpm build`；.NET/Python 无可构建工程；Vben vendor 测试不算应用测试。无测试基础设施时 impl 返回 `not_applicable`，执行批准的替代/TC-D 基线，不声称 TDD 测试红测；不可自动验证的必需验收使用 `UNVERIFIED/BLOCKED` 并阻止 finalize；若完全无可验证方法，设计代理返回 `needs_input`，Gate 4 不豁免 finalize。
- **测试指纹**：impl 在红测/基线后对测试文件/夹具计算 SHA-256（macOS `shasum -a 256`，fallback `sha256sum`）；无测试文件记 N/A。产品代理不得修改测试；执行代理 green/final 重新计算并比对；最终验证使用最近绿测 manifest，缺失 `BLOCKED`，不一致 `FAIL`。
- **失败归属**：测试代码/夹具 → impl；用例/命令/预期/范围 → design（重新 Gate 4）；产品行为 → 产品代理；Plan 缺口 → plan-agent；文档 → Skill；基础设施/无基线 → `BLOCKED`（Lite 硬停止建议 Full）。
- **State**：继续由 `state-agent` 唯一写入；Full 5 个 State、Lite 2 个；`coding/verification/closure` 只出现在 `next_stage`。`record-implementation` 增加 `evidence_phase`，不新增 action/阶段；plan State 记录逐步骤红/绿、测试文件/指纹、产品文件；test-cases State 记录执行代理 final 报告与最终指纹核对。
- **HITL**：Full 四道门禁、Lite 唯一测试用例门禁不变；测试实现、红测、绿测不新增人工确认。

## 7. 约束与兼容性要求

- 必须保留的现有能力：变更管理模板与流程、模块边界、Feature/变更记录/ADR 目录结构、Full 4 道 HITL、Lite 1 道 HITL、Full 5/Lite 2 State、`coding/verification/closure` 执行阶段语义。
- 不允许修改的模块或接口：业务代码、现有模块/架构设计、API 契约、历史变更记录、已批准 ADR、`.claude/settings.json`。
- 向后兼容要求：历史记录保留 `test-case-agent`/`test-agent` 的事实描述，不回溯改写；新工作流从新变更开始生效。
- 必须遵循的架构决策：ADR-0001（每应用私有 vendor）；不得把 Vben vendor 测试当应用测试基础设施。
- 其他技术约束：中文 Markdown；Agent/Skill 名称小写连字符；Agent `model: inherit`；子代理不能派生代理或直接向用户提问；新增/修改的 Agent/Skill 需要新 Claude Code 会话加载。

## 8. 实施任务

1. 记录历史文件 SHA-256 基线；创建本变更记录。
2. 创建三个测试 Agent：`test-case-design-agent`、`test-case-impl-agent`、`test-case-execution-agent`。
3. 创建三个阶段 Skill 与九个栈参考；内容为简版并标注待完善。
4. 更新 `state-agent`、`plan-agent`、`dotnet-agent`、`vue-agent`、`python-agent`、`tech-agent`。
5. 更新 `test-cases.md`、`plan.md`、`state-file.md` 模板、`plan-contract.md`、`workflow.md`、`AGENTS.md`。
6. 更新两个工作流 Skill 的测试代理接线、逐步骤循环、恢复与失败路由；清理现行引用后删除旧 `test-case-agent`、`test-agent`。
7. 执行静态校验、链接检查、枚举一致性、历史哈希复核与纸面走查；回填 §10/§11 并更新状态。

## 9. 验证方案

- 单元测试：不适用（配置与文档变更，无运行时代码）。
- 集成测试：不适用。
- 回归测试：确认未修改业务代码、既有模块/架构文档、历史变更记录或 ADR；实施前后复核以下 SHA-256 基线：
  - `docs/architecture/changes/0001-frontend-apps-scaffold.md`：`cc80a103646647052b4d556922bf8420866ccce5356358702c22d31dce5f6062`
  - `docs/architecture/changes/0002-ai-coding-workflow.md`：`8ce59939ceb0ea7ad8f72a2c69315601c2f90f7e514b34d4cb3222b8b9327cd0`
  - `docs/architecture/changes/0003-ai-coding-workflow-redesign.md`：`620efef05c4a9c93843d9fe6fd8b8e39a99835332350eee096a3cacf21aaad5b`
  - `docs/architecture/decisions/0001-per-app-vben-vendoring.md`：`915dae714cec63fb3348ad328d468b5650abded9a49fbacd3a9bdb873c8bfe2e`
  - `docs/modules/frontend/features/sso-login/api-contract.yaml`：`c3e0e0f3b931d8db2fbd4d7a999b70146b45ce087c447a7adbab381c0b912e9e`
  - `docs/modules/frontend/features/sso-login/changes/0001-sso-mock-login.md`：`7aafe6c582de2bb2fbcd08597b750f2d67702f2d0e54caba2a4e7d49f4a07e76`
  - `docs/modules/frontend/features/sso-login/design.md`：`ebf746471621b12a3a60469d76bbffff45191b04e3f520145d46307f125cd5f2`
  - `docs/modules/frontend/features/sso-login/requirements.md`：`2e281e2e6a255ae7786fb6daef1d373bb5adc8abb1d1cd659c5d55eb2971c67d`
  - `docs/modules/frontend/features/sso-login/test-plan.md`：`5a1c4cb7ced7ec45a6ec69a0003169c109a53633978e7d4d1c46d9eef275f2de`
  - `docs/modules/file/features/tags/api-contract.yaml`、`design.md`、`requirements.md`、`test-plan.md`：空文件，SHA-256 均为 `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`
- 架构约束测试：检查现行文件中的代理/工具/引用一致性；确认未引入新顶层目录、测试框架、依赖或业务代码。
- 功能验收标准：
  1. 11 个 Agent 与 6 个 Skill frontmatter 可解析；名称与文件名/目录一致；所有 Agent `model: inherit`。
  2. 工具集：design 为 `Read/Glob/Grep/Write/Edit`；impl 为 `Read/Glob/Grep/Write/Edit/Bash`；execution 为 `Read/Glob/Grep/Bash`，无 Write/Edit。
  3. 现行 `.claude/agents`、`.claude/skills`（历史与阶段参考场景说明除外）、模板、`workflow.md`、`plan-contract.md`、`AGENTS.md` 无旧代理实现引用。
  4. 三个阶段 Skill + 九个 reference 存在；Skill/TODO 标记存在；未来 browser 扩展只说明、不创建。
  5. Full 5/Lite 2 State；`stage`、`status`、`next_stage` 不变；`record-implementation` 仅增加 `evidence_phase`；无新增 State 文件/动作/门禁。
  6. 纸面走查：Full 多栈、Lite 缺陷、docs 步骤、无测试基建、回归预期 PASS、红测异常、红测 checkpoint/中断恢复、绿测失败与指纹变化、最终 manifest 缺失、旧代理恢复路径。
- 新会话加载冒烟：新增/修改的 Agent/Skill 需重启 Claude Code 后验证；本次不实际执行，需用户后续确认。

## 10. 最终实施结果

### 10.1 实际实施

- 新增：
  - `.claude/agents/test-case-design-agent.md`、`test-case-impl-agent.md`、`test-case-execution-agent.md`；
  - `.claude/skills/test-case-design/`、`test-case-impl/`、`test-case-execution/`（各含 `SKILL.md` 与 `references/{dotnet,python,vue}.md`，简版并标注待完善）。
- 删除：`.claude/agents/test-case-agent.md`、`.claude/agents/test-agent.md`（现行引用清理完成后删除）。
- 修改：
  - Agent：`state-agent.md`、`plan-agent.md`、`dotnet-agent.md`、`vue-agent.md`、`python-agent.md`、`tech-agent.md`；
  - 工作流 Skill：`coding-workflow-full/SKILL.md`、`coding-workflow-lightweight/SKILL.md`；
  - 模板：`.claude/workflow/templates/{plan,test-cases,state-file}.md`；
  - 文档：`docs/development/workflow.md`、`docs/development/plan-contract.md`、`AGENTS.md`；
  - 本变更记录。
- 未发现与原计划的实质差异。阶段 Skill 按用户要求先写简版，详细各栈测试规范留待后续完善。

### 10.2 实际验证

- 结构校验：11 个 Agent 与 6 个 Skill 的 frontmatter 均可解析，`name` 与文件名/目录一致，所有 Agent 为 `model: inherit`。
- 工具集校验：design = `Read, Glob, Grep, Write, Edit`；impl = `Read, Glob, Grep, Write, Edit, Bash`；execution = `Read, Glob, Grep, Bash`（无 Write/Edit）。
- 引用清理：现行 `.claude/agents`、`.claude/skills`、模板、`workflow.md`、`plan-contract.md`、`AGENTS.md` 中无 `test-case-agent`/`test-agent` 实现引用；历史变更记录 0002/0003 与本记录中的历史说明保留。
- 文件与链接：三个阶段 Skill、九个 reference 均存在；三个新 Skill 共 27 处 TODO/待完善标记；对 11 个更新文档做相对 Markdown 链接检查，缺失 0 个。
- 契约一致性：Full 5/Lite 2 State 不变；`stage`、`status`、`next_stage` 枚举不变；State 动作集合不变；`record-implementation` 仅新增 `evidence_phase: red | complete`；test-cases owner 为 `test-case-design-agent`；最终 PASS 只来自 `test-case-execution-agent`。
- 纸面走查：已检查 Full 多栈、Lite 缺陷、docs 步骤、无测试基建、回归预期 PASS、红测异常、red checkpoint/中断恢复、绿测失败与指纹变化、最终 manifest 缺失、失败归属与恢复路径在文档与 Skill 中的描述一致。
- 历史与范围：§9 所列 13 个历史文件 SHA-256 全部复核通过；变更集中在 `.claude/**`、`docs/development/**`、`AGENTS.md` 与本变更记录，未修改 `apps/`、`aspnet-core/`、`fast-api/`、`.claude/settings.json`、`docs/development/testing-strategy.md`、架构图文件，未初始化 Git。

### 10.3 未执行项与限制

- 未运行真实测试/构建：本次为工具链与文档变更，仓库当前无前端单测框架、无 .NET/Python 可构建工程，相关验证不适用。
- 未做新会话加载冒烟：新增/修改的 Agent/Skill 需要重启 Claude Code 后才会加载，需用户后续确认；本次不声称已完成运行时加载验证。
- 逐步骤红绿循环、指纹比对与失败路由目前只完成文档级一致性检查，尚未在真实变更中演练。
- 阶段 Skill 的栈命令矩阵、示例与浏览器维度仍为待完善项；实际使用时以 Agent 文件与 `workflow.md` 为准。

## 11. 文档更新记录

- 2026-12-13：创建本变更记录；记录历史文件 SHA-256 基线；实施进行中。
- 2026-12-13：完成三代理、阶段 Skill/参考、模板与流程文档接线；删除旧测试代理；完成静态校验与历史哈希复核；回填 §10，状态更新为「已完成」。

## 12. 关联信息

- 相关需求：用户提供的测试 agent 架构图（设计 / 实现 / 执行三阶段、按栈参考、浏览器维度未来扩展）
- 相关架构决策：无（遵循 ADR-0001，未修改）
- Git 分支：未初始化 Git 仓库
- Pull Request：无
- Git Commit：无
- 工作流 State：本变更为工具链交付，不启动运行态 State 目录
