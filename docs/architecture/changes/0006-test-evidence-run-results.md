# 测试运行结果与 State 测试证据区确定性更新

> 变更编号：ARCH-CHG-0006
> 状态：已完成（2026-12-13 人工批准 P1/P2 实施）
> 实施范围：P1（manifest/schema、runner、JUnit/exit-code adapter、运行结果快照、reducer/summary、工具自测）与 P2（State 证据区、state-agent/测试代理/Skill/文档接线）；P3/P4 不实施。
> 信任边界：本地 L2 机械复核，不宣称 CI 级防篡改；`preconditions` 只披露，runner 不负责满足；当前仅注册 `junit-xml` 与 `exit-code` 两个 adapter。
> 实际实施结果、文件清单、验证与设计差异见 §10，文档更新见 §11。

## 1. 基本信息

- 变更编号：ARCH-CHG-0006
- 变更名称：测试运行结果与 State 测试证据区确定性更新
- 变更类型：架构变更（AI 编码工作流 / 测试验证工具链）
- 当前状态：已完成
- 创建时间：2026-12-13
- 完成时间：2026-12-13
- 关联变更：
  - ARCH-CHG-0004：建立 `test-case-design-agent`、`test-case-impl-agent`、`test-case-execution-agent` 三代理、按 Plan 步骤的 TDD 红绿循环与测试文件指纹。
  - ARCH-CHG-0005：建立 Full 五道人工门禁、六个 State 与功能拆分；本次不改变其门禁数量、State 阶段数与测试代理职责边界。
  - 本次仅对「测试结果如何成为可核验证据、如何驱动 State」提出增量设计；上述历史变更正文保持原样。
- 关联架构决策（ADR）：待定。若本设计获批，评估新增 ADR（本地测试运行结果与信任边界），不修改既有 ADR。
- 建议实施范围：P1（只读运行结果链）与 P2（State 证据区与最终门禁）；P3/P4 另行裁决。
- 本次修订说明：
  - 删除本地 append-only 事件日志、事件类型、事件哈希链与事件 schema；
  - 改为每次运行生成一份 `run-result.json` 快照，并在启动时写 `status: running` 占位，结束后原子替换为 `complete/aborted`；
  - reducer 直接读取结果快照并输出 summary；
  - 其他核心约束（manifest、runner、adapter、State 证据区、finalize 校验）保留。

## 2. 变更背景与原因

### 2.1 现状

当前 Full/Lite 的测试链路是：

```text
test-case-design-agent
  └─ test-cases.md + 测试实现映射（Full Gate 5 / Lite 唯一 HITL）

test-case-impl-agent
  └─ 写测试/夹具 → 执行红测/替代基线 → 计算测试文件 SHA-256 → 返回报告

产品实现代理
  └─ 只改产品文件

test-case-execution-agent
  └─ 独立执行绿测/最终验证 → 返回结构化报告（PASS / FAIL / BLOCKED）

Skill → state-agent
  └─ 读取报告与文档 → 写 plan.state.md / test-cases.state.md / _index.state.md
```

现有约束是合理的：测试代码只由测试实现代理编写，执行代理只读且独立执行，测试用例在 Gate 5 与测试实现映射一并批准，测试文件用 SHA-256 约束，Plan 步骤按「红测 → 产品实现 → 绿测」串行。问题在于**测试事实的采集与裁决仍依赖 Agent 报告和 LLM 解释**。

### 2.2 问题

1. **证据来源是 Agent 叙述，不是测试进程事实。**
   - `test-case-impl-agent` 与 `test-case-execution-agent` 有 Bash，可以运行命令；但它们返回的是自然语言/结构化报告。
   - 报告中的 `passed: true` 仍是 Agent 的断言。即使要求 JSON 格式，JSON Schema 只能防止格式幻觉，不能证明命令真的执行过、退出码真的为 0、报告真的来自该次运行。

2. **State 更新不是确定性的。**
   - `state-agent` 是 LLM，依据报告与文档写 Markdown State；没有 schema、事务、锁，也没有“报告与 State 一致”的机械校验。
   - 它可能漏读字段、误判 PASS、把未验证项写成完成，或把旧报告用于新状态。
   - 当前 State 是进度视图，不是事实来源；但没有工具强制“视图必须与事实一致”。

3. **部分进度与最终裁决混在一起。**
   - 100 个用例中通过 5 个时，`test-cases.state.md` 不应标记完成；目前也只能把部分证据放在 `plan.state.md`。
   - 需要明确：部分进度只是证据视图，不能成为 PASS；最终裁决只能来自最后一次完整、已完成的最终运行。

4. **上游 State 不能递归置 done。**
   - `requirements`、`feature`、`spec`、`design` 在 Gate 批准后保持 `in_progress`，只有 `finalize` 统一置 `done`。
   - 这不应被“递归向上更新”的直觉破坏；State 应由确定性规则从文档、审批与证据重算，而不是向下游传播“完成”。

5. **当前仓库的测试基础设施有限。**
   - 前端应用目前只有 typecheck/build，没有应用单元测试框架；.NET/Python 目录没有可构建工程；仓库未初始化 Git；没有 CI。
   - 因此本设计不能假设“跑一次 pytest 就完事”，必须同时支持单元测试、浏览器测试、构建/类型检查、契约检查、文档检查与无法自动化的手工项。

6. **手工用例缺少可核验证据。**
   - 手工项不能由 Agent 声称“人工验证通过”就计入 PASS；在形成可核验证据前，应保持 `UNVERIFIED` 并阻止 finalize。

### 2.3 为什么去掉事件总线

初稿曾设计本地 append-only JSONL 事件总线：`run.started`、`case.result`、`run.finished` 等事件，加事件哈希链，由 reducer 回放。它适合多消费者、实时流式进度和严格事件顺序，但当前工作流不具备这些需求：

- 单机、串行、一个变更通常只有一个活跃测试步骤；
- 唯一消费者是 reducer，不需要向多个订阅者分发；
- 现有测试报告（JUnit/TRX/Vitest/Playwright JSON）通常是运行结束后生成，事件总线并不能自动提供可靠的实时 5/100；
- 事件类型、事件 schema、哈希链、顺序校验会显著增加实现与评审成本，而它们不是“测试事实来自 runner”的必要条件。

因此改为**运行结果快照**模型：

```text
manifest（Gate 5 批准）
      │
      ▼
runner（唯一执行入口）
  ├─ 启动时写 <run_id>.result.json（status: running）
  ├─ 执行批准命令，捕获退出码/原始报告/指纹
  ├─ adapter 把原始报告映射为 cases/checks
  └─ 原子替换为最终 <run_id>.result.json（complete/aborted）
      │
      ▼
reducer（读取最新结果快照，机械校验）
      │
      ├─ evidence-summary.json
      └─ verdict：RED_OK / GREEN_OK / FINAL_PASS / FAIL / BLOCKED / INCOMPLETE
      │
      ▼
State 证据区（确定性生成）→ finalize 校验
```

去掉事件总线后保留的核心：

- runner 产生事实，Agent 不再自报 PASS；
- Gate 5 批准的 manifest 与运行 profile 约束“跑什么、怎么跑、期望什么”；
- reducer 机械校验覆盖、命令、指纹、artifact、最新尝试与最终性；
- State 测试证据区由工具生成，state-agent 不得根据报告推断测试结果。

去掉事件总线后失去的能力：

- 单次运行内的实时逐用例进度；
- append-only 事件顺序与事件哈希链；
- 多消费者/流式订阅能力。

这些能力可以作为未来独立变更（流式 adapter/事件总线/CI）重新引入，不影响本期“本地 runner 事实 + reducer 裁决”的主体设计。

### 2.4 评审结论速览

| 问题 | 本设计的结论 |
| --- | --- |
| 100 个用例中通过 5 个，能否准确更新测试用例 State？ | 运行结束后，结果快照可准确给出 5/100；`plan.state.md` 可显示该进度，`test-cases.state.md` 仍只在最终裁决时写入，5/100 不导致完成。**不做单次运行内的实时 5/100。** |
| 测试用例 State 更新后，能否递归向上更新所有 State？ | 不做递归完成传播；上游 State 保持 `in_progress`，`finalize` 统一校验并置 `done`；`_index.state.md` 由规则重算。 |
| 单元测试通过是否是工程级事件？ | 只有由 runner 产生结果、reducer 机械裁决时才是可复核测试事实；Agent 自报不是。本期达到本地 L2，不宣称 CI 级防篡改。 |
| 浏览器/单元/其他测试能否统一接入？ | 通过 adapter 统一为 cases/checks；当前仓库只有前端 typecheck/build，浏览器与 .NET/Python 测试不具备时如实 `BLOCKED`。 |
| 还需要事件总线或 RabbitMQ/Kafka 吗？ | 不需要；本期使用每次运行一份结果快照。事件总线仅在未来需要实时流式进度/多消费者时另立变更。 |

### 2.5 目标

1. 让测试结果由 runner/adapter 产生，Agent 只消费证据，不再以 Agent 叙述作为 PASS 依据。
2. 用 Gate 5 批准的机器可读 manifest 定义“应该有哪些用例、用哪个命令、在哪个目录、期望什么结果”。
3. 用确定性 reducer 校验覆盖、状态、命令、指纹、运行完成度与最终性，输出可复核的 verdict。
4. 让 State 的测试证据区由确定性工具生成；运行结束后的部分进度可见，但只有最终完整 PASS 才能完成。
5. 兼容现有三测试代理、五道门禁、按步骤 TDD 与测试指纹；不新增业务代码、测试框架或 CI。
6. 明确保证边界：本期做到“本地可机械复核”，不宣称平台级防篡改；CI/隔离执行单独规划。

