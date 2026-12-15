---
workflow_mode: full
change_id: ARCH-CHG-0009
feature: architecture/iam-sso-login-and-management
stage: spec
status: done
owner_agent: spec-agent
approval_required: true
depends_on:
  - feature
source_docs:
  - docs/architecture/changes/0009-iam-sso-login-and-management.md
  - docs/architecture/changes/0009-iam-sso-login-and-management.features.md
change_record: docs/architecture/changes/0009-iam-sso-login-and-management.md
created_at: 2026-12-15
updated_at: 2026-12-16
---

# spec State

## 1. 目标与范围

- 目标：基于已批准的架构变更需求（ARCH-CHG-0009，Gate 1）与功能拆分（FS-1～FS-12，Gate 2），产出行为级 Spec 文档 `docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（AC-S1～AC-S29，覆盖 FS-1～FS-12），作为技术设计、Plan 与测试用例的上游行为契约，等待 Gate 3 人工审批。
- 涉及范围：Spec 文档的目标与范围、行为规格（入口与触发、正常行为、数据与状态、权限与安全）、对外契约与兼容性、边界/错误与失败行为、非功能要求、验收标准（AC-S1～AC-S29）、风险与待确认、关联文档；仅承载行为规格，不写技术设计、API schema、数据模型、Plan 步骤、测试用例或代码。
- 不涉及范围：不编写技术设计（变更记录 §6）、API 契约、Plan、测试用例、测试代码或产品代码；不修改当前模块/Feature 文档、变更记录正文、历史变更记录或已批准 ADR-0001；不创建模块、Feature、目录、工程、测试框架或依赖（详见 Spec 文档 §1 与变更记录 §4.2）。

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
| 上游文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4（架构变更需求章节；Gate 1 于 2026-12-15 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（功能拆分 FS-1～FS-12；Gate 2 于 2026-12-15 批准） |
| 本文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.spec.md` |
| 下游文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §6 技术设计（待创建，Gate 4）；`docs/architecture/changes/0009-iam-sso-login-and-management.plan.md`（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（待创建） |
| 变更记录 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` |
| API 契约 / 测试计划 | 待创建（技术设计阶段产出，路径待技术设计确定） |
| 相关 ADR | `docs/architecture/decisions/0001-per-app-vben-vendoring.md`（遵循，不修改）；是否新增 ADR 待技术设计阶段评估 |

> 架构变更的 requirements 与 design 共用变更记录 `docs/architecture/changes/0009-iam-sso-login-and-management.md` 的不同章节（需求 §2～§4，设计 §6）；本阶段 Spec 使用点号后缀 `.spec.md` 独立文件，不适用章节锚点。

## 4. 审批记录

| 时间 | 审批人 | 结论 | 意见 |
| --- | --- | --- | --- |
| 2026-12-15 | 用户 | 批准 | 用户通过 Gate 3 审批选择「批准 Spec，进入技术设计（推荐）」，批准 Spec 文档并进入技术设计阶段 |

> 审批结果只能来自用户在 Skill 中的明确决定；由 `state-agent` 依据 Skill 指令写入本区，不得自行填写或推断。`test-cases` 的审批还必须记录 manifest 路径与规范 `manifest_sha256`（由 `manifest.py hash` 输出）；缺失或不匹配不得批准。

## 5. 实施进度

不适用（仅 `plan` 使用）。

## 6. 验证证据

不适用（仅 `plan` 与 `test-cases` 使用）。

## 7. 测试证据（受保护）

不适用（仅 `plan` 与 `test-cases` 使用）。

## 8. 阻塞与待确认

- 阻塞项：无
- 待用户确认的问题：无（Gate 3 已于 2026-12-15 批准 Spec 文档）
- 需要的下一步：Gate 3 已批准（2026-12-15），进入 design 阶段（变更记录 §6 技术设计，Gate 4）

## 9. 状态历史

| 时间 | 状态变化 | 原因 / 操作 | 操作者 |
| --- | --- | --- | --- |
| 2026-12-15 | pending → waiting_approval | Spec 草案已完成（AC-S1～AC-S29，覆盖 FS-1～FS-12），创建 spec State，等待 Gate 3 人工审批；调用来源：Full 子工作流（spec-workflow，chained / caller: full） | state-agent |
| 2026-12-15 | waiting_approval → in_progress | Gate 3 Spec 人工审批通过（用户批准 Spec 文档，进入技术设计）；next_stage → design | state-agent |
| 2026-12-16 | in_progress → done | finalize：六个 State 齐全（Full），文档非空、Gate 3 批准有效、无未解决阻塞；plan/test-cases 受保护 TEST-EVIDENCE 区块经 `state_evidence.py --verify` 通过，final_verdict FINAL_PASS、manifest 与 summary/final result 哈希一致；变更记录状态「已完成」且 §10/§11/§12 已回填；索引 overall_status → done、next_stage → none | state-agent |
