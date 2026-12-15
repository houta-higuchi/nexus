---
workflow_mode: full
change_id: ARCH-CHG-0009
feature: architecture/iam-sso-login-and-management
stage: test-cases
status: done
owner_agent: test-case-design-agent
approval_required: true
depends_on:
  - plan
source_docs:
  - docs/architecture/changes/0009-iam-sso-login-and-management.md
  - docs/architecture/changes/0009-iam-sso-login-and-management.features.md
  - docs/architecture/changes/0009-iam-sso-login-and-management.spec.md
  - docs/architecture/changes/0009-iam-sso-login-and-management.plan.md
  - docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json
change_record: docs/architecture/changes/0009-iam-sso-login-and-management.md
created_at: 2026-12-15
updated_at: 2026-12-16
---

# test-cases State

## 1. 目标与范围

- 目标：基于已批准的上游基线（需求变更记录 §2～§4 Gate 1、功能拆分 FS-1～FS-12 Gate 2、Spec AC-S1～AC-S29 Gate 3、技术设计 §6 与 API 契约/长期测试计划/ADR-0002 Gate 4、Plan S-1～S-14），产出 ARCH-CHG-0009 可执行的测试用例文档与冻结的 test-manifest，作为 Gate 5 人工审批与后续编码实施（red/green/final）的测试实施契约；Gate 5 人工审批已于 2026-12-15 批准；2026-12-15 因测试设计缺陷按 Full §7.2.1 从 in_progress 重置回 waiting_approval，已停止进入产品实现，回退 test-case-design-agent 作最小修订（仅修正 TC-SA-1 检查脚本对既有空顶层目录 `fast-api/` 的误报并同步文档描述），重新 freeze/lint/hash 后于 2026-12-15 经 Gate 5 人工复审再次批准，状态置为 in_progress，`next_stage → coding`。
- 涉及范围：`docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（测试策略、验收追踪矩阵、测试实现映射、四类用例 `TC-U-*` / `TC-I-*` / `TC-SA-*` / `TC-BV-*`、执行与裁决规则、风险与边界）与 `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（用例、profile、adapter、指纹范围，已执行 freeze/lint/hash）。第二版修订：移除 JUnit 夹具，S-2～S-9 的 27 个 .NET case profile 改用 trx adapter；ARCH-CHG-0010 已交付修复与 trx adapter；前端浏览器 UI 边界已接受非阻塞；静态基线 18bdb6e 已确认。
- 不涉及范围：不编写测试代码、夹具或产品代码；不执行测试命令或生成测试证据；不修改已批准的需求、功能拆分、Spec、技术设计、API 契约、长期测试计划、Plan、ADR-0001/0002 与变更记录正文；不修改上游 State 或业务文档。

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
| 上游文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4（架构变更需求章节；Gate 1 于 2026-12-15 批准）与 §6 技术设计（Gate 4 于 2026-12-15 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（FS-1～FS-12；Gate 2 于 2026-12-15 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（AC-S1～AC-S29；Gate 3 于 2026-12-15 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.plan.md`（S-1～S-14，文档状态「已就绪」，无人工门禁）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（测试 manifest，已冻结；2026-12-15 Gate 5 复审批准规范 `manifest_sha256`：`ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`；上一轮 Gate 5 批准（`328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc`）保留为历史记录） |
| 本文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md` |
| 下游文档 | 无文档阶段下游（test-cases 为最后一个文档阶段；下游为执行阶段 coding；2026-12-15 Gate 5 复审批准后 `next_stage: coding`） |
| 变更记录 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` |
| API 契约 / 测试计划 | `docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`（OpenAPI 3.0.3，Gate 4 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`（Gate 4 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（测试 manifest 路径；2026-12-15 Gate 5 复审批准的规范 `manifest_sha256`：`ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`；上一轮 Gate 5 批准的冻结值 `328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc` 保留为历史记录）；测试用例文档 `0009-iam-sso-login-and-management.test-cases.md` SHA-256：`6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac`（2026-12-15 Gate 5 复审批准的冻结文档，与 manifest `source.test_cases_sha256` 一致；上一轮冻结值 `d25efce00cafc3176951649bdf086bf3b46637c734fc826bfe00afa9396d9eeb` 保留为历史记录） |
| 相关 ADR | `docs/architecture/decisions/0001-per-app-vben-vendoring.md`（遵循，不修改）；`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`（Gate 4 批准） |