## 3. 变更内容

### 3.1 新增能力

| 能力 | 说明 |
| --- | --- |
| 测试 manifest | Gate 5 与测试用例一并批准的机器可读契约：用例 ID、覆盖项、owner 步骤、选择器/测试文件、期望红/绿/最终结果、运行 profile、命令、工作目录、adapter、指纹策略。 |
| Runner wrapper | 唯一测试执行入口：只接受 manifest 中已批准的 profile，校验 manifest 哈希/命令/目录，执行命令，记录退出码、时间、测试文件哈希与原始报告。 |
| Adapter | 把 JUnit XML、TRX、Vitest JSON、Playwright JSON、退出码等原始结果映射为 cases/checks，写入运行结果快照；按 adapter 注册契约扩展，不绑定语言或测试框架。 |
| 运行结果快照 | 每次运行一份 `run-result.json`；启动时写 `status: running`，结束后原子替换为 `complete/aborted`；不再有事件流。 |
| Reducer/Validator | 确定性校验：schema、manifest 哈希、profile、命令、预期用例集合、重复/未知用例、期望状态、指纹、完成度、最终性与必要覆盖。 |
| Evidence summary | reducer 输出的机器事实：逐用例结果、逐步骤结果、verdict、指纹、运行引用、覆盖情况；是测试证据的事实来源。 |
| State 证据区 | State 文件中由工具生成的受保护区块；state-agent 不得改写；finalize 校验其哈希与 summary 一致。 |
| 测试类型适配 | 统一处理逐用例、聚合检查与手工项，覆盖单元、组件、浏览器/E2E、API/契约、构建/typecheck/lint、文档、性能/安全/可访问性/视觉等可扩展类别；手工项不产生 PASS 结果。 |

### 3.2 修改的现有行为

- **Gate 5**：除测试用例文档与测试实现映射外，同时批准 manifest 与运行 profile；记录 manifest 内容哈希。manifest 实质变化 = Gate 5 重新批准。
- **测试实现代理（红测）**：只能通过 runner 执行已批准的红测/替代基线 profile；不得绕过 runner 直接运行测试并自报结果。
- **测试执行代理（绿测/最终）**：只能通过 runner 执行已批准的 green/final profile；读取 reducer 输出的 summary 作为独立证据，不直接采信红测报告。
- **state-agent**：
  - 不再从自然语言测试报告中推断 PASS/FAIL；
  - `record-implementation` 与 `record-test` 只接受 reducer 生成的 summary 与哈希；
  - State 的测试证据区由确定性工具生成，state-agent 只能原样保留；
  - `finalize` 校验证据区哈希、summary、最终 verdict 与六个 State 的一致性。
- **部分进度**：`plan.state.md` 可显示运行结束后的步骤/用例进度；`test-cases.state.md` 仍只在最终裁决时更新，不因 5/100 提前完成。
- **上游 State**：保持 `in_progress` 直到 `finalize`；不递归置 done。State 是派生的，不替代变更记录。

### 3.3 废弃/降级的内容

- 废弃本地 append-only 事件总线、事件类型、事件哈希链与事件 schema。
- 废弃“执行 Agent 返回自由文本/自报 JSON 即可作为 PASS 依据”的做法。
- 降级“手工修改 State 测试证据区”的权限：该区只允许生成器写入。
- 不采用 RabbitMQ/Kafka 作为本地测试结果通道；不引入数据库、消息队列或 CI 依赖。
- 不新增“每个测试用例实时写一次 State”的机制；部分进度写到证据/计划视图，最终裁决写 test-cases State。
- 不提供单次运行内的实时逐用例进度；若未来需要，另立流式 adapter/事件总线变更。

## 4. 变更范围

### 4.1 涉及范围

本变更只涉及 AI 编码工作流的测试证据与 State 工具链，不涉及 Nexus 业务模块。

- 涉及模块：AI 编码工作流（测试验证与 State 管理）。
- 涉及功能：测试 manifest、运行 profile、运行结果快照、reducer、State 测试证据区、finalize 校验。
- 涉及组件：`test-case-design-agent`、`test-case-impl-agent`、`test-case-execution-agent`、`state-agent`、两个 coding-workflow Skill、测试/State 模板及工具脚本。
- 涉及 API：无（不改变业务 API；内部 manifest/run-result 为工作流契约）。
- 涉及数据库：无。
- 涉及基础设施：本地文件系统（结果快照、artifact、manifest）；不新增服务、消息队列或 CI。

拟新增（批准后）：

- 变更级测试 manifest 与测试用例文档同目录，建议命名 `<NNNN-slug>.test-manifest.json`。
- `.claude/workflow/schemas/test-manifest.schema.json`：manifest 结构契约。
- `.claude/workflow/schemas/test-run-result.schema.json`：运行结果快照结构契约。
- `.claude/workflow/tools/test-evidence/`：runner、adapter、adapter 注册表（`adapters/registry.json`）、reducer、State 证据区渲染器及其自测。
- `.claude/workflow/evidence/<change_id>/`：运行态结果/artifact 目录（运行时生成，不在此次设计中创建）。
- 可选 `.claude/workflow/manifests/`：若决定集中存放 manifest；默认建议与测试用例文档同目录，减少 Gate 5 评审跳转。

拟修改（批准后，具体文件在实施 Plan 中确认）：

- `.claude/agents/test-case-design-agent.md`：输出 manifest 与运行 profile；Gate 5 前由 Skill 运行 manifest freeze/lint。
- `.claude/agents/test-case-impl-agent.md`：红测只能通过 runner；提交 run_id/summary，不再自报逐用例结论。
- `.claude/agents/test-case-execution-agent.md`：green/final 只能通过 runner；读取 summary；保留只读边界，不直接写证据。
- `.claude/agents/state-agent.md`：`record-implementation`/`record-test` 的输入改为 summary；证据区只读；finalize 校验证据区。
- `.claude/workflow/templates/test-cases.md`：增加 manifest/run profile 关联、manifest 哈希与证据要求。
- `.claude/workflow/templates/state-file.md`：增加受保护的测试证据区说明。
- `.claude/skills/test-case-design/`、`test-case-impl/`、`test-case-execution/`：同步 runner/manifest 流程。
- `.claude/skills/coding-workflow-full/SKILL.md`、`coding-workflow-lightweight/SKILL.md`：Gate 5、State 更新与 finalize 接线。
- `docs/development/workflow.md`、`docs/development/plan-contract.md`、`AGENTS.md`：同步当前有效契约。
- 受影响变更的变更记录与 State：仅在新流程实施后按新契约写入，不回写历史。

### 4.2 不涉及范围

- 不新增业务代码、模块、API、数据库、迁移、前端/后端工程或运行态 State。
- 不新增测试框架、依赖、CI/CD、容器、部署配置或 `.claude/settings.json` 修改。
- 不初始化 Git，不改变仓库无 Git/无 CI 的现状。
- 不修改 `docs/excalidraw/*`、`docs/development/testing-strategy.md`、已批准 ADR、ARCH-CHG-0001～0005 历史正文及其他历史变更记录。
- 不改变五道门禁、六个 Full State、两个 Lite State、三测试代理职责划分、按步骤 TDD 顺序与测试指纹要求。
- 不把手工测试自动化，不把手工项计为自动 PASS，不为手工项伪造结果。
- 不实现“平台级防篡改”或“CI 级隔离执行”；这些属于后续独立变更。
- 不实现单次运行内实时逐用例进度或事件总线；如未来需要，另立变更。
- 不修改 Nexus 业务模块边界，不新增模块间依赖。

## 5. 影响分析

- **架构影响**：在现有测试代理与 State 之间增加确定性运行结果层；新增本地工具与运行态结果目录；不改变产品架构。
- **模块依赖影响**：不新增业务模块依赖；工具只依赖 Python 3 标准库（建议）与现有测试命令，不引入第三方包。
- **API 兼容性影响**：不改变业务 API；测试 manifest/run-result 是工作流内部契约，需版本化。
- **数据结构及数据迁移影响**：新增 manifest、运行结果快照、summary 与 State 证据区；无数据库迁移。历史变更的 State/文档不迁移、不改写。
- **现有功能影响**：Gate 5、红测、绿测、最终验证、State 更新与 finalize 的输入输出发生变化；人工审批点不增加。
- **权限与安全影响**：
  - 测试日志可能含敏感信息；运行结果只保存摘要与哈希，原始输出放受限 artifact，禁止写入密钥/令牌。
  - 本地结果文件与工具可被同一 OS 用户修改；结果哈希/State summary 哈希只能发现普通不一致，不能抵抗恶意篡改；本期明确接受该边界。
  - 测试执行代理仍只读仓库文件，但可通过 runner 触发证据目录写入；runner 只写证据目录。
- **性能影响**：runner 包装带来少量进程/IO 开销；工作流仍串行，无并发压力。
- **兼容性影响**：新契约只对获批后的新变更生效；旧变更保持现有记录与 State。新 Agent/工具需新会话加载。
- **Agent 行为影响**：测试设计/实现/执行/State 四个代理的输入输出与写入边界需同步修订；产品代理不受影响。
- **可观测性影响**：不再有事件流/实时进度；以“运行结束后的结果快照 + summary”作为观测单位。

## 6. 设计方案

### 6.1 设计原则

