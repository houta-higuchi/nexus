# <变更名称> · 测试用例文档

> 使用说明：变更级、可执行的验收用例，由 `test-case-design-agent` 编写，编码前必须经人工确认（Full Gate 5 / Lite 唯一 HITL）。测试类型仅限四类：Unit Test（`TC-U-*`）、Integration Test（`TC-I-*`）、Static Analysis（`TC-SA-*`）、Build Verification（`TC-BV-*`）；正向/负向/边界/回归/一致性只作为覆盖意图标签。本文档的「测试实现映射」与同名 `test-manifest.json` 共同构成**测试实施契约**：Unit/Integration 测试代码与夹具只由 `test-case-impl-agent` 按该映射编写，并只通过 test-evidence runner 执行 red profile；每个步骤的 green 与全部步骤完成后的 final 独立验证由 `test-case-execution-agent` 通过 runner 执行。本文档不得预填执行结果。规则见 [workflow.md](../../../docs/development/workflow.md) 与 [test-evidence README](../../../.claude/workflow/tools/test-evidence/README.md)。

## 头部

- 变更编号：<FUNC-CHG-NNNN / MOD-CHG-NNNN / ARCH-CHG-NNNN>
- 变更名称：<名称>
- 工作流模式：<Full / Lite>
- 所属模块 / Feature：<module/feature，或架构变更标记>
- 关联需求 / Spec：<路径或架构记录章节>
- 关联功能拆分：<Full：`changes/NNNN-slug.features.md`；Lite：不适用>
- 关联技术设计：<路径 / 不适用>
- 关联 Plan：<changes/NNNN-slug.plan.md>
- 关联变更记录：<changes/NNNN-slug.md>
- 测试 manifest：<changes/NNNN-slug.test-manifest.json>
- 证据目录：`.claude/workflow/evidence/<change-id>/`（运行时创建，不预建）
- 文档状态：草稿 / 待批准 / 已批准 / 实施中 / 已完成
- 审批记录：见 State `.claude/workflow/state/<change-id>/test-cases.state.md`「审批记录」区；该区记录 `manifest_sha256`

## 1. 测试策略与基础设施现状

- 测试目标：<本次变更要证明的行为与不回退范围>
- 四类测试基础设施（只写已核对的事实与实际命令）：
  - Unit Test：<是否存在单元测试框架、测试根与运行命令；Vue 应用当前通常无应用单测框架，`vendor/vben/` 测试不算应用测试；.NET/Python 是否有可构建工程与测试项目>
  - Integration Test：<是否存在可用的集成/API 检查命令，或可编写集成测试的测试框架/夹具；需要哪些前置服务>
  - Static Analysis：<现有 typecheck / lint / 静态契约 / 文档链接一致性命令>
  - Build Verification：<现有 build / 打包 / 产物检查命令>
- 四类无法覆盖的必需验收：<无；或列出无法覆盖的 AC/FS/步骤与原因。存在时设计代理必须返回 `needs_input`，不得进入 Gate 5 批准，不得以人工、`UNVERIFIED` 或四类之外方式绕过>
- 明确不引入：新测试框架、新依赖、新工程脚手架、新脚本入口（除非已在上游范围中批准）
- 执行责任：
  - `test-case-design-agent`：只设计四类用例、测试实现映射与 test-manifest，不执行命令。
  - `test-case-impl-agent`：Unit/Integration cases 的测试代码与夹具的唯一写入者；按映射写测试/夹具并只通过 runner 执行本步骤已批准的 red profile。Integration checks / Static Analysis / Build Verification 不写测试文件，只通过 runner 执行本步骤已批准的 red 基线 profile；不直接运行测试命令或自报 PASS。
  - `test-case-execution-agent`：只通过 runner 执行本步骤 green profile 与全部完成后的 final 独立验证；不执行红测、不直接运行测试命令。
  - `dotnet-agent` / `vue-agent` / `python-agent`：只写产品文件，不写、不改、不执行测试作为正式证据。
- 测试指纹与证据策略：runner 在每次运行前后计算测试文件/夹具 SHA-256；reducer 生成确定性 `evidence-summary.json`，并核对 red/green/final 指纹、required 覆盖、artifact 哈希与最终性。checks-only manifest 无测试文件，`fingerprints.include` 可为空，State 指纹记 `N/A`。`test-cases.state.md` 只写最终裁决；plan State 由步骤级 summary 写入。缺失 summary/指纹（有 cases 时）即 `BLOCKED`，不一致即 `FAIL`。

