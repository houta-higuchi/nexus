# <变更名称> · Plan 文档

> 使用说明：Plan 是本次变更唯一的**产品实施契约**，由 `plan-agent` 编写，Full 与 Lite 共用。Full 基于已批准需求、功能拆分（Gate 2 上游基线）、Spec 与技术设计；Lite 直接基于自然语言缺陷并吸收复现、根因、范围与风险分析，不读取或创建功能拆分文档；Lite 可在用户选择后只读参考上游文件（`upstream_files`，0～N 个），将其路径与只读约束记入头部「关联上游」与问题分析，不修改、不回写所选文件。Plan 只约束产品文件与产品验收；测试文件、测试夹具、red/green/final profile、adapter/artifact 与 runner 指纹范围由已批准测试用例文档的「测试实现映射」和 `<NNNN-slug>.test-manifest.json` 约束（测试实施契约，Full Gate 5 / Lite 唯一 HITL，批准规范 `manifest_sha256`），测试代码只由 `test-case-impl-agent` 编写，测试只通过 runner 执行。功能拆分文档不是第三个实施契约。不得夹带重构、依赖升级或范围外改动。字段规则见 [plan-contract.md](../../../docs/development/plan-contract.md)，流程见 [workflow.md](../../../docs/development/workflow.md)。

## 头部

- 变更编号：<FUNC-CHG-NNNN / MOD-CHG-NNNN / ARCH-CHG-NNNN>
- 变更名称：<名称>
- 工作流模式：<Full / Lite>
- 变更层级：<功能 / 模块设计 / 架构>
- 所属模块 / Feature：<module/feature，或架构变更标记>
- 技术栈 / 应用或工程根：<dotnet / vue / python / docs + 根目录>
- 关联上游：<Full：requirements + 已批准功能拆分（Gate 2）+ 已批准 Spec + 技术设计；Lite：用户选择的上游文件（upstream_files，0～N 个，只读引用）与既有需求/设计/test-plan、变更记录（无功能拆分；未选择时写「未选择」）>
- 关联测试用例 / manifest：<changes/NNNN-slug.test-cases.md 与 .test-manifest.json，待创建时标注>
- 关联变更记录：<changes/NNNN-slug.md>
- 文档状态：草稿 / 已就绪 / 实施中 / 已完成

## 1. 背景与目标

### 1.1 来源与目标

- 目标：
- 上游映射：<Full：FR-* / AC-* / FS-* / Spec 章节 / 设计章节；Lite：缺陷描述（可引用所选 upstream_files 的只读约束）>
- 完成后可观察到的结果：

### 1.2 问题分析（Lite 必填，Full 可引用设计）

- 现象与期望行为：
- 复现步骤 / 输入（可复制）：
- 复现证据（命令、输出摘要、日志）：
- 复现状态：`reproduced / not_reproduced / needs_input`
- 根因：<已确认 / 标注「假设」>
- 影响范围：
- 所选上游文件（Lite，如有）：<路径、只读引用与约束摘要；未选择写「未选择」>
- 适用性检查：<未命中风险 / 命中项与建议升级完整流程的理由；已复核所选上游文件>

Full 模式可写「见已批准技术设计 §X」，但不得省略对本次实施目标的映射。

## 2. 实施策略

- 总体方案：
- 与上游方案的一致性 / 偏差：
- 风险评估：
- 为什么不采用替代方案（如有）：

## 3. 步骤总览

| ID | 步骤 | 技术栈 | 依赖 | 并行组（仅依赖信息） | 状态 |
| --- | --- | --- | --- | --- | --- |
| S-1 | | dotnet / vue / python / docs | - | - | pending |
| S-2 | | | S-1 | | pending |

状态值：`pending / in_progress / done / blocked`。状态由 Skill 在调度、`record-implementation` 的 red/complete 结果或阻塞后与 State 同步更新；实现代理不得修改本文档。本版本全部步骤串行，并行组只作依赖信息。

## 4. 步骤详情

### S-1 <步骤名称>

- **目标**：
- **上游映射**：<Full：FR-* / AC-* / FS-* / Spec 章节 / 设计章节；Lite：缺陷描述；每个 FS 至少映射一个步骤或写明原因；不预填尚未生成的 TC ID>
- **技术栈**：<dotnet / vue / python / docs；一个步骤只属于一个技术栈>
- **产品文件所有权**：
  - <精确路径或 glob；只列产品文件与 Plan 授权文档，不列测试文件/夹具/测试根>
