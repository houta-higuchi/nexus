# State 文件模板

复制本模板到 `.claude/workflow/state/<change-id>/<stage>.state.md`，由 `state-agent` 创建与维护。

State 是派生进度视图，可从文档、审批记录与验证证据重建；不得替代变更记录。状态历史 append-only，不得覆盖历史条目。`change_id` 是 State 目录名，必须全仓库唯一。

State 文件只覆盖有文档的阶段。编码（`coding`）、验证（`verification`）与收尾（`closure`）是执行阶段，通过索引的 `next_stage` 表示，不创建 State 文件。

## 模式与阶段

| 模式 | State 文件 | `depends_on` 默认值 |
| --- | --- | --- |
| Full | `requirements.state.md`、`feature.state.md`、`spec.state.md`、`design.state.md`、`plan.state.md`、`test-cases.state.md` | feature→[requirements]，spec→[feature]，design→[spec]，plan→[design]，test-cases→[plan] |
| Lite | `plan.state.md`、`test-cases.state.md` | plan→[]，test-cases→[plan] |

- `requirements / feature / spec / design / plan / test-cases` 是 State 阶段。
- `depends_on` 填写阶段名；`source_docs` 填写上游文档路径（不是阶段名）。
- `coding / verification / closure` 只出现在 `next_stage`，不创建 State 文件。
- `depends_on` 只校验上游文档存在、必要审批已记录且无阻塞，不要求上游 State 已 `done`。
- 架构变更例外：`requirements` 与 `design` 可指向同一个 `docs/architecture/changes/<NNNN-slug>.md` 的不同章节，但 State、审批与完成条件仍分开；`features` / `spec` / `plan` / `test-cases` 使用点号后缀。
- feature 的 `owner_agent` 为 `feature-agent`；test-cases 的 `owner_agent` 为 `test-case-design-agent`；测试实现与执行代理不写 State，只向 Skill 返回红测/绿测/最终报告。
- 独立模式（`invocation_mode: standalone`）上游阶段 State：仅创建当前阶段并登记到索引 `stages`，`depends_on: []`、`source_docs: []`，备注与状态历史记录「独立模式：未承接上游」；属合法的部分 Full State，`scan` 不把未创建的其他上游阶段或缺失上游依赖报告为错误；不改变阶段集合、文件结构、frontmatter 字段、状态枚举与 `record-approval`/`next_stage` 规则；独立模式不调用 `finalize`，`finalize` 仍要求 Full 6 个 / Lite 2 个 State 齐全。
- Lite `plan`：`source_docs` 可记录用户选择的上游文件路径（0～N，只读参考），`depends_on` 仍为 `[]`；不要求上游 State/审批，不创建上游 State。