## 2. 验收追踪矩阵

| 验收标准 / 来源 | FS | 设计 / Spec 依据 | Plan 步骤 | 测试用例 |
| --- | --- | --- | --- | --- |
| AC-1 / FR-* | FS-1 | | S-1 | TC-U-1, TC-I-1 |
| | | | | |

每个验收标准与每个 `FS-*` 至少映射一个四类用例/检查；行为验收只能由 Unit Test 或 Integration Test 覆盖，不得只映射 Static Analysis / Build Verification；静态验收由 Static Analysis 覆盖；可构建步骤由 Build Verification 覆盖。不得有无来源的用例。Lite 无功能拆分文档，`FS` 列写「不适用」。

## 3. 测试实现映射（测试实施契约）

测试文件、测试夹具与测试根由本节约束；产品文件仍由 Plan 约束，二者必须分离。Gate 5 同时确认本文档与本节映射。

| Plan 步骤 | 栈 | 覆盖类型 | 测试根 / 测试文件 / 夹具（Unit/Integration cases） | 覆盖 TC | red profile | green profile | final profile | adapter / artifact | 预期（red→green→final） | 回归与意图 | runner 指纹范围 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| S-1 | vue / code | Unit Test | <测试根> / <测试文件> / <夹具> | TC-U-1 | `red:S-1:unit` | `green:S-1:unit` | `final:S-1` | `junit-xml` / `<artifact>` | fail→pass→pass | regression / functional | SHA-256 |
| S-2 | docs | Static Analysis | N/A | TC-SA-1 | `red:S-2:docs` | `green:S-2:docs` | `final:S-2` | `exit-code` / `<artifact>` | not_applicable→pass→pass | consistency | N/A |
| S-3 | vue / code | Integration Test（check） | N/A | TC-I-1 | `red:S-3:api` | `green:S-3:api` | `final:S-3` | `exit-code` / `<artifact>` | not_applicable→pass→pass | functional | N/A |
| S-4 | vue / code | Build Verification | N/A | TC-BV-1 | `red:S-4:build` | `green:S-4:build` | `final:S-4` | `exit-code` / `<artifact>` | not_applicable→pass→pass | regression | N/A |

映射规则：

- 每个 Plan 步骤至少映射一个四类 TC 并至少有一行；每个步骤必须有 red 与 green profile，所有 required TC 必须被 final profile 覆盖。
- 行为验收只能由 Unit Test 或 Integration Test 覆盖（`cases[]` 或 integration `checks[]`）；`docs` 步骤至少一个 `TC-SA-*`（文档/链接/一致性检查）；可构建步骤映射 `TC-BV-*`。
- `cases[]` 只能承载 `unit` / `integration` 测试代码结果（adapter `junit-xml` 或 `trx`），由测试实现代理编写测试文件/夹具；`checks[]` 承载 `integration` / `static_analysis` / `build_verification` 聚合检查（adapter `exit-code`，一个 profile 恰好一个 check），不写测试代码。
- 测试文件/测试根不得与 Plan 产品文件重叠，不得位于 `vendor/`、`node_modules/`、构建产物或未批准目录。
- 行为验收无可用 Unit/Integration 设施且需要新增测试框架/测试工程/依赖时，设计代理必须返回 `needs_input`；不得以 Static Analysis、Build Verification 或人工步骤替代行为验收。
- 新增测试框架、测试根、依赖、脚本入口、夹具配置或 adapter 必须回到测试设计/上游审批，不得由实现代理自行引入。
- 测试指纹覆盖每个 case 的 `test_file` 与夹具；checks-only 步骤没有测试文件，所有指纹字段统一记 `N/A`。
- 表中 profile、adapter、artifact、cwd 与 argv 必须与 test-manifest 完全一致；具体命令只在 manifest 中维护，避免文档与机器契约漂移。

### 3.1 Test Manifest 与运行 Profile