> 架构变更的 requirements 与 design 共用变更记录 `docs/architecture/changes/0009-iam-sso-login-and-management.md` 的不同章节（需求 §2～§4，设计 §6）；本阶段测试用例与 test-manifest 使用点号后缀 `.test-cases.md` / `.test-manifest.json` 独立文件，不适用章节锚点。

## 4. 审批记录

| 时间 | 审批人 | 结论 | 意见 |
| --- | --- | --- | --- |
| 2026-12-15 | 用户 | 批准 | Gate 5 批准测试用例文档与 test-manifest（含测试实现映射、27 个 trx profile、已接受的浏览器 UI 边界、静态基线 18bdb6e）；批准规范 manifest_sha256=328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc；进入编码阶段。批准对象：测试用例文档 `docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md` 与冻结 test-manifest `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（规范 `manifest_sha256`：`328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc`）。 |
| 2026-12-15 | 用户 | 批准 | Gate 5 复审（2026-12-15）——用户批准修订后的测试用例文档与重新冻结的 test-manifest，进入编码阶段。本次修订为最小必要修订（修复两处检查脚本误报，其余用例/覆盖率/类型/预期/测试根/测试文件/profile/adapter/指纹不变）：① TC-SA-1（red/green/final:S-1:sa1）顶层目录检查放行仓库既有、AGENTS.md §2 列明且为空的 `fast-api/` 目录（空目录不被 git 跟踪，不在初始 commit 18bdb6e 的 ls-tree 中；仍检测其他新增顶层目录）；② TC-SA-6（red/green/final:S-10:sa6）允许范围增加 `apps/sso/README.MD`（对应 Plan S-14 文档同步所有权，避免 final 误报）。已重新执行 freeze/lint/hash：批准规范 manifest_sha256=`ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`；冻结测试用例文档 SHA-256=`6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac`。批准对象：`docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md` 与 `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（规范 `manifest_sha256`：`ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`）。上一轮批准（manifest_sha256=`328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc`）保留为历史记录。 |

> 审批结果只能来自用户在 Skill 中的明确决定；由 `state-agent` 依据 Skill 指令写入本区，不得自行填写或推断。`test-cases` 的审批还必须记录 manifest 路径与规范 `manifest_sha256`（由 `manifest.py hash` 输出）；缺失或不匹配不得批准。
>
> **审批有效性说明**：上表第 2 行为 2026-12-15 Gate 5 复审的当前有效批准（规范 `manifest_sha256=ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`，冻结测试用例文档 SHA-256=`6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac`）；据此 test-cases 状态置为 `in_progress`，`next_stage → coding`。上表第 1 行为上一轮 Gate 5 批准（2026-12-15），因测试设计缺陷（TC-SA-1 检查脚本误报既有空顶层目录 `fast-api/`）曾将 test-cases 重置为 `waiting_approval`，该批准保留为历史记录，不得用于推进 `next_stage`。为保持 `source.test_cases_sha256` 与文档字节一致，测试用例文档状态行仍为「待批准」，审批有效性以本 State 审批记录为准。

## 5. 实施进度

不适用（仅 `plan` 使用）。

## 6. 验证证据

最终独立验证（`test-case-execution-agent` final）与 reducer summary 证据回填（2026-12-16，`record-test`，裁决 `FINAL_PASS`）。