1. **Runner 是事实来源**：测试是否运行、退出码、原始报告、测试文件哈希由 runner 记录，Agent 不生产这些事实。
2. **Manifest 是批准契约**：Gate 5 批准“测什么、怎么跑、期望什么”，运行只能使用批准 profile。
3. **Reducer 是法官**：只看 manifest + 运行结果 + 指纹，输出确定性 verdict；不做自然语言解释。
4. **State 是视图**：证据 summary 是测试事实来源；State 证据区由工具生成，不能反向成为事实。
5. **人工门禁不自动化**：Gate 5 仍需人工确认 manifest 与测试用例；工具不能替人批准。
6. **本地优先、最小依赖**：单次运行结果 JSON + Python 3 标准库；不使用消息队列/数据库/CI。
7. **诚实披露**：本地结果哈希不是防篡改；测试通过不等于测试有效；手工项不能被自动通过；不提供实时逐用例进度。

### 6.2 目标架构

```text
Gate 5（人工）
  ├─ test-cases.md（人读）
  └─ <NNNN-slug>.test-manifest.json（机读，含 run_profiles）
           │ 批准时记录 manifest_sha256
           ▼
runner wrapper ── 校验 manifest 哈希/命令/cwd/profile
  ├─ 写 <run_id>.result.json（status: running）
  ├─ 执行已批准命令（argv，无 shell 拼接）
  ├─ 记录退出码 / 时间 / 测试文件哈希
  ├─ 保存原始报告 artifact + artifact hash
  ├─ 调用 adapter → cases/checks
  └─ 原子替换为最终结果（complete/aborted）
           │
           ▼
reducer/validator
  ├─ schema + manifest 覆盖/command/cwd/指纹/finality 校验
  ├─ 输出 evidence-summary.json + verdict + 进度
  └─ 输出 State 证据区所需数据
           │
           ├──────────────► state-evidence 渲染器 → State 受保护证据区
           │
           └──────────────► state-agent / finalize 读取 summary 哈希与 verdict
```

职责边界：

| 组件 | 可以做 | 不可以做 |
| --- | --- | --- |
| test-case-design-agent | 写测试用例、manifest、run profiles | 执行命令、写 State、写代码 |
| test-case-impl-agent | 写测试/夹具；通过 runner 跑红测 | 自报 PASS、绕过 runner、写 State |
| test-case-execution-agent | 通过 runner 跑 green/final；读 summary | 直接写证据/代码/State；修改测试 |
| runner | 执行批准 profile，写结果快照 | 修改测试/产品；执行未批准命令 |
| reducer | 校验并判定 | 修改测试、补用例、猜测缺失结果 |
| state-evidence | 生成 State 证据区 | 写其他 State 内容、修改业务文档 |
| state-agent | 维护非证据区、审批与 finalize 校验 | 改写证据区、从报告推断测试结果 |
| 人工（Gate 5） | 批准 manifest/用例 | —— |

### 6.3 测试 manifest

#### 6.3.1 位置与批准

- 建议与测试用例文档同目录：`docs/modules/<module>/features/<feature>/changes/<NNNN-slug>.test-manifest.json`，架构变更为 `docs/architecture/changes/<NNNN-slug>.test-manifest.json`。
- `test-cases.md` 头部记录 manifest 路径（不写 manifest 哈希，避免与 manifest 中的测试用例文档哈希形成循环引用）；Gate 5 同时批准两者，审批记录（State）保存 `manifest_sha256`。manifest 的 `source.test_cases_sha256` 在批准时固定。
- 哈希计算不由 LLM 完成：`test-case-design-agent` 写 manifest 时将 `source.test_cases_sha256` 留空/`null`；Skill 在 Gate 5 前运行确定性的 `manifest freeze/lint` 工具，计算测试用例文档哈希、写入 `source.test_cases_sha256`、校验 manifest 并输出规范 `manifest_sha256` 供人工批准。修改测试用例或 manifest 后必须重新 freeze；旧批准失效。
- manifest 在批准后只读；任何实质变化（用例、命令、cwd、selector、期望、profile）都使 Gate 5 批准失效。
- manifest 的规范哈希只覆盖契约主体（`source`、`cases`、`checks`、`run_profiles`、`fingerprints`），不覆盖后加的审批元数据，避免自引用。
- 若选择集中存放于 `.claude/workflow/manifests/`，需在实施前确认；默认为与测试用例同目录，便于评审。
- 格式说明：manifest 是 Gate 5 审批的机器可读附件，不属于 `AGENTS.md` 第 6 节“文档/API 契约”的人类文档格式约束；采用 JSON 以便与运行结果/schema 同构。若评审要求只用 YAML，可在实施前改为 YAML，schema 与哈希逻辑不变。

#### 6.3.2 结构示例

以下为结构示意，命令与路径不可直接用于当前仓库；实施时必须使用仓库真实存在的命令。

```json
{
  "manifest_version": 1,
  "change_id": "ARCH-CHG-0006",
  "mode": "full",
  "source": {
    "test_cases_path": "docs/architecture/changes/0006-test-evidence-run-results.test-cases.md",
    "test_cases_sha256": "<sha256>",
    "plan_path": "docs/architecture/changes/0006-test-evidence-run-results.plan.md"
  },
  "cases": [
    {
      "case_id": "TC-F-1",
      "title": "示例：合法输入返回成功",
      "kind": "unit",
      "required": true,
      "owner_step": "S-1",
      "covers": ["FS-1", "AC-S1"],
      "test_file": "apps/example/src/foo.spec.ts",
      "selectors": ["apps/example/src/foo.spec.ts::returns success"],
      "expected": {
        "red": "fail",
        "green": "pass",
        "final": "pass"
      }
    }
  ],
  "checks": [
    {
      "check_id": "CHK-TYPECHECK",
      "kind": "typecheck",
      "required": true,
      "owner_step": "S-1",
      "covers": ["AC-S1"],
      "expected": {
        "red": "pass",
        "green": "pass",
        "final": "pass"
      }
    }
  ],
  "run_profiles": [
    {
      "profile_id": "red:S-1:unit",
      "phase": "red",
      "step_id": "S-1",
      "adapter": "vitest-json",
      "argv": ["pnpm", "vitest", "run", "--reporter=json", "--outputFile", "{{evidence_dir}}/red-S-1-unit.json"],
      "cwd": "apps/example",
      "required_ids": ["TC-F-1"],
      "artifact": "red-S-1-unit.json",
      "timeout_seconds": 600
    },
    {
      "profile_id": "red:S-1:typecheck",
      "phase": "red",
      "step_id": "S-1",
      "adapter": "exit-code",
      "argv": ["pnpm", "typecheck"],
      "cwd": "apps/example",
      "required_ids": ["CHK-TYPECHECK"],
      "artifact": "red-S-1-typecheck.log",
      "timeout_seconds": 600
    },
    {
      "profile_id": "green:S-1:unit",
      "phase": "green",
      "step_id": "S-1",
      "adapter": "vitest-json",
      "argv": ["pnpm", "vitest", "run", "--reporter=json", "--outputFile", "{{evidence_dir}}/green-S-1-unit.json"],
      "cwd": "apps/example",
      "required_ids": ["TC-F-1"],
      "artifact": "green-S-1-unit.json",
      "timeout_seconds": 600
    },
    {
      "profile_id": "green:S-1:typecheck",
      "phase": "green",
      "step_id": "S-1",
      "adapter": "exit-code",
      "argv": ["pnpm", "typecheck"],
      "cwd": "apps/example",
      "required_ids": ["CHK-TYPECHECK"],
      "artifact": "green-S-1-typecheck.log",
      "timeout_seconds": 600
    }
  ],
  "fingerprints": {
    "algorithm": "sha256",
    "include": ["apps/example/src/foo.spec.ts"]
  }
}
```

#### 6.3.3 Manifest 规则

- `case_id`/`check_id` 全变更唯一；`covers` 至少映射一个 `AC-*`、`FR-*` 或 `FS-*`（Full；Lite 映射验收项/缺陷复现项）。
- `kind` 是开放分类（unit / component / browser / e2e / api / contract / build / typecheck / lint / docs / performance / security / accessibility / visual / manual / other 等），用于评审与适配，不驱动 runner 分支；未知 kind 只有在 Gate 5 批准并绑定已注册 adapter 时才接受。
- `adapter` 必须引用已注册的 `adapter_id`（见 §6.6.1）；未注册 adapter 在 Gate 5 lint 直接拒绝，不等到运行时。
- 每个 `required` 用例至少出现在一个 run profile 的 `required_ids` 中；profile 中不得引用不存在的 ID。
- `owner_step` 必须存在；测试文件必须落在 Gate 5 批准的测试根内。
- 一个 run profile 只对应一个命令与一个 adapter；同一步骤的单元测试、typecheck、build 等拆成多个 profile。步骤 green 要求该步骤全部 profile 通过。
- `argv` 是数组，不使用 shell 字符串；`cwd` 必须是仓库内已存在目录；命令必须是仓库已有工具，不新增依赖。
- 测试报告路径使用 `{{evidence_dir}}` 占位符，由 runner 替换为证据目录绝对路径；`artifact` 为证据目录内相对路径。测试命令不得把报告写入业务目录或测试根，避免污染仓库。
- 可选 `artifact_patterns` 用于收集报告之外的截图、trace、video、性能 metrics 等附加产物；runner 按模式收集、逐个哈希并写入结果 `artifacts[]`，不把二进制内容塞进 `run-result.json`。
- 可选 `preconditions` 声明浏览器/服务/数据库/环境变量等前置条件；runner 只校验并在不满足时返回 `BLOCKED`，不负责启动/停止服务。需要编排环境时使用已批准的 setup 脚本或外部环境，不把任意命令塞进 profile。
- manifest 不保存密钥/令牌；需要环境变量时只声明变量名和来源，不在 manifest 或证据目录中记录秘密值。
- `expected.red` 允许 `fail / pass / not_applicable`；新行为用例通常为 `fail`，回归/构建基线通常为 `pass`。无法用测试表达的步骤使用 `check` 与替代基线，不得称为 TDD 红测。
- `selectors` 用于把框架原始测试名映射到 TC ID；不要求测试框架插件或注解。参数化用例可列多个 selector，全部通过才算该 case 通过。
- `fingerprints.include` 必须覆盖所有 selector 引用的测试文件与夹具；red 记录，green/final 比对；遗漏文件视为证据不完整。
- `manual` 类型不得出现在 run profile 的 `required_ids` 中；它不会产生自动化 PASS。
- manifest lint 在 Gate 5 前由 Skill 执行：ID 唯一、引用完整、`source.test_cases_sha256` 与测试用例文档一致、cwd 存在且测试根父目录存在（测试根/测试文件允许在红测阶段创建）、profile 覆盖全部 required、所有 profile 的 required_ids 属于该 profile 的 adapter 能产生的 case/check、无未知字段、无重复 selector。lint 不替代人工语义评审。

