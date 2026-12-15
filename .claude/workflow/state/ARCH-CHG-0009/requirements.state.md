---
workflow_mode: full
change_id: ARCH-CHG-0009
feature: architecture/iam-sso-login-and-management
stage: requirements
status: done
owner_agent: manage-agent
approval_required: true
depends_on: []
source_docs: []
change_record: docs/architecture/changes/0009-iam-sso-login-and-management.md
created_at: 2026-12-15
updated_at: 2026-12-16
---

# requirements State

## 1. 目标与范围

- 目标：建立真实 IAM 后端（.NET/ABP + EF Core + SQLite）与 OAuth2/OIDC 授权码认证（核心授权码流程 + PKCE + state + 基本登出，不含刷新令牌/SLO/发现文档/同意页），替换前端 mock SSO 闭环，使 SSO 登录后 `iam-admin` 与 `file-admin` 均能打开；在 `iam-admin` 提供用户管理与平台接入应用清单 CRUD（本期不做角色/权限区分，管理 API 仅要求已登录认证 401；应用清单与 OAuth 客户端/回跳白名单完全解耦，白名单由后端配置独立维护；初始用户账号与默认应用按配置初始化，重复初始化幂等）。
- 涉及范围：`aspnet-core` 新建 IAM 后端工程；`apps/sso`、`apps/iam-admin`、`apps/file-admin` 对接真实接口；用户管理、应用管理 CRUD；相关当前有效文档后续同步更新。
- 不涉及范围：角色/权限体系（含管理员角色区分、RBAC）、用户注册/找回密码/多租户、刷新令牌/SLO、应用清单与 OAuth 客户端/白名单联动、外部 IdP、SQLite 之外数据库、File 业务功能、AI Knowledge/Python、生产部署、前端测试框架等（详见变更记录 §4.2）。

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
| 上游文档 | 不适用（requirements 阶段无上游） |
| 本文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §2、§3、§4（架构变更需求章节；与 design 共用同一变更记录文件） |
| 下游文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.md` §6 技术设计（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.plan.md`（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（待创建） |
| 变更记录 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` |
| API 契约 / 测试计划 | 待创建（技术设计阶段产出，路径待技术设计确定） |
| 相关 ADR | `docs/architecture/decisions/0001-per-app-vben-vendoring.md`（遵循，不修改） |

> 架构变更若需求与设计位于同一变更记录，在「本文档」行分别标注章节锚点；其他情况写「不适用」。

## 4. 审批记录

| 时间 | 审批人 | 结论 | 意见 |
| --- | --- | --- | --- |
| 2026-12-15 | 用户 | 批准 | 批准需求，进入功能拆分（Gate 1）；此前 4 项人工澄清（无角色/权限区分留待后续需求、OAuth 客户端与回跳白名单由后端配置独立维护、可配置初始化初始用户账号并预置默认应用、核心授权码流程 + PKCE 不含刷新令牌与 SLO）已确认并记录在变更记录。 |

> 审批结果只能来自用户在 Skill 中的明确决定；由 `state-agent` 依据 Skill 指令写入本区，不得自行填写或推断。`test-cases` 的审批还必须记录 manifest 路径与规范 `manifest_sha256`（由 `manifest.py hash` 输出）；缺失或不匹配不得批准。

## 5. 实施进度

不适用（仅 `plan` 使用）。

## 6. 验证证据

不适用（仅 `plan` 与 `test-cases` 使用）。

## 7. 测试证据（受保护）

不适用（仅 `plan` 与 `test-cases` 使用）。

## 8. 阻塞与待确认

- 阻塞项：无
- 待用户确认的问题：无（Gate 1 前人工澄清项已全部关闭，见变更记录「已确认决议记录」）
- 需要的下一步：Gate 1 已批准（2026-12-15），进入 feature 阶段（Gate 2）

## 9. 状态历史

| 时间 | 状态变化 | 原因 / 操作 | 操作者 |
| --- | --- | --- | --- |
| 2026-12-15 | pending → waiting_approval | 需求与变更记录草案已完成，创建 requirements State，等待 Gate 1 人工审批；调用来源：Full 子工作流（requirements-workflow，chained / caller: full） | state-agent |
| 2026-12-15 | waiting_approval → in_progress | Gate 1 人工审批通过（用户批准需求，进入功能拆分）；4 项人工澄清已确认并记录在变更记录；next_stage → feature | state-agent |
| 2026-12-16 | in_progress → done | finalize：六个 State 齐全（Full），文档非空、Gate 1 批准有效、无未解决阻塞；plan/test-cases 受保护 TEST-EVIDENCE 区块经 `state_evidence.py --verify` 通过，final_verdict FINAL_PASS、manifest 与 summary/final result 哈希一致；变更记录状态「已完成」且 §10/§11/§12 已回填；索引 overall_status → done、next_stage → none | state-agent |