- 测试实现映射 / 覆盖类型（Unit / Integration / Static Analysis / Build Verification）：final 覆盖全部四类 required（见 `docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md` §3 与 `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`）：Unit Test 11（`TC-U-*` cases）、Integration Test 29（`TC-I-*` cases）、Static Analysis 10（`TC-SA-*` checks）、Build Verification 9（`TC-BV-*` checks），共 59 项 required；summary 汇总的 final 结果记录 40 cases + 19 checks 全部 `passed`（59/59）
- `evidence_phase` 与步骤：`final` — 全部 14 步 S-1～S-14 的 final profile 均通过；summary `steps.S-1`～`steps.S-14` 均为 `status: GREEN_OK`、`red_verdict: RED_OK`、`green_verdict: GREEN_OK`、`errors: []`
- red / green / final profile 与 run_id：final 共 28 个 profile 全部 `status: complete`、`verdict: PASS`、`errors: []`（`final:S-1:sa1`、`final:S-1:sa2`、`final:S-1:bv`、`final:S-2:unit`、`final:S-2:int`、`final:S-2:sa3`、`final:S-3:int`、`final:S-4:int`、`final:S-5:int`、`final:S-6:int`、`final:S-6:sa4`、`final:S-7:int`、`final:S-8:int`、`final:S-9:int`、`final:S-9:sa5`、`final:S-10:bv-typecheck`、`final:S-10:bv-build`、`final:S-10:sa6`、`final:S-11:bv-typecheck`、`final:S-11:bv-build`、`final:S-11:sa7`、`final:S-12:bv-typecheck`、`final:S-12:bv-build`、`final:S-12:sa8`、`final:S-13:bv-typecheck`、`final:S-13:bv-build`、`final:S-13:sa9`、`final:S-14:sa10`）；`final_run_id` / `latest_run_id`：`01305c218bcb465bbdc3e8d6ba51e5b7`（`final:S-14:sa10`）；red/green profile 与 run_id 步骤级记录见 plan.state.md「实施记录」与「验证证据」（每步 red checkpoint 与 green complete 均已记录）
- `evidence-summary.json` 路径 / SHA-256：`.claude/workflow/evidence/ARCH-CHG-0009/evidence-summary.json` / `4559048594c546a874b84e86dc20f713abec79db31e4c0ee3807d0b5de9faa7d`
- test-manifest 路径 / `manifest_sha256`（Full Gate 5 / Lite 唯一 HITL 批准）：`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json` / `ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`（summary `manifest_sha256` 与 `approved_manifest_sha256` 均为该值，与 2026-12-15 Gate 5 复审批准记录一致；冻结测试用例文档 `test_cases_sha256`=`6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac` 与 State 记录及当前文档 SHA-256 一致；上一轮批准 `328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc` 保留为历史记录）
- red / green / final 裁决（来自 summary）：`final_verdict: FINAL_PASS`；`final_errors: []`；`blockers: []`；`latest_attempt_complete: true`；`missing_profiles: []`；`unknown_profiles: []`；28 个 final profile 裁决均为 `PASS`、`errors: []`；steps S-1～S-14 均为 `GREEN_OK`（`RED_OK` checkpoint + `GREEN_OK`）；final 结果（summary 汇总 28 个 final profile / result）40 cases `passed`（Unit 11、Integration 29）与 19 checks `passed`（Static Analysis 10、Build Verification 9），共 59/59 `passed`；逐 TC 结果只引用 summary 与最终 result，不另造结果矩阵
- 产品实现与构建/类型检查：Plan S-1～S-14 全部完成（产品实现与相关文档同步，详见 plan.state.md「实施进度」与「验证证据」）；final Build Verification profile（`TC-BV-1`～`TC-BV-9`）与 Static Analysis profile（`TC-SA-1`～`TC-SA-10`）全部 `passed`；执行环境备注（Skill 提供）：`dotnet --version` 为 10.0.107（工程目标 net8.0），build/test 退出码 0；Gate 4 已接受的浏览器 UI 验收缺口为已接受非阻塞项，非失败项
- required 进度 / 未验证 / BLOCKED 项及原因：summary `progress`: required=59、observed=59、passed=59、failed=0、skipped=0、missing=0、unverified=0、blocked=0；`blockers: []`、`final_errors: []`；无未验证、无阻塞项
- `final_result_sha256` / 最终指纹核对：`final_result_sha256`（summary 与 `profiles["final:S-14:sa10"].result_sha256` 一致）=`586d9d361f378d5be9fd25b4b29310ddc85752595f2f494f05656ec3eb3f0508`；最终 result 记录 24 个既有测试文件 `test_file_hashes` 与 `test_file_hashes_before` 一致、`test_files_changed: false`（S-10～S-14 为 checks-only，无测试源文件，指纹 `N/A`）；`test_cases_sha256` 与冻结文档一致
- `test-case-execution-agent` 最终裁决：`FINAL_PASS`（与 summary `final_verdict: FINAL_PASS` 一致；`latest_attempt_complete: true`、`progress.unverified: 0`、`progress.blocked: 0`、无 blockers）
- 备注：本 State 由 `record-test` 依据 summary 与最终 result 事实回填；受保护 `TEST-EVIDENCE` 区块由 `state_evidence.py --kind test-cases --write` 生成并通过 `--verify`

