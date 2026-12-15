# Plan 文档契约

本文件定义编码工作流中 Plan 文档（`changes/<NNNN-slug>.plan.md`）的必填字段与规则。模板见 [plan.md 模板](../../.claude/workflow/templates/plan.md)，工作流总则见 [workflow.md](workflow.md)。

Plan 是**本次变更唯一的产品实施契约**：Full 与 Lite 共用，不设独立的任务阶段或任务文档。Full 的 Plan 由 `plan-agent` 基于已批准需求、功能拆分（Gate 2 上游基线）、Spec 与技术设计编写；Lite 的 Plan 由 `plan-agent` 直接基于自然语言缺陷编写，并吸收复现、根因、范围与风险分析。

与 Plan 并行的第二个基线是**已批准测试用例文档中的测试实现映射与 `test-manifest.json`**（测试实施契约）：由 `test-case-design-agent` 设计，Skill 执行 freeze/lint/hash，Gate 5 批准规范 `manifest_sha256`（Lite 为唯一 HITL）；约束测试类型（仅 Unit Test、Integration Test、Static Analysis、Build Verification 四类）、测试文件/测试根、测试夹具、red/green/final profile、adapter/artifact、required/expected 与 runner 指纹范围。Plan 只约束产品文件与产品验收；测试代码只能由 `test-case-impl-agent` 编写，且只能经 runner 执行；产品实现代理不得写测试或证据。功能拆分文档是已批准的上游拆分基线，用于 `FR/AC → FS → Step` 追踪，不是第三个实施契约。

## 1. 文档头部

必须包含：

- 变更编号与变更名称、工作流模式（Full / Lite）、变更层级
- 所属模块 / Feature（或架构变更标记）
- 技术栈 / 应用或工程根
- 关联上游：Full 为需求、功能拆分、Spec、技术设计；Lite 为既有需求/设计/test-plan 与变更记录（Lite 无功能拆分文档）
- 关联测试用例文档、test-manifest 与变更记录
- 文档状态：`草稿 / 已就绪 / 实施中 / 已完成`

路径规则：

- 功能 / 模块变更：与变更记录同目录的 `<NNNN-slug>.plan.md`。
- 架构变更：`docs/architecture/changes/<NNNN-slug>.plan.md`（点号后缀）。
- 不创建独立的任务文档或等价物。

## 2. 背景、诊断与适用范围

- **Full**：说明目标对应的需求编号（`FR-*`）、验收标准、功能切片（`FS-*`）、Spec 章节与设计章节；不得省略上游映射。
- **Lite**：必须写清现象与期望、可复制复现步骤与证据、复现状态（`reproduced / not_reproduced / needs_input`）、根因（已确认或明确标注「假设」）、影响范围。
- Lite 必须做适用性检查：若命中模块边界、跨模块公开契约、ADR、数据库迁移、破坏性 API、安全/权限行为、跨应用、新依赖/测试框架/工程或范围扩张，返回 `blocked` 并建议升级完整流程；不得在 Plan 中继续，也不得自行扩大范围。
- 不得夹带重构、依赖升级、格式化、无关优化或其他模块/应用改动。

## 3. 步骤总览

用表格列出全部步骤，至少包含：

| 字段 | 说明 |
| --- | --- |
| ID | `S-1`、`S-2`…，全变更唯一 |
| 步骤 | 简短、可执行的动作描述 |
| 技术栈 | `dotnet` / `vue` / `python` / `docs`；不使用 `mixed`，跨栈拆步骤 |
| 依赖 | 前置步骤 ID，无依赖写 `-` |
| 并行组 | 仅作依赖信息；本版本全部步骤串行，不用于红绿循环；无并行写 `-` |
| 状态 | `pending / in_progress / done / blocked` |

状态由 Skill 在调度、`record-implementation` 的 red/complete 结果或阻塞后与 State 同步更新（开始 `in_progress`、步骤 summary `GREEN_OK` 后 `done`、阻塞 `blocked`）；仅更新状态字段不属于 Plan 实质变化，实现代理不得修改 Plan 文档。

## 4. 单个步骤契约

每个步骤必须包含以下字段：