### 6.4 Runner wrapper

Runner 是唯一测试执行入口：

- 输入：`--profile <profile_id>`、`--manifest <path>`、`--approved-manifest-sha256 <hash>`、`--evidence-dir <path>`、可选 `--change-id`。批准哈希由 Skill 从 State 审批记录读取后传入；runner 不接受无批准记录或临时生成的哈希，测试代理不得自行生成/修改批准哈希。
- 启动校验：
  - manifest 规范哈希必须等于 Gate 5 记录的批准哈希；
  - profile 存在，phase 与调用阶段匹配（red/green/final）；
  - `argv[0]` 可解析，`cwd` 存在且在仓库内；
  - 输出 artifact 路径在证据目录内；
  - 不覆盖已有 run；每次运行生成新 `run_id`；
  - 获取变更/步骤级锁，检测到并发运行则 `BLOCKED`。
- 执行：
  - 先写 `<run_id>.result.json` 的 `status: running` 占位并落盘；
  - 使用 argv 直接启动子进程，不经过 shell；
  - 记录 `started_at`、命令、cwd、runner 版本/哈希、profile、manifest 哈希；
  - 记录测试文件运行前哈希；
  - 原始报告与 stdout/stderr 分开保存：`artifact` 为 adapter 使用的报告；stdout/stderr 另存为 `<artifact>.stdout.log`，均做哈希；记录退出码与超时；
  - 运行后再次计算测试文件哈希，测试文件变动则本次运行标记无效；
  - 调用 adapter 解析原始报告，生成 cases/checks；
  - 原子替换为最终 `<run_id>.result.json`（`complete/aborted/runner_error`）。
- 不执行未在 manifest 中批准的任意命令；不修改测试或产品文件；不安装依赖；不自动修复。
- `final` profile 必须在所有步骤 green 之后运行；runner 不判断业务阶段，但 reducer 会按 manifest/profile 校验阶段与顺序。
- 执行代理通过 runner 运行测试；runner 写证据目录不视为执行代理修改仓库文件，但执行代理仍不得直接 Write/Edit 任何文件。执行代理交接摘要中的 `files_written`/`files_modified` 仍必须为空；证据由 runner 写入。
- 超时/中断时尽量写入 `status: aborted` 的结果；若进程无法写，残留的 `running` 结果文件会被 reducer 判为 `INCOMPLETE/BLOCKED`，不得回退到更早通过结果。

### 6.5 运行结果快照

#### 6.5.1 结构

每次运行一份 `<run_id>.result.json`，包含：

- 运行身份：`result_version`、`run_id`、`change_id`、`profile_id`、`phase`、`step_id`；
- 契约绑定：`manifest_sha256`、`approved_manifest_sha256`；
- 环境：`argv`、`cwd`、`started_at`、`finished_at`、`runner` 版本/哈希；
- 执行结果：`status`（`running / complete / aborted / runner_error`）、`exit_code`、`adapter`、`adapter_status`（`complete / partial / error`）；
- 逐项结果：`cases[]`、`checks[]`；
- 完整性：`test_file_hashes`、`artifacts[]`（路径 + SHA-256）。

状态枚举：`case.status = passed | failed | skipped | blocked | unverified`；`check.status` 同；`blocked/unverified` 不得被 required 计为通过。

#### 6.5.2 示例

以下示例保留 `{{evidence_dir}}` 占位符以便阅读；实际结果记录 runner 替换后的 argv 与绝对路径。

```json
{
  "result_version": 1,
  "run_id": "018f4a7e-7d5d-7f5f-9a2a-000000000000",
  "change_id": "ARCH-CHG-0006",
  "profile_id": "green:S-1:unit",
  "phase": "green",
  "step_id": "S-1",
  "status": "complete",
  "started_at": "2026-12-13T10:00:00Z",
  "finished_at": "2026-12-13T10:00:12Z",
  "manifest_sha256": "<sha256>",
  "approved_manifest_sha256": "<sha256>",
  "argv": ["pnpm", "vitest", "run", "--reporter=json", "--outputFile", "{{evidence_dir}}/green-S-1-unit.json"],
  "cwd": "apps/example",
  "exit_code": 0,
  "adapter": "vitest-json",
  "adapter_status": "complete",
  "cases": [
    {
      "case_id": "TC-F-1",
      "raw_selector": "apps/example/src/foo.spec.ts::returns success",
      "status": "passed",
      "duration_ms": 12,
      "artifact": "green-S-1-unit.json",
      "failure_digest": null
    }
  ],
  "checks": [],
  "test_file_hashes": {
    "apps/example/src/foo.spec.ts": "<sha256>"
  },
  "artifacts": [
    {
      "path": "green-S-1-unit.json",
      "sha256": "<sha256>"
    },
    {
      "path": "green-S-1-unit.json.stdout.log",
      "sha256": "<sha256>"
    }
  ],
  "runner": {
    "version": "1",
    "sha256": "<tool-sha256>"
  }
}
```

#### 6.5.3 存储、最终性与保留

- 每次运行一个文件，放在 `.claude/workflow/evidence/<change_id>/`；不维护事件流或索引。
- runner 启动时写 `status: running`；结束时原子替换为最终结果。reducer 以同一 profile 中 `started_at` 最新的结果文件为权威；最新文件为 `running/aborted/runner_error` 或无结果 → `INCOMPLETE/BLOCKED`，不得回退到更早的通过结果。
- 同一 profile 允许显式重跑；每次重跑生成新 `run_id` 与新文件，不覆盖历史。final 结果必须晚于所有 green 结果。
- reducer 对最终结果文件计算规范 `result_sha256`，写入 summary；State 证据区引用 summary 哈希。结果文件被修改后，重新计算的 summary 与 State 不一致，finalize 拒绝。
- 不提供事件哈希链；结果文件/artifact 哈希只能发现普通不一致，不能抵抗同一用户/Agent 的恶意重建。
- 保留策略：变更进行中保留全部运行结果与 artifact；finalize 后至少保留 manifest、summary、最终结果、最终报告与 State 哈希；清理/归档策略在实施时确认，不得删除最终证据。
- artifact 可能含敏感输出；限制目录权限，评审/分享前脱敏；结果文件只存摘要与哈希。

### 6.6 Adapter

Adapter 是纯函数：原始报告 + manifest → cases/checks。不得调用 LLM，不得补造缺失结果。

| 测试类型 | 建议 adapter | 原始来源 | 适用说明 |
| --- | --- | --- | --- |
| Python 单元/集成 | `junit-xml` | pytest `--junitxml` | 当前 `fast-api/` 无可构建工程时不可用，记 `BLOCKED`。 |
| .NET 单元/集成 | `trx` | `dotnet test --logger trx` | 当前无可构建工程时不可用。 |
| Vue/TS 单元/组件 | `vitest-json` | Vitest JSON reporter | 当前应用未配置应用单元测试；不得为通过检查而新增框架。 |
| 浏览器 | `playwright-json` / `junit-xml` | Playwright JSON/JUnit reporter | 当前未配置浏览器测试；启用前需单独批准依赖/环境。 |
| 构建/typecheck/lint | `exit-code` | 进程退出码 + 日志 artifact | 当前前端可用；作为 `check`，不得称为 TDD 用例。 |
| API/契约 | `junit-xml` 或 `http-check` | pytest/脚本 | 依赖服务可启动；无工程时 `BLOCKED`。 |
| 文档/静态检查 | `exit-code` | 脚本退出码 | 可检查链接、模板、受保护文件哈希。 |
| 手工 | 无 adapter | 人工证据（截图/签字/复核记录） | 本期不产生自动 PASS；未形成可核验证据前阻止 finalize。 |

除 P1 的 `junit-xml` 与 `exit-code` 外，上表其余 adapter 均为扩展目标，尚未实现；当前仓库没有对应测试基础设施时记 `BLOCKED`，不得声称已支持。

Adapter 规则：

- 未在 manifest 中声明的 raw selector/测试名 → `unknown`，导致该 profile 无效；防止悄悄新增测试或跑错范围。
- required 用例 `skipped`/`pending`/`xfail` → 不通过；可选用例可跳过但会在 summary 中披露。
- 测试框架内部自动重试会隐藏 flakiness；adapter 只能看到最终状态。需要在 profile 中关闭框架重试，或明确披露；本设计不把框架重试当作证据。
- 原始报告必须与 run 绑定；artifact 哈希写入结果文件；reducer 校验 artifact 存在与哈希。