```markdown
---
workflow_mode: <full|lightweight>
change_id: <CHANGE-ID>
feature: <module>/<feature 或架构变更标记>
stage: <requirements | feature | spec | design | plan | test-cases>
status: <pending | in_progress | waiting_approval | blocked | done | cancelled>
owner_agent: <agent-name>
approval_required: <true|false>
depends_on: []
source_docs: []
change_record: <docs/.../changes/NNNN-slug.md>
created_at: <YYYY-MM-DD>
updated_at: <YYYY-MM-DD>
---

# <阶段名> State

## 1. 目标与范围

- 目标：
- 涉及范围：
- 不涉及范围：

## 2. 完成条件

- [ ] 对应文档已产出且非空，含必需章节与「关联文档」链接
- [ ] 需要的人工审批已完成并记录（不得仍为 `pending` / `waiting_approval`）
- [ ] requirements / feature / spec / design：文档范围与上游一致，无未解决阻塞
- [ ] plan：全部步骤完成，且每步 `evidence-summary.json` 显示 `RED_OK` checkpoint 与 `GREEN_OK`；测试文件指纹由 reducer 核对（无测试文件记 `N/A`）（见「实施进度」）
- [ ] test-cases：summary `final_verdict: FINAL_PASS`、`latest_attempt_complete: true`、无未验证/阻塞项（`progress.unverified` 与 `progress.blocked` 为 0）；`final_result_sha256` 已记录（见「验证证据」）
- [ ] plan 与 test-cases 的 `TEST-EVIDENCE` 受保护区块存在，且 `state_evidence.py --verify` 通过
- [ ] 变更记录状态为「已完成」，§10/§11 已回填（仅在 finalize 时统一校验）
- [ ] 无阻塞项或未批准的偏差

## 3. 关联文档

| 关系 | 路径 |
| --- | --- |
| 上游文档 | |
| 本文档 | |
| 下游文档 | |
| 变更记录 | |
| API 契约 / 测试计划 | |
| 相关 ADR | |

> 架构变更若需求与设计位于同一变更记录，在「本文档」行分别标注章节锚点；其他情况写「不适用」。

## 4. 审批记录

| 时间 | 审批人 | 结论 | 意见 |
| --- | --- | --- | --- |
| | | | |

> 审批结果只能来自用户在 Skill 中的明确决定；由 `state-agent` 依据 Skill 指令写入本区，不得自行填写或推断。`test-cases` 的审批还必须记录 manifest 路径与规范 `manifest_sha256`（由 `manifest.py hash` 输出）；缺失或不匹配不得批准。

## 5. 实施进度

仅 `plan` 使用；其他阶段写「不适用」。由 `state-agent` 依据 Skill 的 `record-implementation` 指令分两次回填：`evidence_phase: red` 写 `RED_OK` checkpoint，`evidence_phase: complete` 在 summary 步骤为 `GREEN_OK` 后写完成证据。测试结果只引用 runner/reducer 产物。

| 步骤 ID | 状态 | 测试文件（runner 计算 SHA-256） | 产品文件 | summary / result 哈希 | red / green 裁决 | 备注 |
| --- | --- | --- | --- | --- | --- | --- |
| S-1 | | `N/A` 或 `<路径> → <sha256>` | | `evidence-summary.json → <sha256>`；`<run_id> → <result_sha256>` | `RED_OK → GREEN_OK` | |

## 6. 验证证据

`plan` 写步骤级实现证据摘要（red/complete）；`test-cases` 写 `test-case-execution-agent` 的最终独立验证证据；其他阶段写「不适用」。

- 测试实现映射 / 覆盖类型（Unit / Integration / Static Analysis / Build Verification）：
- `evidence_phase` 与步骤：
- red / green / final profile 与 run_id：
- `evidence-summary.json` 路径 / SHA-256：
- test-manifest 路径 / `manifest_sha256`（Full Gate 5 / Lite 唯一 HITL 批准）：
- red / green / final 裁决（来自 summary）：
- 产品实现与构建/类型检查：
- required 进度 / 未验证 / BLOCKED 项及原因：
- `final_result_sha256` / 最终指纹核对：
- `test-case-execution-agent` 最终裁决：<FINAL_PASS / FAIL / BLOCKED / INCOMPLETE / 未执行>

## 7. 测试证据（受保护）

仅 `plan` 与 `test-cases` 使用；其他阶段写「不适用」。本节内容由 `state_evidence.py` 依据 `evidence-summary.json` 生成，`state-agent` 与其他代理**不得手工编辑**。初始为空区块；首次 `record-implementation` / `record-test` 时由工具替换。

<!-- BEGIN TEST-EVIDENCE (generated; do not edit) -->
<!-- END TEST-EVIDENCE -->

## 8. 阻塞与待确认

- 阻塞项：
- 待用户确认的问题：
- 需要的下一步：

## 9. 状态历史

| 时间 | 状态变化 | 原因 / 操作 | 操作者 |
| --- | --- | --- | --- |
| | | | |
```

## 附录：索引文件格式

`.claude/workflow/state/<change-id>/_index.state.md` 用于跨会话恢复与整体完成判定：

```markdown
---
workflow_mode: <full|lightweight>
change_id: <CHANGE-ID>
feature: <module>/<feature 或架构变更标记>
overall_status: <pending | in_progress | waiting_approval | blocked | done | cancelled>
next_stage: <requirements | feature | spec | design | plan | test-cases | coding | verification | closure | none>
stages:
  - stage: <requirements | feature | spec | design | plan | test-cases>
    state_file: <stage>.state.md
    status: <pending | in_progress | waiting_approval | blocked | done | cancelled>
    approval_required: <true|false>
change_record: <docs/.../changes/NNNN-slug.md>
updated_at: <YYYY-MM-DD>
---

# 工作流索引

## 阶段

| 阶段 | State 文件 | 状态 | 审批 |
| --- | --- | --- | --- |
| | | | |

## 下一步

- 当前阶段：<文档阶段或 coding / verification / closure>
- 建议动作：
- 阻塞项：

## 备注

- 恢复说明：
- 偏差 / 风险：
```

`next_stage` 的 `coding / verification / closure` 是执行阶段，不对应 State 文件；`none` 表示已完成或已取消。