## 7. 测试证据（受保护）

<!-- BEGIN TEST-EVIDENCE (generated; do not edit) -->
- change_id: ARCH-CHG-0009
- evidence_summary_sha256: 4559048594c546a874b84e86dc20f713abec79db31e4c0ee3807d0b5de9faa7d
- latest_final_run: 01305c218bcb465bbdc3e8d6ba51e5b7
- final_result_sha256: 586d9d361f378d5be9fd25b4b29310ddc85752595f2f494f05656ec3eb3f0508
- final_verdict: PASS
- required: 59
- passed: 59
- unverified: 0
- blocked: 0
<!-- END TEST-EVIDENCE -->

## 8. 阻塞与待确认

- 阻塞项：无（final 独立验证 `FINAL_PASS`；无 `blockers` / `final_errors`）
- 待用户确认的问题：无
- 需要的下一步：final 独立验证已通过（`final_verdict: FINAL_PASS`、`latest_attempt_complete: true`，summary SHA-256=`4559048594c546a874b84e86dc20f713abec79db31e4c0ee3807d0b5de9faa7d`）；索引 `next_stage → closure`；待主 Skill 完成收尾（回填变更记录 §10/§11 并将变更记录状态置为「已完成」）后调用 `state-agent finalize` 校验六个 State 完成条件与 plan/test-cases 两个受保护 `TEST-EVIDENCE` 区块；finalize 通过前不得将 State 置 `done`、不得标记变更完成

## 9. 状态历史

