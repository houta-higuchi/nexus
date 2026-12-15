# 变更记录

## 1. 基本信息

- 变更编号：ARCH-CHG-0002
- 变更名称：AI 编码工作流（Skill / Agent / State）
- 变更类型：架构变更（工程流程与 AI Coding 工具链）
- 当前状态：已完成
- 创建时间：2026-12-13
- 关联变更：无
- 关联架构决策（ADR）：无

## 2. 变更背景与原因

仓库已建立模块化文档体系与强制变更管理，但 AI 编码仍缺少统一的工作流：

- `.claude/agents/` 为空，`.claude/skills/` 仅有 `change-management`，没有从需求/缺陷到编码、测试、文档回填的完整流程。
- 新功能、缺陷修复的执行顺序、审批点、文档关联与验证证据依赖人工约定，跨会话难以恢复，也无法判断「是否全部完成」。
- 仓库强调变更记录、模块边界、文档同步与「未验证不得宣称完成」，需要用流程与状态文件把这些约束固化到 Agent 协作中。

目标：建立两条由自然语言驱动的开发流程——完整流程（需求 → 技术设计 → 任务 → 编码 → TDD 验证）与轻量流程（Spec → Plan → 编码 → 验证），以 `main-agent` 维护的 State 文件收敛进度，最终以「所有 state 完成」作为交付标准。

## 3. 变更内容

- 新增两个 Skill（主对话编排）：
  - `coding-workflow-full`：完整流程，manage/tech 两个阶段强制人工审批。
  - `coding-workflow-lightweight`：轻量流程（fix bug），默认无审批，命中风险条件时暂停升级。
- 新增 10 个 Agent：
  - 文档/状态类：`manage-agent`、`tech-agent`、`task-agent`、`spec-agent`、`plan-agent`、`main-agent`。
  - 实现/验证类：`dotnet-agent`、`vue-agent`、`python-agent`、`test-agent`。
- 新增 State 契约与模板：`.claude/workflow/templates/state-file.md`，运行态状态存放于 `.claude/workflow/state/<change-id>/`，包含 `_index.state.md` 与逐文档状态文件。
- 新增文档模板：完整流程 `templates/tasks.md`；轻量流程 `templates/spec.md`、`templates/plan.md`。
- 补写 `docs/development/workflow.md`（工作流权威说明）与 `docs/development/task-contract.md`（Task 文档契约）。
- 在 `AGENTS.md` 增加编码工作流入口引用。
- 不修改任何业务代码、模块设计、运行时架构、依赖或 CI。

## 4. 变更范围

### 4.1 涉及范围

- 涉及模块：无（开发工具链与流程文档）
- 涉及功能：AI 编码工作流（完整模式、轻量模式、State 收敛、TDD 验证）
- 涉及组件：`.claude/skills/**`、`.claude/agents/**`、`.claude/workflow/**`、`docs/development/workflow.md`、`docs/development/task-contract.md`、`AGENTS.md`
- 涉及 API：无
- 涉及数据库：无
- 涉及基础设施：无运行时基础设施；仅本地 Claude Code 工具配置与工作流文档

### 4.2 不涉及范围

- `apps/`、`aspnet-core/`、`fast-api/` 的任何业务代码或运行配置
- 现有模块设计、架构设计、API 契约、测试计划等当前有效文档
- 既有变更记录（含 ARCH-CHG-0001、FUNC-CHG-0001）与已批准的 ADR
- 新增第三方依赖、前端测试框架、CI/CD、容器或部署配置
- 修改 `.claude/settings.json` 权限、初始化 Git 仓库
- 实际执行一次真实功能开发或缺陷修复工作流

## 5. 影响分析

- 架构影响：不改变系统运行时架构与模块边界；新增开发阶段的 Agent 协作与状态收敛约定，属于工程流程层变更。
- 模块依赖影响：无。工作流只读取/写入文档与 State，不引入模块间代码依赖。
- API 兼容性影响：无。
- 数据结构及数据迁移影响：无。
- 现有功能影响：无运行时行为变化；后续开发任务将按新流程生成变更记录、文档与 State，并受人工审批门禁约束。
- 权限与安全影响：Agent 以最小工具集运行；`test-agent` 只读（Read/Glob/Grep/Bash），不写代码；不涉及密钥或生产数据。子代理不能进行人工交互，审批必须在主对话完成。
- 性能影响：多代理调用增加 token 消耗；通过阶段边界调用、任务切片、重试上限与精简模板控制。
- 可维护性影响：工作流协议集中在 `docs/development/workflow.md`，Skill/Agent 只引用不重复；State 为派生进度视图，可从文档、审批与验证证据重建。