- manifest 路径：<changes/NNNN-slug.test-manifest.json>；Schema：`.claude/workflow/schemas/test-manifest.schema.json`。
- 生成流程：设计代理写文档与 manifest（`source.test_cases_sha256: null`）→ Skill 执行 `manifest.py freeze` 写入文档哈希 → `manifest.py lint` → `manifest.py hash` 得到 `manifest_sha256` → 写入 `test-cases.state.md` 审批记录 → Gate 5 一并批准。
- 运行入口：`runner.py` 只执行 manifest 中已批准 profile，使用 `argv` 数组、`shell=False`、显式 cwd 与超时；每次运行先写 `running` 结果快照，结束后原子替换为 `complete / aborted / runner_error`。
- 汇总入口：`reducer.py` 校验 manifest/批准哈希、argv/cwd、required ID、预期状态、指纹、artifact、最终性与 retry 规则，生成确定性 `evidence-summary.json`；不得手改 summary/result。
- 类型、adapter 与 expected 约束（schema 与 `manifest.py` 强制校验）：
  - cases：`kind ∈ {unit, integration}`，adapter `junit-xml` 或 `trx`；`expected.red ∈ {fail, pass}`（新行为 `fail`、回归/特征化 `pass`），`green` 与 `final` 必须为 `pass`；属于 TDD 红测。`.NET` 栈用 `trx` adapter 配合 `dotnet test --logger "trx;LogFileName=<artifact>.trx" --results-directory {{evidence_dir}}`，selector 用全局唯一方法名。
  - checks：`kind ∈ {integration, static_analysis, build_verification}`，adapter `exit-code`；`expected.red ∈ {fail, pass, not_applicable}`，`green` 与 `final` 必须为 `pass`；属于检查型基线，不称为 TDD 红测。
  - 同一 profile 的 `required_ids` 必须属于同一种 `kind`；`junit-xml` / `trx` 只能引用 cases，`exit-code` 必须且只能引用一个 check。
  - 四类之外的测试类型（含 `manual`、浏览器/E2E、性能等）不得设计、不得写入 manifest，lint 会直接拒绝。
- 每个 `cases[].test_file` 必须被 `fingerprints.include` 按路径模式匹配（不要求测试文件已存在）；checks-only manifest 允许 `fingerprints.include` 为空。
- `preconditions` 只在文档与 manifest 中声明；runner 不启动/停止服务，环境不满足时执行代理返回 `BLOCKED`。

## 4. 测试用例总览

用例类型与编号：

- `TC-U-*`：Unit Test
- `TC-I-*`：Integration Test（case 或 check）
- `TC-SA-*`：Static Analysis
- `TC-BV-*`：Build Verification

覆盖意图标签（每个用例/检查至少一个）：`functional`（功能正向）、`negative`（负向/错误）、`boundary`（边界/兼容）、`regression`（回归）、`consistency`（一致性）。

| ID | 类型 | 覆盖意图 | 技术栈 | 目标行为 / 文件 / 检查 | 优先级 | 预期初始结果 |
| --- | --- | --- | --- | --- | --- | --- |
| TC-U-1 | Unit Test | functional / boundary | vue / dotnet / python | | P0 | FAIL |
| TC-I-1 | Integration Test | functional | | | P0 | PASS / not_applicable |
| TC-SA-1 | Static Analysis | consistency | docs / vue / dotnet / python | | P0 | not_applicable |
| TC-BV-1 | Build Verification | regression | vue / dotnet / python | | P0 | not_applicable |

预期初始结果规则：

- Unit/Integration case 新行为：`FAIL`；回归 / 特征化：`PASS`。
- 检查型 TC（Integration check / Static Analysis / Build Verification）：按 manifest 的 `expected.red` 填 `FAIL`、`PASS` 或 `not_applicable`（red 阶段只记录基线，结果不参与裁决，但 profile 仍须执行并写入结果）。
- 基础设施无法执行：`BLOCKED`。
- 回归用例意外失败、新行为用例意外通过、检查结果与 expected 不符，均不得进入产品实现，按测试设计/测试实现/配置归属修复后重新红测。

## 5. 用例详情

### TC-U-1 <用例名称>

- **覆盖**：<AC-* / FR-* / FS-* / 设计章节 / Plan 步骤>
- **测试类型**：<Unit Test / Integration Test / Static Analysis / Build Verification>
- **覆盖意图**：<functional / negative / boundary / regression / consistency，可多选>
- **前置条件**：
- **输入 / 操作步骤**：
  1.