| 时间 | 状态变化 | 原因 / 操作 | 操作者 |
| --- | --- | --- | --- |
| 2026-12-15 | pending → waiting_approval | 测试用例文档与 test-manifest 草案已完成（第二版修订：移除 JUnit 夹具，S-2～S-9 的 27 个 .NET case profile 改用 trx adapter；ARCH-CHG-0010 已交付修复与 trx adapter；前端浏览器 UI 边界已接受非阻塞；静态基线 18bdb6e 已确认），manifest 已执行 freeze/lint/hash（规范 manifest_sha256=328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc），创建 test-cases State，approval_required: true，等待人工 Gate 5 审批；调用来源：Full（coding-workflow-full，chained） | state-agent |
| 2026-12-15 | waiting_approval → in_progress | Gate 5 人工审批通过：用户批准测试用例文档与冻结 test-manifest（含测试实现映射、27 个 trx profile、已接受的浏览器 UI 边界、静态基线 18bdb6e；规范 manifest_sha256=328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc）；next_stage → coding | state-agent |
| 2026-12-15 | in_progress → waiting_approval | 因测试设计缺陷按 Full §7.2.1 重置：S-1 red 基线执行后发现 TC-SA-1 检查脚本（red/green/final:S-1:sa1 的 argv）把仓库工作区既有、自初始基线前即存在且 AGENTS.md §2 列明的空顶层目录 `fast-api/` 误报为 `new top-level dir ['fast-api']`（空目录不被 git 跟踪，无法出现在 `git ls-tree -d` 的初始 commit 顶层目录中），会导致 S-1 green/final 无论产品实现如何都失败；已停止进入产品实现，回退 test-case-design-agent 作最小修订（仅修正该检查脚本的误报并同步文档描述，重新 freeze/lint/hash 后重新走 Gate 5 人工复审）；上一轮 Gate 5 批准（manifest_sha256=328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc，冻结文档 SHA d25efce00cafc3176951649bdf086bf3b46637c734fc826bfe00afa9396d9eeb）保留为历史记录，不得用于推进 next_stage；next_stage → test-cases | state-agent |
| 2026-12-15 | waiting_approval → in_progress | Gate 5 复审人工审批通过：用户批准修订后的测试用例文档与重新冻结的 test-manifest（最小必要修订：TC-SA-1 放行既有空 `fast-api/` 目录；TC-SA-6 允许范围增加 `apps/sso/README.MD`）；批准规范 manifest_sha256=ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726（重新 freeze/lint/hash）；冻结测试用例文档 SHA-256=6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac；上一轮批准（manifest_sha256=328e1eeedba5bfa1a4e231f47d239c2f0037d84625e2fc12cca2ac459530a0fc）保留为历史记录；next_stage → coding；尚未开始产品实现（Plan 步骤总览 S-1 已由 Skill 重置为 pending，plan State 无实施记录） | state-agent |
| 2026-12-16 | in_progress → in_progress | 编码阶段 Plan S-1～S-14 全部完成（`record-implementation`，每步 `RED_OK` checkpoint 与 `GREEN_OK` complete；summary SHA-256=`825e4d5daae76fdeac62776fe23c343ee28701039709eed9797b2ff651c326df`，progress required=59/observed=59/passed=59/failed=0/missing=0/unverified=0/blocked=0，`final_verdict: INCOMPLETE` 属 final 尚未执行的预期）；本 State 保持 `in_progress`，「验证证据」待最终独立验证后由 `record-test` 回填；索引 `next_stage → verification` | state-agent |
| 2026-12-16 | in_progress → in_progress | `record-test`（`FINAL_PASS`）：依据 `test-case-execution-agent` 最终裁决与 reducer 生成的 summary 回填「验证证据」：summary 路径 `.claude/workflow/evidence/ARCH-CHG-0009/evidence-summary.json`，SHA-256=`4559048594c546a874b84e86dc20f713abec79db31e4c0ee3807d0b5de9faa7d`（取代 S-14 green 后的 `825e4d5d…`）；`final_verdict: FINAL_PASS`、`latest_attempt_complete: true`、`final_errors: []`、`blockers: []`；final_run_id=`01305c218bcb465bbdc3e8d6ba51e5b7`（`final:S-14:sa10`），final_result_sha256=`586d9d361f378d5be9fd25b4b29310ddc85752595f2f494f05656ec3eb3f0508`；`progress`: required=59、observed=59、passed=59、failed=0、skipped=0、missing=0、unverified=0、blocked=0；28/28 final profile 全部 `PASS`/`complete`（40 cases + 19 checks：Unit 11、Integration 29、Static Analysis 10、Build Verification 9），steps S-1～S-14 全部 `GREEN_OK`（`red_verdict: RED_OK`、`green_verdict: GREEN_OK`、`errors: []`）；`manifest_sha256`/`approved_manifest_sha256` 均为 `ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`，`test_cases_sha256`=`6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac` 未变；已用 `state_evidence.py --kind test-cases --write` 更新受保护 `TEST-EVIDENCE` 区块并通过 `--verify`；清除 test-cases 与 plan 阻塞，test-cases 保持 `in_progress`，索引 `next_stage → closure`；变更记录仍为「进行中」、§10/§11 待收尾回填，finalize 通过前不得置 `done` | state-agent |
| 2026-12-16 | in_progress → done | finalize：六个 State 齐全（Full），测试用例文档非空且状态「已完成」、Gate 5 复审批准有效（manifest_sha256=`ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`）；summary `final_verdict: FINAL_PASS`、`latest_attempt_complete: true`、progress.unverified=0/blocked=0、`final_result_sha256` 已记录，执行代理最终裁决 FINAL_PASS 与 summary 一致；受保护 TEST-EVIDENCE 区块经 `state_evidence.py --verify` 通过；变更记录状态「已完成」且 §10/§11/§12 已回填；索引 overall_status → done、next_stage → none | state-agent |