## 6. 设计方案

- **编排模型**：Skill 在主对话中充当状态机，逐步调用子代理；`main-agent` 是唯一的 State 写入者，不调度其他代理。人工审批由主对话的 `AskUserQuestion` 完成，子代理只能返回问题清单。
- **完整流程**：`manage-agent`（需求 + 变更记录草案，人工审批）→ `tech-agent`（Feature/架构设计、API 契约、测试计划，人工审批）→ `task-agent`（变更级任务文档）→ 按技术栈调度实现代理 → `test-agent` 独立验证 → `main-agent` 递归收敛 State。
- **轻量流程**：`spec-agent`（复现、规格、风险标记、变更记录）→ 风险门禁 → `plan-agent`（最小修复计划）→ 实现代理 → `test-agent` 验证 → `main-agent` 收敛。默认无人工审批；涉及模块边界、跨模块契约、ADR、数据库迁移、破坏性 API、安全/权限行为、跨模块或多应用改动、范围明显扩大时暂停，由用户选择继续、转完整流程或终止。计划阶段若发现新风险或范围扩张，同样进入风险门禁，State 置等待审批。
- **文档与关联**：Feature 当前有效文档保持 `requirements.md`、`design.md`、`test-plan.md`、`api-contract.yaml`；Task/Spec/Plan 为变更级历史产物，放在 `changes/` 下并与变更记录双向链接，落实「文档内部建立关联」。
- **State 契约**：`.claude/workflow/state/<change-id>/`，状态枚举 `pending | in_progress | waiting_approval | blocked | done | cancelled`；history append-only；审批记录独立于状态；所有 State 满足完成条件后 `main-agent` 才判定整体完成。
- **验证与 TDD**：实现代理测试先行并记录「先失败、后通过」证据；`test-agent` 独立运行类型检查/构建/测试/验收用例，检查负向用例、范围与文档一致性；无测试基础设施的前端以 typecheck/build/集成检查替代，不虚构单测；.NET/Python 尚无工程时如实报告 blocked。
- **变更管理衔接**：manage/spec agent 使用强制模板创建变更记录；审批结果同步状态；完成后由 Skill 回填 §10/§11，未验证不得标记完成。

## 7. 约束与兼容性要求

- 必须保留的现有能力：`change-management` 流程与模板、模块边界规则、Feature/变更记录/ADR 的现有目录结构、前端构建与验证命令。
- 不允许修改的模块或接口：业务代码、既有模块/架构文档、既有变更记录与 ADR、`.claude/settings.json` 权限。
- 向后兼容要求：新工作流为增量能力，不影响现有文档与命令；不使用时系统行为不变。
- 必须遵循的架构决策：ADR-0001（每个前端应用私有 vendor）；不得因本变更修改或绕过。
- 其他技术约束：中文文档；skill/agent 名称小写连字符；不新增顶层目录；`model: inherit`；新建/修改的 skill 与 agent 需新会话加载；子代理不能再派生代理。

## 8. 实施任务

1. 创建本变更记录（ARCH-CHG-0002），明确范围与不涉及范围。
2. 补写 `docs/development/workflow.md`、`docs/development/task-contract.md`，创建 `.claude/workflow/templates/state-file.md`。
3. 编写 10 个 Agent 文件（文档/状态类优先，再实现/测试类）。
4. 编写两个 SKILL.md 与 tasks/spec/plan 模板，接入 Agent、State 与变更管理。
5. 在 `AGENTS.md` 增加编码工作流入口引用。
6. 执行静态校验与流程走查；回填本记录 §10/§11，更新状态。

## 9. 验证方案

- 单元测试：不适用（配置与文档变更，无运行时代码）。
- 集成测试：不适用。
- 回归测试：确认未修改任何业务代码、既有文档、变更记录或 ADR。
- 架构约束测试：检查模块边界文档未被修改；工作流文档与 Agent 均声明只依赖公开文档与路径；未引入新顶层目录或依赖。
- 功能验收标准：
  1. 2 个 SKILL.md 与 10 个 Agent 文件 frontmatter 可解析，名称与文件名/目录名一致，必需字段齐全。
  2. Skill 中引用的 Agent、模板、State 路径与状态枚举全部存在且一致。
  3. `docs/development/workflow.md`、`task-contract.md` 及相关模板中的链接有效，目录结构符合 AGENTS.md 第 6 节。
  4. 四种纸面走查通过：完整流程、无风险轻量修复、命中模块边界升级、从半完成 State 恢复。
  5. 本记录包含完整模板章节、涉及/不涉及范围与验证结论。