- **禁止修改**：
  - 测试文件、测试夹具、测试配置、测试根：<路径；测试实现由 test-case-impl-agent 负责>
  - 其他模块 / 其他技术栈：<路径>
  - `vendor/`、`node_modules/`、构建产物：<路径>
  - 既有历史文档、变更记录、ADR：<路径>
- **依赖与并行**：
  - 依赖步骤：<S-N，或「无」>
  - 并行组：<组名，或「-」；仅作依赖信息，不用于红绿循环>
- **测试类型与预期（四类）**：
  - 覆盖：<AC/FR/FS（Full）/设计章节 + 预期覆盖类型（Unit Test / Integration Test / Static Analysis / Build Verification）；具体 TC ID 与 profile 由后续 test-case-design-agent/manifest 编号>
  - 行为验收仅预期由 Unit/Integration 覆盖；静态验收预期 Static Analysis；可构建步骤预期 Build Verification；`docs` 步骤预期 Static Analysis
  - 预期初始结果：<case：fail / pass；check：fail / pass / not_applicable；回归基线 pass>
  - 本步骤 red profile（由 manifest 定义）：
  - 检查型基线说明（如适用）：<Integration checks / Static Analysis / Build Verification 为非 TDD 检查，red 只记录基线；具体命令、expected 与 adapter 由 manifest 定义>
- **验证方式**：
  - 引用 manifest 的 green profile / final profile 与 cwd；不在此重复定义 argv
  - 工作目录：<应用根 / 工程根>
- **验收标准**：
  - [ ] <可判定条件，映射 AC / FR / FS（Full）>
- **证据要求**：
  - red/green summary 路径与 SHA-256、`result_sha256`、测试文件指纹（无测试文件记 N/A）
  - 产品实现后执行代理的 `GREEN_OK` summary
  - final summary 与 `final_result_sha256`
  - 类型检查 / 构建自检结果（不是正式测试证据）
  - 未验证项及原因
- **不涉及范围**：
  - <本步骤不得顺带完成的内容>

### S-2 <步骤名称>

（格式同 S-1）

## 5. 执行顺序与并行策略

- 依赖图（按批次）：
- 本版本执行策略：全部步骤串行，每步按「测试实现→runner red→产品实现→runner green」收敛；并行组不用于红绿循环。
- 串行原因（构建目录、端口、数据库、共享状态、测试指纹）：
- 范围停止规则：实现代理需要改动所有权之外的文件或测试文件时必须返回 `blocked`，不得自行扩大范围。
- `docs` 步骤由主对话 Skill 执行；测试实现代理通过 runner 运行批准的 `TC-SA-*` 静态一致性基线，执行代理独立检查当前有效文档是否同步。

## 6. 回归与不回退

- 受影响的既有行为：
- 回归范围与预期（由后续测试用例文档映射到四类之一，覆盖意图标 `regression`）：
- 不应发生的行为变化：
- 现有测试 / 检查基线：

## 7. 验证命令与证据汇总

- 工作目录：
- red/green/final profile：<引用 `<NNNN-slug>.test-manifest.json` 中的 profile ID 与预期，不重复定义 argv>
- 测试用例执行入口：runner.py + manifest + reducer.py；<引用 test-cases.md 路径（待创建），不预填 TC ID 或 argv>
- 类型检查 / 构建 / 集成检查（作为 Static Analysis / Build Verification / Integration check profile 或产品自检）：
- 必须保留的证据：<red/green summary 路径与 SHA-256、result_sha256、测试文件指纹、final summary 与 final_result_sha256>

## 8. 回滚方案

- 回滚方式：
- 回滚后需要恢复的行为 / 数据：
- 风险：

## 9. 文档同步

| 文档 | 需要的更新 | 由谁完成 |
| --- | --- | --- |
| 变更记录 §8 / §10 / §11 | | Skill |
| 当前有效 Feature 文档 | | Skill / 对应产品实现代理（仅限批准范围） |
| API 契约 | | 对应产品实现代理 / Skill |
| test-plan.md | | Full 由 tech-agent；Lite 默认不修改 |

## 10. 不涉及范围

- <不得顺带完成的内容：重构、依赖升级、格式化、其他模块/应用、新测试框架等>

## 11. 关联文档

| 关系 | 路径 |
| --- | --- |
| 需求 / Spec | |
| 上游文件（Lite 可选） | <用户选择的上游文件路径（只读引用）；未选择写「未选择」> |
| 功能拆分（Full） | <Gate 2 已批准文档；Lite 写「不适用」> |
| 技术设计 | |
| 测试用例 | <待创建> |
| 测试 manifest | <待创建；与测试用例同目录> |
| 变更记录 | |
| 相关设计 / 测试计划 / API 契约 | |