- **目标**：完成后可观察到的行为或交付物。
- **上游映射**：对应的需求编号（`FR-*`）、验收标准、功能切片（`FS-*`，Full）、Spec / 设计章节，禁止无来源步骤；每个 `FS-*` 至少映射一个步骤或写明原因。Plan 不预填尚不存在的测试用例 ID，测试用例由后续 `test-case-design-agent` 反向映射。
- **技术栈**：一个步骤只属于一个技术栈；跨栈改动拆成多个步骤并声明依赖。
- **产品文件所有权**：精确路径或 glob；实现代理只能修改这些产品文件与 Plan 授权文档。不得把测试文件、测试夹具、测试根写入产品所有权。
- **禁止修改**：明确不属于本步骤的路径（至少列出测试文件/夹具/测试配置、其他模块、其他技术栈、`vendor/`、既有历史文档等）。
- **依赖与并行**：依赖步骤 ID；并行组仅作依赖信息。本版本全部步骤串行，不用于红绿循环。
- **测试类型与预期（四类）**：覆盖的验收标准（`AC-*` / `FR-*` / `FS-*` / 设计章节）、预期覆盖类型（Unit Test / Integration Test / Static Analysis / Build Verification）与预期初始结果（case：`fail | pass`；check：`fail | pass | not_applicable`）、本步骤 red profile 与预期 summary 裁决；行为验收只能由 Unit/Integration 覆盖，静态验收由 Static Analysis、可构建步骤由 Build Verification、`docs` 步骤由 Static Analysis 覆盖。Integration checks / Static Analysis / Build Verification 为非 TDD 检查，red 只记录基线，不得称为 TDD 测试红测。测试代码由 `test-case-impl-agent` 在 Gate 5 后按测试实现映射/manifest 编写，产品实现代理不写测试。四类无法覆盖的必需验收在测试设计阶段返回 `needs_input`。
- **验证方式**：引用 manifest 中的 green/final profile 与 cwd；Plan 不重复定义命令，命令以冻结 manifest 为准。
- **验收标准**：可判定通过/失败的条件，映射到 `AC-*` / `FR-*` / `FS-*`；具体测试用例 ID、profile 与 artifact 由后续测试用例文档/manifest 建立。
- **证据要求**：red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹（无测试文件记 `N/A`）、final summary 与 `final_result_sha256`；证据必须由 runner/reducer 产生。
- **不涉及范围**：本步骤不得顺带完成的内容，防止范围扩张。

## 5. 规则

1. **步骤可独立验证**：每个步骤都有验证命令或明确的验收方法，不能只写「实现某某功能」。
2. **所有权分离**：产品文件由 Plan 约束，测试文件/夹具/测试根由已批准测试实现映射约束，两者不得重叠；本版本全部步骤串行，同一时刻只有一个实现代理和一组测试资源。
3. **四类预期**：新行为 Unit/Integration case 的 manifest `expected.red` 为 `fail`、回归/特征化 case 为 `pass`；Integration checks / Static Analysis / Build Verification 的 `expected.red` 可为 `fail | pass | not_applicable`（red 只记录基线）；所有项 `green`/`final` 必须为 `pass`。Plan 只声明覆盖的 `AC-*` / `FR-*` / `FS-*`、四类之一与预期方式，具体 `TC-*`、命令与 profile 由后续已批准的测试用例文档/manifest 分配，Plan 不预填 TC ID 或 argv；无真实命令时不得虚构，行为验收缺 Unit/Integration 设施且需新增框架/工程时由测试设计返回 `needs_input`（Lite 硬停止并建议 Full）。
4. **测试实现归属**：测试代码只由 `test-case-impl-agent` 编写，并只通过 runner 执行 red profile；产品实现代理只写产品文件，不得修改测试、夹具、快照、测试配置、manifest 或证据。green/final 只由 `test-case-execution-agent` 通过 runner + reducer 执行。
5. **范围停止**：实现代理发现需要修改所有权之外的文件或测试文件时，必须停止并返回 `blocked`，由 Skill 更新 Plan/设计并重新审批，不得自行扩大范围。
6. **验证命令真实性**：manifest 的 `argv`/cwd 必须以仓库现有命令与目录为准，不得虚构；.NET/Python 当前可能没有可构建工程，步骤必须写明「无法验证」的条件与报告要求。前端命令必须在应用根目录执行。runner 以 `shell=False` 执行已批准 argv，`preconditions` 不由 runner 满足。
7. **文档同步**：Plan 需列出应更新的当前有效文档（如需）；历史变更记录与已批准 ADR 不得改写。`docs` 步骤由主对话 Skill 执行，并由 `test-case-execution-agent` 通过 green/final profile 独立检查。
8. **不新增依赖**：不得要求实现代理引入未批准的依赖、测试框架、adapter 或工程脚手架。
9. **变更即重审**：Plan 的文件、profile 映射或验收映射发生实质变化时，测试用例与 manifest 的旧批准失效，必须重新 freeze/lint/hash 并回到测试用例门禁（Full Gate 5 / Lite 唯一 HITL）重新确认后才能继续编码。
10. **证据完整性**：测试文件指纹、result 与 summary 由 runner/reducer 计算和写入；State 只记录 summary/SHA-256 与裁决。仓库不是 Git 仓库，runner 指纹与受保护 TEST-EVIDENCE 块是「测试实现独占」的主要可核验手段；哈希无签名，不能防御有写权限者的系统性伪造。