- 新会话加载冒烟：新建的 Skill/Agent 需重启 Claude Code 后验证可发现与调度；本次不实际执行（需用户确认）。

## 10. 最终实施结果

已完成。本次交付为 AI 编码工作流的 Skill / Agent / 模板与流程文档，不涉及业务代码。

- 实际变更内容：
  - 新增 `coding-workflow-full` 与 `coding-workflow-lightweight` 两个入口 Skill，由主对话完成编排与人工审批。
  - 新增 10 个 Agent：`manage-agent`、`tech-agent`、`task-agent`、`spec-agent`、`plan-agent`、`main-agent`、`dotnet-agent`、`vue-agent`、`python-agent`、`test-agent`。
  - 新增 `.claude/workflow/templates/state-file.md`，定义逐阶段 State 与 `_index.state.md` 模板、状态枚举、审批与证据区。
  - 新增 `tasks.md`、`spec.md`、`plan.md` 文档模板。
  - 补写 `docs/development/workflow.md`（工作流权威说明）与 `docs/development/task-contract.md`（Task 文档契约）。
  - 在 `AGENTS.md` 增加编码工作流入口引用。
- 修改涉及的模块和文件：
  - `.claude/skills/coding-workflow-full/**`、`.claude/skills/coding-workflow-lightweight/**`
  - `.claude/agents/*.md`（10 个文件）
  - `.claude/workflow/templates/state-file.md`
  - `docs/development/workflow.md`、`docs/development/task-contract.md`
  - `AGENTS.md`
  - 本变更记录
  - 未修改任何业务代码、既有模块/架构文档、既有变更记录或 ADR。
- 测试结果：
  - 静态校验通过：13 个 SKILL/Agent 文件（含现有 `change-management`）frontmatter 经 YAML 解析成功；名称与目录/文件名一致；Skill / Agent 必需字段齐全；Agent 均使用 `model: inherit`，`test-agent` 仅含只读工具；Skill 引用的 Agent 与模板路径均存在；Markdown 链接有效；State 状态枚举在 Skill、workflow.md、main-agent 与 State 模板中一致；无乱码或 TODO 占位。
  - 纸面走查通过：完整流程新功能、无风险轻量修复、轻量风险升级、半完成 State 恢复四种路径的门禁顺序、路径选择、State 收敛、重试/升级与完成条件闭环。
  - 会话发现：两个新 Skill 在当前会话已被列为可用 Skill；Agent 调度与新会话加载冒烟未执行（计划 §9 已注明默认不执行），需重启 Claude Code 后验证。
  - 未执行真实业务变更或真实端到端工作流；本仓库无统一构建命令且非 Git 仓库。
- 与原计划的差异：
  - 细化了 `main-agent` 的 create upsert、索引 `next_stage` 聚合、依赖检查与阻塞证据接收；轻量流程增加计划阶段的新风险门禁；`test-agent` 补齐统一交接字段。均未改变交付范围。
  - 轻量升级按 `workflow.md` 规则执行：轻量变更记录标记「已拒绝」，完整流程使用新变更编号，不复用旧记录。
- 遗留问题：
  - 新会话 Agent 发现/调度冒烟与一次真实端到端工作流演练尚未执行。
  - 前端仍无单元测试框架，.NET / Python 仍无可构建工程；首次真实使用时相关任务可能阻塞，需要后续工程与测试基础设施支持。
  - `.claude/workflow/state/` 为运行态目录，首次使用由 `main-agent` 创建，本次未生成 State。

## 11. 文档更新记录

- 2026-12-13：创建本变更记录与工作流设计，待实施完成后回填结果。
- 2026-12-13：新增两套编码工作流 Skill、10 个 Agent、State 与 tasks/spec/plan 模板；补写 `docs/development/workflow.md`、`docs/development/task-contract.md`；更新 `AGENTS.md` 工作流入口；回填本记录 §10/§11，状态更新为已完成。
- 2026-12-13：按用户要求将 `main-agent` 更名为 `state-agent`，同步更新 Agent 文件、两个 Skill、State 模板与现行开发文档中的引用；本记录上述正文保留交付时的名称，不作改写。

## 12. 关联信息

- 相关需求：用户提供的「编码工作流」设计图（Full/Lightweight Mode、Agent 分工、State 收敛）
- 相关架构决策：无（遵循 ADR-0001，未修改）
- Git 分支：未初始化 Git 仓库
- Pull Request：无
- Git Commit：无
- 工作流 State：本变更为工具链交付，不启动运行态 State 目录