#### 6.6.1 多测试类型扩展契约

本设计按「运行命令 + 结果格式 + 裁决粒度」抽象，不按编程语言或测试框架写死 runner。新增一种测试类型时，原则上只新增 adapter 与 manifest profile，不修改 runner、reducer、State 协议。

**统一裁决粒度**

| 结果形态 | 适用测试 | 建模方式 |
| --- | --- | --- |
| 逐用例（case-based） | 单元、组件、E2E、API/契约、参数化/数据驱动测试 | 每个 TC 绑定测试文件与 selector；`cases[]` 逐项通过/失败；required 必须 pass。 |
| 聚合检查（check-based） | typecheck、build、lint、SAST、文档检查、性能阈值、可访问性、视觉基线 | 一个命令产生一个或多个 `checks[]`；阈值/规则写入 manifest；不得伪装成逐用例。 |
| 人工（manual） | 探索性测试、可用性、人工验收 | 无 adapter，不产生自动 PASS；人工证据与审批记录分离，未验证前阻止 finalize。 |

**Adapter 注册契约**

- 每个 adapter 注册 `adapter_id`、`adapter_version`、`input_format`、`produces`（`cases` / `checks` / `both`）、`selector_scheme`、`artifact_patterns` 与支持的能力声明；manifest 的 `adapter` 只能引用已注册 ID。
- adapter 必须是确定性纯函数：只读原始 artifact、manifest 与 profile，不调用 LLM、不访问网络、不猜测缺失结果；无法映射的项标为 `unknown`，使该 profile 无效。
- 一个 profile 只对应一个命令与一个主 adapter；同一命令可同时产出 cases 与 checks，但不得用聚合 check 冒充逐用例通过，也不得根据 stdout 自由编造 cases。
- 报告非结构化时（例如仅退出码），只能生成 `check`；逐用例测试必须有可解析的结构化报告与 selector 映射。
- 重试与 flaky：adapter 必须记录 `retries`；required 用例只有在「无重试最终通过」或「manifest 明确允许重试」时才可 PASS，否则按 failed 处理并在 summary 披露。本期不引入静默重试。
- 多 artifact：报告之外的截图、trace、video、性能 metrics、diff 图等通过 `artifact_patterns` 收集，逐个哈希并登记在结果 `artifacts[]`；默认优先保存失败/必要 artifact，避免体积失控。
- 前置条件：浏览器、服务、数据库、网络等由 manifest 的 `preconditions` 声明，或由已批准的 setup 脚本/外部环境提供；runner 不启动/停止服务，不满足前置条件时返回 `BLOCKED`。该边界是当前设计的限制，不是测试能力本身。
- 手工证据：截图、签字、复核记录只能作为人工审批附件；工具不得把「存在截图」自动判定为 PASS。

**典型扩展映射（不表示当前仓库已具备）**

| 测试类别 | adapter 候选 | 结果形态 |
| --- | --- | --- |
| 单元/组件 | pytest JUnit、TRX、Vitest JSON、Jest JSON、Go test JSON | cases |
| 浏览器/E2E | Playwright JSON、Cypress JSON、Selenium JUnit | cases + 截图/trace artifacts |
| API/契约 | Schemathesis/Dredd/Newman JSON、pytest | cases 或 checks |
| 性能/负载 | k6 JSON summary、JMeter JTL、Locust CSV | checks（阈值）或 cases（场景） |
| 安全 | Semgrep/SARIF、Trivy JSON、OWASP ZAP JSON | checks/cases |
| 可访问性 | axe JSON、Lighthouse JSON | checks |
| 视觉回归 | 截图 diff 报告 | cases/checks + image artifacts |
| 构建/静态检查 | exit-code、lint/typecheck 日志 | checks |
| 手工 | 无 adapter | 人工证据，不自动 PASS |

**实施边界**

- P1 只实现 `junit-xml` 与 `exit-code`：前者可覆盖 pytest、Java/JUnit 以及能输出 JUnit XML 的框架，后者覆盖任意命令的构建/检查；本身不绑定单一语言。.NET 原生 TRX 等其他格式由 P4 专用 adapter 接入。
- Vitest/Playwright/TRX、性能/安全/契约等 adapter 在 P4 或后续按真实基础设施逐个接入；未注册 adapter 在 Gate 5 lint 阶段直接拒绝。
- 测试环境编排、flaky 重试策略、人工证据工作流属于扩展点；不满足时保持 `BLOCKED/UNVERIFIED`，不得降级为 PASS。

### 6.7 Reducer/Validator

Reducer 只读 manifest、运行结果文件、artifact 与指纹，输出 `evidence-summary.json`。它不修改测试、不补用例、不猜测缺失结果。

#### 6.7.1 校验顺序

1. **Schema**：manifest 与结果文件 schema 版本受支持；结果字段完整。
2. **批准**：manifest 规范哈希等于 Gate 5 记录的批准哈希；profile 属于该 manifest；`source.test_cases_sha256` 与当前测试用例文档一致，不一致视为 Gate 5 失效 → `BLOCKED`。
3. **命令与环境**：结果中的 `argv`/`cwd` 与 manifest profile 完全一致；cwd 存在；artifact 在证据目录内。
4. **运行完整性**：结果 `status == complete`；`adapter_status == complete`；无 `aborted/runner_error`；退出码与 adapter 状态不矛盾。
5. **用例集合**：实际 case/check 集合与 profile 的 `required_ids` 完全匹配；无缺失、无重复、无未知；required 用例不得 `skipped/unverified`。
6. **期望状态**：red 阶段按 `expected.red` 校验（新行为用例预期 fail、回归/检查预期 pass）；green/final 的 required 必须 pass。
7. **指纹**：测试文件运行前/后哈希一致；green 与 red checkpoint 一致；final 与最近 green manifest 一致；不一致 → `test_integrity: modified`。
8. **artifact**：原始报告存在，哈希匹配；无 artifact → `BLOCKED`。
9. **最终性**：同一 profile 以 `started_at` 最新的结果文件为权威；最新结果为 `running/aborted/runner_error` 或无结果 → `INCOMPLETE/BLOCKED`，不得回退到更早的通过结果；final profile 的运行必须晚于所有 green，且最近 green 指纹仍匹配。
10. **覆盖**：required case/check 覆盖 manifest 中全部必需的 AC/FR/FS；缺少映射 → `BLOCKED`（Full 可按 FS 汇总）。
11. **范围/手工项**：manifest 中存在 required manual、未验证项或未知项 → 不 PASS。

#### 6.7.2 Verdict

| Verdict | 含义 | 后续 |
| --- | --- | --- |
| `RED_OK` | 本步骤全部 red profile 符合预期，指纹已记录 | 允许 `record-implementation(red)`，步骤继续 `in_progress` |
| `RED_INVALID` | 新用例意外通过、回归失败、缺失/未知用例或命令不符 | 回测试设计/实现代理；不得开始产品实现 |
| `GREEN_OK` | 本步骤全部 green profile 的 required 通过、回归通过、指纹与 red 一致、范围干净 | 允许 `record-implementation(complete)`，步骤 `done` |
| `FINAL_PASS` | 全部步骤 green、全部 final profile 的 required 通过、无 UNVERIFIED/BLOCKED、指纹一致、覆盖完整、final 最新 | 允许 `record-test` PASS，进入 closure |
| `FAIL` | 已执行但有用例失败、证据无效、范围/指纹/文档不一致 | 回对应代理；`record-test` FAIL |
| `BLOCKED` | 缺 manifest/审批/工程/命令/artifact/adapter，或无法判定 | 保持 verification；不得 PASS |
| `INCOMPLETE` | 任一必需 profile 最新结果为 running/aborted/runner_error 或无结果 | 不产生步骤完成；重跑该 profile |

`RED_OK`/`GREEN_OK` 是步骤级汇总：该步骤的全部 red/green profile 都必须符合期望；任一必需 profile 为 `INCOMPLETE/FAIL/BLOCKED`，该步骤不得记录 red/complete。`FINAL_PASS` 是变更级汇总，必须覆盖全部 final profile。

#### 6.7.3 部分进度

- reducer 可从已完成/进行中的结果生成 `progress`：已观测 case 数、通过/失败/跳过数、缺失数、当前步骤。
- 去掉事件总线后，**不提供单次运行内的实时 5/100**；运行结束后可准确汇总该次运行的用例结果，跨步骤/跨运行进度也可准确汇总。
- 若最新结果仍为 `running`，进度可能停留在上一次完成结果；summary 必须标注 `latest_attempt_complete: false`，State 不得据此完成步骤。
- `progress` 永远不是 PASS；`test-cases.state.md` 只在 `record-test` 最终裁决时更新。
- 若未来需要单用例实时进度，需引入流式 adapter/事件总线（另行批准），不能用 Agent 解析 stdout 伪造结果。

### 6.8 State 集成

#### 6.8.1 受保护证据区

`plan.state.md` 与 `test-cases.state.md` 使用不同的证据区：计划 State 承载步骤/用例进度；测试用例 State 只在最终裁决时写入。

`plan.state.md`（每个步骤的 red/green 运行后可更新）：

```markdown
<!-- BEGIN TEST-EVIDENCE (generated; do not edit) -->
- change_id: ARCH-CHG-0006
- evidence_summary_sha256: <sha256>
- latest_run: <run_id>
- latest_run_complete: false
- plan_steps:
  - S-1: in_progress | red_ok | green_ok | blocked
- progress:
  - required: 100
  - observed: 5
  - passed: 5
  - verdict: pending
<!-- END TEST-EVIDENCE -->
```