- **预期结果**：
- **预期初始结果**：<FAIL / PASS / not_applicable / BLOCKED>
- **预期红测模式**：<`assertion_failure | compile_error | runtime_error | http_status | typecheck_error | lint_error | build_error | doc_check | command_failure | blocked`>
- **执行载体**：<Unit case（junit-xml 或 trx）/ Integration case（junit-xml 或 trx）/ Integration check（exit-code）/ Static Analysis check（exit-code）/ Build Verification check（exit-code）>
- **测试文件 / 测试名 / selector**：<Unit/Integration cases 必填路径与 selector；checks-only 写 N/A>
- **manifest case / check ID**：<TC-U-1 / TC-I-1 / TC-SA-1 / TC-BV-1>
- **red / green / final profile**：<profile_id 列表，与 manifest 一致>
- **adapter / artifact**：<junit-xml 或 trx / exit-code；证据目录内 artifact 路径>
- **预期状态（red / green / final）**：<按类型矩阵；cases 不允许 not_applicable；checks 的 green/final 必须为 pass>
- **前置环境（Integration check 适用）**：<manifest `preconditions`；不满足时执行代理返回 `BLOCKED`>
- **证据要求**：<result 快照、summary 中的裁决、退出码、关键输出、artifact SHA-256 等>

### TC-I-1 <用例名称>

（格式同上）

## 6. 执行顺序与串行安全

- 每个 Plan 步骤串行执行：
  - Unit/Integration cases：测试实现代理写测试/夹具并运行 red profile → 产品实现代理写产品代码 → 执行代理运行 green profile，reducer 核对指纹。
  - Integration checks / Static Analysis / Build Verification：不写测试文件；测试实现代理仅通过 runner 执行 red 基线 profile → 产品实现代理写产品代码/文档 → 执行代理运行 green profile。
- 全部步骤完成后，执行代理独立运行全部已批准 final profile（含 `test-plan.md` 中映射到四类之一的回归检查），以 summary `FINAL_PASS / FAIL / BLOCKED` 给出最终裁决。
- 推荐执行顺序：
- 可并行用例与前提：<本版本不用于红绿循环；并行组仅作依赖信息>
- 串行原因（构建目录、端口、数据库、共享状态、测试指纹）：
- 失败时的复现方式（只通过已批准 profile）：<profile_id 与说明；具体命令以 manifest 为准>

## 7. 四类无法覆盖项（阻塞）

| 验收项 / Plan 步骤 | 无法覆盖原因 | 需要的决策（扩范围 / 新增测试基础设施 / 调整验收） | 结论 |
| --- | --- | --- | --- |
| | | | `needs_input` |

> 测试只包含 Unit Test、Integration Test、Static Analysis、Build Verification 四类；不存在手工用例或 `UNVERIFIED` 测试结论。若某项必需验收标准、`FS-*` 或 Plan 步骤无法由四类覆盖（例如行为验收缺少可用测试设施且需要新增测试框架/工程），测试设计代理必须返回 `needs_input`，不得进入 Gate 5 批准；Gate 5 批准不能豁免阻塞。实现或最终验证阶段发现覆盖缺口时，由执行代理记为 `BLOCKED` 并路由回测试设计或上游。

## 8. 人工确认记录

- 审批结果、时间、审批人与意见以 State `.claude/workflow/state/<change-id>/test-cases.state.md` 的「审批记录」区为准，本文档不重复抄写。
- 确认内容至少包括：四类测试覆盖、测试范围与用例清单（含类型与覆盖意图）、**测试实现映射（测试根/测试文件/夹具/profile/预期结果/runner 指纹范围）**、test-manifest 及其规范 `manifest_sha256`、四类无法覆盖项与测试基础设施限制。
- 批准后用例的覆盖范围、类型、命令/profile、预期结果、测试文件范围或 manifest 发生实质变化，必须重新 freeze/lint/hash 并重新审批；不得在编码中静默修改本文档或 manifest。

## 9. 不涉及范围

- <不在本次变更中验证或修复的内容；不得借测试扩大范围>

## 10. 关联文档

| 关系 | 路径 |
| --- | --- |
| 需求 / Spec | |
| 功能拆分（Full） | |
| 技术设计 | |
| Plan | |
| 变更记录 | |
| 测试 manifest | `<changes/NNNN-slug.test-manifest.json>` |
| 测试计划 / API 契约 | |
| State | `.claude/workflow/state/<change-id>/test-cases.state.md` |
| 证据 summary（运行态） | `.claude/workflow/evidence/<change-id>/evidence-summary.json` |