## 6. 与 State 的关系

- `plan.state.md` 记录步骤进度、summary/result 哈希、测试文件指纹、red/green 裁决与阻塞项；由 Skill 在测试实现代理（red）或执行代理 green 通过（complete）后调用 `state-agent` 的 `record-implementation` 写入，`evidence_phase: red | complete` 区分 checkpoint 与完成。
- 每个步骤的 red checkpoint 只写本步骤 `RED_OK` summary 与指纹，步骤保持 `in_progress`；只有执行代理给出 `GREEN_OK`（且 reducer 校验 red/green 指纹与时间一致）时，`complete` 才能把步骤置 `done`。`state-agent` 用 `state_evidence.py --write` 更新 TEST-EVIDENCE 块；Plan 文档本身不嵌入证据。
- Plan 文档是产品实施事实来源；State 是进度视图，两者通过变更编号与步骤 ID 对应。
- 全部步骤完成且证据齐备后，索引 `next_stage` 进入 `verification`；Plan State 在 finalize 前保持 `in_progress`，不因单个步骤完成提前置 `done`。
- `test-case-execution-agent` 的最终验证结果写入 `test-cases.state.md`；`state-agent` 不直接修改 Plan 文档。

## 7. 测试实施契约与失败归属

- 测试实现映射与 `test-manifest.json` 由 Gate 5（Lite 唯一 HITL）一并批准；规范 `manifest_sha256` 是批准对象，至少约束：Plan 步骤、栈、覆盖类型（Unit Test / Integration Test / Static Analysis / Build Verification）与执行载体、测试根、测试文件、夹具、覆盖 TC/check、required/expected、red/green/final profile 的 argv/cwd/adapter/artifact/timeout/retries、受影响回归与 runner 指纹范围。case `kind` 仅 `unit | integration`，check `kind` 仅 `integration | static_analysis | build_verification`；同一 profile required 项 `kind` 一致；`junit-xml` / `trx` 仅 cases、`exit-code` 恰好一个 check；case 的 `test_file` 必须被 `fingerprints.include` 按路径模式覆盖（不要求文件已存在），checks-only 允许空指纹。
- checks-only 步骤（Integration `checks[]` / Static Analysis / Build Verification，含 `docs` 步骤）不写测试文件，只执行批准的 `exit-code` red profile 记录基线；各 profile 仍为 `RED_OK`/`GREEN_OK`，但不得称为 TDD 测试红测。Integration check 需写明 `preconditions`，不满足时执行代理记 `BLOCKED`。
- 失败归属：
  - 测试代码/夹具/断言 → `test-case-impl-agent`，修复后重新 red。
  - 用例覆盖/四类类型/profile/argv/cwd/adapter/artifact/预期结果/测试根/preconditions → `test-case-design-agent`，修订后重新 freeze/lint/hash 并重新 Gate 5（Lite 唯一 HITL）。
  - 静态分析或构建检查失败由本次变更引起 → 对应产品实现代理；命令/预期/覆盖设计错误 → `test-case-design-agent`；缺工具/工程 → `BLOCKED`。
  - 产品行为 → 对应产品实现代理，修复后重新 green。
  - 功能拆分缺口（遗漏 `FS-*`、切片边界错误）→ `feature-agent`，重新 Gate 2 并按失效链级联。
  - Plan 文件/profile 映射/验收映射缺口 → `plan-agent`；实质变化使测试用例与 manifest 批准失效。
  - 测试文件被未授权修改（reducer 指纹不一致）→ 立即阻止通过，回退测试实现代理并重新 red。
  - 缺少工程/依赖/测试框架/adapter/profile → `BLOCKED`；Lite 硬停止并建议 Full，不得自行新增框架或 adapter。