`test-cases.state.md`（只在 `record-test` 最终裁决时生成/更新）：

```markdown
<!-- BEGIN TEST-EVIDENCE (generated; do not edit) -->
- change_id: ARCH-CHG-0006
- evidence_summary_sha256: <sha256>
- latest_final_run: <run_id>
- final_verdict: PASS | FAIL | BLOCKED
- required: 100
- passed: 100
- unverified: 0
- blocked: 0
<!-- END TEST-EVIDENCE -->
```

- 证据区由 `state-evidence` 工具根据 summary 渲染；state-agent 只能原样保留，不得编辑。
- 证据区带 `evidence_summary_sha256`；finalize 重新计算 summary 并校验区块内容/哈希。
- 证据区是视图；`evidence-summary.json` 是测试事实来源。State 不复制完整日志。
- **写入顺序与互斥**：Skill 先调用 `state-evidence` 原子替换证据区，再调用 state-agent 更新非证据区；同一变更串行执行，不并发写同一 State。`state-evidence` 不得写证据区以外内容，state-agent 不得写证据区。测试用例 State 在最终裁决前保持 Gate 5 批准后的状态，不因部分进度提前写入或完成。
- 计划 State 的「实施进度」步骤状态必须与证据区 `plan_steps` 一致（`red_ok → in_progress`、`green_ok → done`、`blocked → blocked`）；state-agent 不得自行将测试驱动步骤置 `done`，finalize 校验不一致则拒绝。
- 若需要在 test-cases State 中显示部分进度，只能增加只读进度视图，不得改变状态或完成判定；本期默认不写入，保持最终裁决的原子性。

#### 6.8.2 状态推进

- `record-implementation(red)`：
  - 输入步骤级 summary `verdict == RED_OK`（该步骤全部 red profile 已汇总）、phase=red、run_id、manifest 哈希、测试文件哈希；
  - 步骤保持 `in_progress`；缺失/不一致 → 拒绝并保持阻塞。
- `record-implementation(complete)`：
  - 输入步骤级 summary `verdict == GREEN_OK`（该步骤全部 green profile 已汇总）、phase=green、指纹与 red 一致；
  - 步骤置 `done`；否则拒绝。
- `record-test`：
  - 只接受变更级 final summary（全部 final profile 已汇总）；PASS 才进入 `closure`；FAIL/BLOCKED 按现有规则回退；
  - test-cases State 仍只在最终裁决时更新，不因部分进度提前完成。
- `finalize`：
  - 校验六个 Full / 两个 Lite State、文档/审批、每步 red/complete、final PASS、证据区哈希、变更记录 §10/§11；
  - 证据区缺失、哈希不符或 summary 不是 FINAL_PASS → 拒绝 finalize。
- 上游 State 保持 `in_progress`；不递归置 done；`_index.state.md` 由规则重算，不向下游传播“完成”。

#### 6.8.3 state-agent 的职责变化

- 不再根据测试报告自由推断“通过/失败”；
- 只消费 reducer 的 summary 与哈希；不接受自由文本测试结论；
- 证据区只读；其他 State 内容与审批记录仍按现有契约维护；
- 如果 summary 缺失、过期或哈希不匹配，返回 `needs_input/blocked`，不得“凭经验”补写。
- 可选 P3：把 State 中所有测试相关状态改为完全由渲染器生成，state-agent 不再写这些字段；本期先实现证据区与校验，降低一次性改造风险。

### 6.9 红测、绿测、最终验证语义

| 阶段 | 允许的 profile | 期望 | 状态推进 |
| --- | --- | --- | --- |
| red | 该步骤全部 `red:<step>:*` | 新行为用例 fail；回归/检查符合 manifest；指纹记录 | 步骤 `in_progress`，仅 checkpoint |
| green | 该步骤全部 `green:<step>:*` | required 全 pass；回归通过；指纹与 red 一致 | 步骤 `done` |
| final | 全部 `final:*` profile | 全量 required pass；最近 green 指纹一致；无未验证/阻塞；final 最新 | test-cases PASS → closure |

- 一个步骤只能使用其 `owner_step` 对应的 profile；同一步骤的 unit/typecheck/build 等 profile 全部通过才算该阶段通过。跨步骤回归可列入该步骤 profile 的 `required_ids`。
- red 不是“测试失败所以流程失败”；red 是预期失败。reducer 用 `RED_OK` 区分“按预期失败”和“测试写错/命令错”。
- 编译失败、测试收集失败、adapter 无法解析：默认 `RED_INVALID/BLOCKED`，不得作为 TDD 红测通过。无测试基础设施时使用 manifest 中声明的 `check` 替代基线（typecheck/build/curl/TC-D），并明确它不是 TDD 红测。
- 最终验证必须重新执行，不得复用 green 结果；final summary 必须来自全部 final profile 的最新完整结果。
- 测试文件在 red 后发生变化：green 指纹不匹配，阻止通过并回测试实现代理重新红测。
- 同一 profile 多次运行：最新 attempt 为权威；最新 attempt 为 running/aborted 或无结果则 `INCOMPLETE/BLOCKED`，不允许挑选历史通过结果。

### 6.10 测试类型与当前仓库适用性

| 类型 | 当前仓库状态 | 本设计下的处理 |
| --- | --- | --- |
| Vue/TS 单元测试 | 应用未配置单元测试框架，只有 typecheck/build | 有框架后接 `vitest-json`；当前用 `check` 记录 typecheck/build，不冒充单元测试。 |
| 浏览器测试 | 未配置 Playwright/浏览器环境 | 设计 adapter，但启用需单独批准依赖/环境；当前记 `BLOCKED`。 |
| Python 单元/集成 | `fast-api/` 无可构建工程/测试 | 设计上可接 `junit-xml`，但当前无法执行；步骤 `BLOCKED`，不得新建工程为测试让路。 |
| .NET 单元/集成 | `aspnet-core/` 无可构建工程 | 设计上可接 `trx` adapter（P4），当前无法执行；步骤 `BLOCKED`。 |
| 构建/typecheck/lint | 前端可执行 | 作为 `check` profile，支持 red/green/final 期望。 |
| API/契约 | 无运行服务 | 依赖服务可启动后接入；当前 `BLOCKED`。 |
| 性能/负载 | 无压测工具、基线或环境 | 作为 `check` 阈值或场景 `case` 的扩展点；当前 `BLOCKED`，不纳入 P1。 |
| 安全扫描 | 无 SAST/依赖扫描工具与基线 | 作为 `check`/`case` 扩展点；当前 `BLOCKED`，不纳入 P1。 |
| 可访问性/视觉回归 | 无 axe/Lighthouse/截图基线 | 作为 `check`/`case` 扩展点；需要浏览器与基线 artifact，当前 `BLOCKED`。 |
| 文档/静态检查 | 可执行 | 作为 `check`，覆盖链接/模板/受保护文件。 |
| 手工测试 | 无自动证据 | 本期不产生 PASS；未验证项阻止 finalize。 |

### 6.11 保证等级与信任边界

| 等级 | 能力 | 本设计 |
| --- | --- | --- |
| L0 当前 | Agent 报告 + LLM 写 State | 否 |
| L1 结构化 JSON | Schema 校验字段/格式，防格式幻觉 | 仅作为过渡，不足以证明事实 |
| L2 本地运行结果 | runner 产生结果、reducer 机械裁决、State 证据区确定性生成 | **本期目标** |
| L3 CI/隔离执行 | 独立 runner、不可变 artifact、受保护审批哈希、签名/审计 | 后续独立变更 |

L2 能保证：

- 测试 verdict 可机械复核，且可追溯到 run、profile、manifest、原始报告、退出码与指纹；
- Agent 不能仅凭自报文本让步骤完成；State 证据区与 summary 不一致时 finalize 拒绝；
- 运行结束后的部分进度与最终 PASS 分离；最新 attempt 不被历史通过结果覆盖；
- State 测试证据区的生成是幂等、确定性的。

L2 不能保证：

- 测试是否真正覆盖业务语义、断言是否有意义、测试是否会漏 bug；
- 同一 OS 用户/拥有 Bash/Write 的 Agent 恶意篡改结果、artifact、reducer 或 manifest 后仍不可发现；
- 手工测试的真实性；
- 单次运行内的实时逐用例进度与事件顺序；
- 测试环境与生产环境的一致性；
- 密钥/敏感信息绝对不进入 artifact（只能通过最小采集与评审降低风险）。

去掉事件总线不改变“runner 事实 + reducer 裁决”的核心保证；它只减少了实时流式与事件顺序能力。**平台级保证需要 L3：由 CI/独立执行环境运行测试，产物写入不可变存储，审批哈希由受保护系统保管，Agent 无写证据权限。** 该部分不在本次范围。

### 6.12 替代方案

| 方案 | 结论 |
| --- | --- |
| 维持现状（Agent 报告 + state-agent） | 无法解决事实来源与确定性；不满足目标。 |
| 只要求 Agent 输出 JSON | 防格式错误，不防事实编造；可作为 L1 过渡，不是最终方案。 |
| 本地事件总线/JSONL 事件流 | 初稿方案；适合实时流式/多消费者，但当前串行工作流不需要，已去掉。若未来需要实时进度/顺序证明，可另立变更。 |
| RabbitMQ/Kafka | 当前无服务、无 CI、单机串行，过重；引入部署/运维/依赖。 |
| SQLite 结果库 | 事务/并发更好，但可读性、评审与合并成本更高；当前串行文件快照足够。可在未来并发场景再评估。 |
| 立即上 CI | 仓库未初始化 Git、无 CI、无完整工程；属于 L3，另立变更。 |
| 每个用例实时写 State | 放大写入/幻觉/部分状态问题；应写证据/计划视图，最终裁决单独写。 |

### 6.13 实施阶段建议

| 阶段 | 范围 | 交付 | 是否本期建议 |
| --- | --- | --- | --- |
| P1 | manifest schema、runner、JUnit/exit-code adapter、运行结果快照、reducer/summary 自测；只读，不改 State | 结果链可在样本/现有 typecheck 上运行 | 是 |
| P2 | State 证据区、state-agent/Skill 接线、finalize 校验；三个测试代理改为只读 summary | 本地可机械复核的测试闭环 | 是 |
| P3 | 可选：State 测试相关字段完全由渲染器生成，state-agent 不再写 | 更强确定性 | 评审决定 |
| P4 | Vitest/Playwright/TRX/契约/性能/安全等 adapter 与真实测试基础设施；CI/隔离执行 | 多类型测试覆盖与平台级保证 | 否，另立变更 |

P1/P2 不改变业务代码、不新增测试框架；现有 `.NET`/Python 不可构建时仍如实 `BLOCKED`。P2 完成后，仍需新会话加载 Agent/Skill 才能验证实际发现与端到端行为。

### 6.14 需要评审的决策

| # | 决策 | 建议 |
| --- | --- | --- |
| 1 | 是否去掉事件总线，改为每次运行一份结果快照 | 是；当前串行工作流不需要总线。 |
| 2 | 是否接受去掉单次运行内实时逐用例进度 | 是；只保留运行结束后/步骤级进度；未来需要时另立流式变更。 |
| 3 | manifest 是否与测试用例同目录、Gate 5 一并批准 | 是；便于人工评审与哈希绑定。 |
| 4 | State 证据区是否由确定性工具生成、state-agent 只读 | 是；否则无法解决“报告 → State”幻觉。 |
| 5 | 本期是否只到 P2，P3 是否追加 | 先 P1/P2；P3 视对 State 其余部分的确定性要求再定。 |
| 6 | 是否接受本地可信域，不宣称防篡改 | 接受；CI/隔离执行另立变更。 |
| 7 | 手工测试是否继续阻止 finalize | 是；不伪造手工 PASS。 |
| 8 | 工具/运行态目录放 `.claude/workflow/` 下是否可接受 | 建议接受；不新增顶层目录，不修改 `.claude/settings.json`。 |
| 9 | 多测试类型是否采用 adapter 注册契约 + cases/checks 分类 | 是；新增测试类型只加 adapter/manifest profile；P1 先交付 JUnit/exit-code 两个通用 adapter，未注册 adapter 在 Gate 5 拒绝。 |

## 7. 约束与兼容性要求

- 保留 Full 五道门禁、Lite 唯一 HITL、六个/两个 State、三测试代理职责、按步骤 TDD 与测试文件 SHA-256。
- 不新增业务代码、测试框架、第三方依赖、CI/CD、容器或 `.claude/settings.json` 修改。
- 工具建议只使用 Python 3 标准库；如环境无 Python，实施前必须重新评估，不得擅自安装依赖。
- manifest/run-result 必须版本化；新增字段向后兼容，破坏性变更升级主版本并重新审批。
- Gate 5 仍由人工批准；工具不能替代人批准测试用例/manifest，不能自动开启编码。
- Manifest 实质变化使 Gate 5 批准失效；测试文件被未授权修改使 green/final 失败。
- State 是派生视图，`evidence-summary.json` 是测试证据事实来源；不得把 State 当作事实源，也不得递归改写上游文档。
- State 写入权：现有「仅 state-agent 写 State」细化为 state-agent 与受保护的 `state-evidence` 工具分区写入；工具只写证据区，state-agent 只写非证据区，其他代理不得写 State。实施时必须同步修订 `state-agent.md`、`state-file.md` 与 `workflow.md` 的契约。
- 不提供事件总线/实时逐用例进度；若未来引入，必须另立变更并定义流式 adapter、事件顺序与 State 更新规则。
- 不修改历史变更记录、已批准 ADR、`docs/excalidraw/*`、`testing-strategy.md`；本次不创建运行态 State/evidence 目录。
- 测试/工具代码本身也是代码变更：批准后必须按现有工作流编写测试用例、Plan 与红绿实现，不能以“工具”为由跳过测试。
- 任何无法执行的验证必须标注 `BLOCKED/UNVERIFIED`，不得默认通过。
- 本变更只对批准后的新变更生效；旧变更保持现有 State 与证据格式。

## 8. 实施任务

| ID | 任务 | 交付物 | 验收标准 | 依赖 |
| --- | --- | --- | --- | --- |
| T1 | 设计评审与 ADR 决策 | 本记录状态更新；必要时新增 ADR | 人工批准设计/信任边界/阶段范围 | 无 |
| T2 | manifest/run-result schema 与样本 | schema、fixtures、manifest freeze/lint | 合法/非法样本均有预期结果；ID/引用/路径/哈希校验通过 | T1 |
| T3 | runner wrapper 与基础 adapter | runner、`junit-xml`、`exit-code`、结果快照 | 只执行批准 profile；命令/cwd/超时/中断/原子替换行为符合设计 | T2 |
| T4 | reducer/validator | summary、verdict、progress、artifact 校验 | 覆盖/重复/未知/缺失/指纹/最终性负向用例全部覆盖 | T3 |
| T5 | State 证据区与 finalize 校验 | `state-evidence`、State 模板、finalize 校验 | 证据区不可被代理改写；哈希不匹配拒绝 finalize | T4 |
| T6 | 四代理/Skill/文档接线 | 更新测试设计/实现/执行/State 代理、两个 Skill、workflow/plan-contract/AGENTS | 新流程纸面走查通过；旧门禁/代理边界不变 | T5 |
| T7 | 扩展 adapter 与注册表 | Vitest/Playwright/TRX/契约/性能/安全等 adapter（按需） | 有真实测试基础设施时通过 fixtures/真实命令验证；未注册 adapter 被 Gate 5 拒绝 | T6 |
| T8 | CI/隔离执行 | 独立变更记录 | 不纳入本次 | T7 |

每个任务实施时仍需按仓库变更管理创建/使用对应变更记录与 Plan；本表只是设计级拆分，不是实施 Plan。

## 9. 验证方案

本节为批准时确定的验证要求；实际执行结果、偏差与限制见 §10。实施后已执行工具自测与静态检查：

- **文档/静态**：本记录使用强制模板；链接有效；无历史文件改写；无运行态 State/evidence 创建。
- **工具单元测试**：manifest freeze/lint、结果 schema、reducer 覆盖/重复/未知/缺失/指纹/finality/artifact 校验；使用 Python 标准库测试框架。
- **Fixture 集成测试**：JUnit XML、TRX、Vitest JSON、Playwright JSON、exit-code、聚合检查与多 artifact 样本；合法样本 PASS，非法/缺失/重复/未知 adapter 样本 BLOCKED/FAIL。
- **扩展性验证**：adapter 注册表拒绝未注册 ID；新增 adapter 不需要修改 runner/reducer；case-based 与 check-based 结果不能互相冒充；手工项与前置条件不满足时保持 BLOCKED/UNVERIFIED。
- **负向测试**：manifest 哈希不符、命令/cwd 不符、测试文件被改、artifact 哈希不符、运行中断、最新 attempt 未完成、历史通过结果不得回退、手工/未验证项不得 PASS。
- **状态一致性**：State 证据区与 summary 哈希一致；不一致时 finalize 拒绝；部分进度不导致 done；上游 State 保持 in_progress。
- **真实仓库验证**：前端应用使用现有 typecheck/build 作为 `check` profile；.NET/Python 无工程时如实 `BLOCKED`；不新增框架/依赖。
- **架构约束**：检查未修改 `apps/`、`aspnet-core/`、`fast-api/` 业务代码；未新增依赖、测试框架、CI 或 `.claude/settings.json`；五道门禁、State 阶段数、三测试代理职责边界保持不变。
- **Agent/Skill 契约**：静态检查 frontmatter、工具边界、Gate 5 输入输出、State 证据区只读约束与 finalize 校验。
- **限制披露**：不做 CI、不做防篡改测试；不把样本/工具自测称为业务功能测试；不提供实时逐用例进度；Agent/Skill 需新会话加载后再做发现冒烟。

## 10. 最终实施结果

### 10.1 实施结论

P1/P2 已按批准范围实施：测试 manifest/schema、唯一执行入口 runner、`junit-xml` 与 `exit-code` adapter、运行结果快照、确定性 reducer/`evidence-summary.json`、State 受保护证据区，以及 state-agent、三个测试代理、两个工作流 Skill、模板与当前有效文档的接线。工具自测 59 项全部通过；未创建运行态 State/evidence，未修改业务代码、依赖、CI、`.claude/settings.json` 或 Git 状态。

本变更自身未走仓库编码工作流（未创建变更级 `.plan.md`/`.test-cases.md`/manifest 与 State），因为其实施对象正是该工作流工具链；批准前已在设计文档中给出文件级实施范围与验证方案，实施按该范围执行。工具自身的自动化测试使用 Python 标准库 `unittest`，不新增测试框架。

### 10.2 交付文件

新增：

- `.claude/workflow/schemas/test-manifest.schema.json`、`test-run-result.schema.json`
- `.claude/workflow/tools/test-evidence/`：
  - `common.py`、`manifest.py`、`runner.py`、`reducer.py`、`state_evidence.py`
  - `adapters/__init__.py`、`adapters/junit_xml.py`、`adapters/exit_code.py`、`adapters/registry.json`
  - `tests/__init__.py`、`tests/support.py`、`tests/test_manifest.py`、`tests/test_adapters.py`、`tests/test_runner.py`、`tests/test_reducer.py`、`tests/test_state_evidence.py`
  - `README.md`

修改：

- 代理：`state-agent.md`、`test-case-design-agent.md`、`test-case-impl-agent.md`、`test-case-execution-agent.md`；`dotnet-agent.md`、`vue-agent.md`、`python-agent.md` 仅同步红测前置为 red summary，不改变工具边界。
- 阶段 Skill：`test-case-design`、`test-case-impl`、`test-case-execution`；编排 Skill：`coding-workflow-full`、`coding-workflow-lightweight`。
- 模板：`test-cases.md`、`state-file.md`、`plan.md`。
- 当前有效文档：`docs/development/workflow.md`、`docs/development/plan-contract.md`、`AGENTS.md`。
- 本变更记录。

### 10.3 实际验证

| 验证 | 命令/方法 | 结果 |
| --- | --- | --- |
| 工具自测 | `python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v` | `Ran 59 tests`，`OK` |
| Schema/注册表 JSON | `python3 -c "import json; ..."` | 3 个 JSON 均可解析 |
| 文档相对链接 | 对修改的 Agent/Skill/模板/文档检查 Markdown 相对链接 | 0 缺失 |
| Frontmatter | 检查修改的 Agent/Skill 文件首部 `---` 边界 | 全部成对 |
| 运行态目录 | 检查 `.claude/workflow/state/`、`.claude/workflow/evidence/` | 均不存在 |
| 配置/Git | 检查 `.claude/settings.json`、`git rev-parse` | settings 不存在；仓库仍非 Git 仓库 |
| 范围 | 文件清单审查 | 未修改 `apps/`、`aspnet-core/`、`fast-api/` 业务代码；未改 `docs/excalidraw/*`、`testing-strategy.md`、历史变更记录/ADR |

自测覆盖：manifest freeze/lint/hash、未知字段/路径/manual 规则、JUnit/exit-code adapter、runner 初始 `running` 快照/锁/超时/artifact/测试文件变化、reducer 的 RED_OK/RED_INVALID/GREEN_OK/FAIL/BLOCKED/INCOMPLETE/FINAL_PASS、required/unknown/duplicate ID、预期状态、artifact 哈希、red/green/final 指纹与时间顺序、未知 profile、reducer CLI 输出的 `summary_sha256` 与批准哈希拒绝、State 证据区渲染/写入/篡改检测。

### 10.4 与批准设计的差异及原因

1. **`preconditions` 未执行校验。** 设计 §6.3.3/§6.4 提到 runner 不满足前置条件时返回 `BLOCKED`；实际实现只做字符串校验并在 manifest/README 中披露，runner 不检查环境。原因：当前无服务编排/端口/环境探测的统一契约，贸然实现会引入平台相关逻辑。已在 README、workflow.md 与模板中声明为限制，由执行代理在环境不满足时返回 `BLOCKED`。
2. **无独立 `argv[0]` 预检。** 设计期望启动前校验可解析；实际由 `subprocess.run(..., shell=False)` 直接启动，找不到命令时写 `runner_error`，reducer 记为 `INCOMPLETE/BLOCKED`，不会误判通过。原因：避免依赖 shell `which` 或平台特定查找；结果仍安全失败。
3. **Adapter 范围保持 P1。** 仅实现 `junit-xml` 与 `exit-code`；Vitest/TRX/Playwright/性能/安全等未实现，未注册 adapter 在 lint 阶段拒绝。与设计 P1/P4 划分一致。
4. **未新增 ADR。** 本变更的信任边界（本地 L2、哈希不防恶意篡改、无事件总线/实时进度）已写入本记录 §6.11、§10.5 与工具 README；判定不构成需要独立 ADR 的新架构决策，避免为同一约束重复建档。
5. **`state-agent record-approval` 增加 manifest 哈希校验。** 超出最小接线：test-cases 批准时必须传入匹配的 `manifest_sha256`，否则 `needs_input`。原因：防止 Skill 忘记记录批准哈希导致 runner 无法校验。
6. **产品代理输入措辞调整。** `dotnet/vue/python-agent` 的 red 前置从“红测报告与测试指纹”改为“red summary 路径/SHA-256、`RED_OK`、`result_sha256`”，与新的 runner 事实模型一致；职责、工具和写入边界未变。
7. **工具 CLI 要求显式 `--evidence-dir`。** 设计示意为证据目录；实现不提供隐式默认，避免写错变更目录。变化仅为 CLI 显式性，不改变存储模型。

### 10.5 限制与遗留问题

- **保证等级为本地 L2**：result/artifact/summary/State 哈希只能发现普通不一致，无法抵抗同一 OS 用户或拥有写权限 Agent 的恶意重建；无 CI/隔离执行、无签名审计。
- **无实时逐用例进度与事件流**：只提供运行结束后的结果快照、步骤级 summary 与最终裁决；`test-cases.state.md` 不因部分进度提前完成。
- **Adapter 有限**：浏览器、性能、TRX、Vitest JSON、契约、安全等测试类型尚无 adapter；对应步骤需 `BLOCKED`，不得临时新增。
- **人工用例不产生自动 PASS**：人工/不可验证项不得进入 `required_ids`，在形成可核验自动化前阻止 finalize。
- **未执行真实仓库 profile**：本次只运行工具自测（临时 fixture），没有为真实变更创建 manifest，也未通过 runner 执行前端 `typecheck/build` 或任何业务测试；不声称端到端工作流已在真实变更中跑通。
- **未做新会话加载冒烟**：修改后的 Agent/Skill 需新会话才能被 Claude Code 重新发现；本次仅做静态 frontmatter/链接检查，不声称加载成功。建议实施后重启会话确认。
- **工具自测不等于业务测试**：59 项通过只证明工具契约行为，不证明 Nexus 业务模块质量。

### 10.6 不涉及范围复核

未新增业务代码、模块、API、数据库、迁移、前后端工程或运行态 State/evidence；未新增测试框架、依赖、CI/CD、容器或部署配置；未修改 `.claude/settings.json`；未初始化 Git；未修改 `docs/excalidraw/*`、`docs/development/testing-strategy.md`、ARCH-CHG-0001～0005 历史正文、已批准 ADR 或其他历史变更记录；五道门禁、六个 Full State、两个 Lite State、三测试代理职责与按步骤 TDD 顺序保持不变。

## 11. 文档更新记录

| 文档 | 更新内容 |
| --- | --- |
| [AGENTS.md](../../../AGENTS.md) | Gate 5 批准 manifest；runner 为唯一执行入口、reducer 裁决；提交验证以工具证据为准，缺少 adapter/profile 记 `BLOCKED`。 |
| [docs/development/workflow.md](../../development/workflow.md) | Full/Lite 图示与阶段说明接入 manifest、runner/reducer、summary/result 哈希与受保护证据区；Gate 5/唯一 HITL 批准 `manifest_sha256`；State 完成条件、收敛规则、失败恢复、已知限制与文件索引同步。 |
| [docs/development/plan-contract.md](../../development/plan-contract.md) | 测试实施契约为测试用例 + manifest；Plan 证据要求改为 summary/result 哈希；失败归属与指纹规则改为 reducer 语义。 |
| [.claude/workflow/templates/test-cases.md](../../../.claude/workflow/templates/test-cases.md) | 增加 manifest 路径/证据目录/批准哈希、profile/adapter/artifact 映射、runner/reducer 证据与 `preconditions` 披露。 |
| [.claude/workflow/templates/state-file.md](../../../.claude/workflow/templates/state-file.md) | 完成条件、实施进度/验证证据字段改为 summary/result 哈希与裁决；新增 TEST-EVIDENCE 受保护区块。 |
| [.claude/workflow/templates/plan.md](../../../.claude/workflow/templates/plan.md) | 关联 manifest；red/green/final 以 profile 引用；证据要求改为 summary/result 哈希。 |
| `.claude/agents/state-agent.md` | 只消费 summary 哈希；red/green 步骤裁决；record-test 只接受 final verdict；finalize 校验受保护块；禁止手改证据；record-approval 校验 manifest 哈希。 |
| `.claude/agents/test-case-design-agent.md`、`test-case-impl-agent.md`、`test-case-execution-agent.md` | 设计 manifest；实现只跑 red runner；执行只跑 green/final runner + reducer；移除直接命令与手工哈希。 |
| `.claude/agents/dotnet-agent.md`、`vue-agent.md`、`python-agent.md` | red 前置改为 red summary/哈希，职责与工具边界不变。 |
| `.claude/skills/test-case-design/`、`test-case-impl/`、`test-case-execution/`、`coding-workflow-full/`、`coding-workflow-lightweight/` | 同步 manifest、runner/reducer、`RED_OK`/`GREEN_OK`/`FINAL_PASS` 与受保护证据区流程。 |
| [.claude/workflow/tools/test-evidence/README.md](../../../.claude/workflow/tools/test-evidence/README.md) | 新增工具链说明、命令、manifest 规则、adapter 现状与限制。 |

## 12. 关联信息

- 相关需求：本次为 AI 编码工作流测试证据可靠性改进；无业务模块需求。
- 相关架构决策：ARCH-CHG-0004（测试三代理/TDD/指纹）、ARCH-CHG-0005（五门禁/六 State/功能拆分）；待评估新增 ADR。
- Git 分支：不适用（仓库未初始化 Git）。
- Pull Request：不适用。
- Git Commit：不适用。
