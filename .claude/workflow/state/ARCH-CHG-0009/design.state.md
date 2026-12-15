---
workflow_mode: full
change_id: ARCH-CHG-0009
feature: architecture/iam-sso-login-and-management
stage: design
status: done
owner_agent: tech-agent
approval_required: true
depends_on:
  - spec
source_docs:
  - docs/architecture/changes/0009-iam-sso-login-and-management.md
  - docs/architecture/changes/0009-iam-sso-login-and-management.features.md
  - docs/architecture/changes/0009-iam-sso-login-and-management.spec.md
change_record: docs/architecture/changes/0009-iam-sso-login-and-management.md
created_at: 2026-12-15
updated_at: 2026-12-16
---

# design State

## 1. 目标与范围

- 目标：基于已批准的上游基线（变更记录 §2～§4 Gate 1、功能拆分 FS-1～FS-12 Gate 2、Spec AC-S1～AC-S29 Gate 3），在变更记录 §6 产出技术设计方案，并配套 API 契约、长期测试计划与新增 ADR-0002，作为 Plan 与测试用例的上游设计基线，Gate 4 人工审批已于 2026-12-15 批准。
- 涉及范围：变更记录 §6 设计方案（6.1 总体流程与组件职责、6.2 后端工程/技术选型/分层、6.3 数据模型/迁移/初始化、6.4 OAuth2/OIDC 端点/令牌/会话、6.5 管理接口与 API 契约、6.6 配置项/客户端注册/回跳白名单、6.7 前端设计、6.8 失败路径与兼容性、6.9 安全与权限影响、6.10 受影响文档同步方案、6.11 功能切片设计响应、6.12 AC-S1～AC-S29 验证方式、6.13 设计决策/开放问题与风险）；配套 OpenAPI 3.0.3 API 契约 `0009-iam-sso-login-and-management.api-contract.yaml`、长期测试计划 `0009-iam-sso-login-and-management.test-plan.md`、新增 ADR `docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`。
- 不涉及范围：不实施代码、工程、依赖或测试框架；不编写 Plan、测试用例、测试 manifest、测试代码或产品代码；不修改变更记录 §2～§4 需求基线、已批准的功能拆分文档、Spec 文档、历史变更记录或已批准 ADR-0001；不修改当前有效模块/Feature 文档（同步方案仅在 §6.10 描述，实施完成后执行）。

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
| 上游文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4（架构变更需求章节；Gate 1 于 2026-12-15 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（功能拆分 FS-1～FS-12；Gate 2 于 2026-12-15 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（Spec AC-S1～AC-S29；Gate 3 于 2026-12-15 批准） |
| 本文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §6 设计方案（与 requirements 共用同一变更记录文件的不同章节） |
| 下游文档 | `docs/architecture/changes/0009-iam-sso-login-and-management.plan.md`（待创建）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-cases.md`（待创建，Gate 5）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`（待创建，Gate 5）；`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`（Gate 4 于 2026-12-15 批准） |
| 变更记录 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` |
| API 契约 / 测试计划 | `docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml`（OpenAPI 3.0.3，Gate 4 于 2026-12-15 批准）；`docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`（长期测试计划，Gate 4 于 2026-12-15 批准） |
| 相关 ADR | `docs/architecture/decisions/0001-per-app-vben-vendoring.md`（遵循，不修改）；`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`（新增，Gate 4 于 2026-12-15 批准） |

> 架构变更的 requirements 与 design 共用变更记录 `docs/architecture/changes/0009-iam-sso-login-and-management.md` 的不同章节（需求 §2～§4，设计 §6）；本阶段设计位于 §6 章节，配套 API 契约、测试计划与 ADR-0002 为点号后缀/独立文件。

## 4. 审批记录

| 时间 | 审批人 | 结论 | 意见 |
| --- | --- | --- | --- |
| 2026-12-15 | 用户 | 批准 | 用户通过 Gate 4 重新评审批准修订后的技术设计（JWT access token + id_token，HS256，保留授权码 + PKCE(S256) + state + 服务端 SSO 会话，无刷新令牌/SLO/发现文档/同意页），并确认：1) 接受 HS256 单一后端对称密钥、无 RS256/JWKS/发现文档、无自动密钥轮换；2) 确认 TokenVersion + 用户状态 + iam_revoked_tokens 撤销模型（不保留 iam_access_tokens，不按 sid 校验会话以保持无 SLO）；3) 接受前端无法对 id_token 做密码学签名验证（仅 claims/nonce/at_hash 校验，不作为 API 授权依据）的已知限制；同时维持此前 Gate 4 裁决：批准新增后端测试工程 Nexus.Iam.Tests / Nexus.Iam.IntegrationTests、接受前端浏览器 UI 验收缺口、确认实现细节。批准文档：变更记录 §6 技术设计（docs/architecture/changes/0009-iam-sso-login-and-management.md）、API 契约（docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml）、长期测试计划（docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md）、ADR-0002（docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md）。 |

> 审批结果只能来自用户在 Skill 中的明确决定；由 `state-agent` 依据 Skill 指令写入本区，不得自行填写或推断。`test-cases` 的审批还必须记录 manifest 路径与规范 `manifest_sha256`（由 `manifest.py hash` 输出）；缺失或不匹配不得批准。

## 5. 实施进度

不适用（仅 `plan` 使用）。

## 6. 验证证据

不适用（仅 `plan` 与 `test-cases` 使用）。

## 7. 测试证据（受保护）

不适用（仅 `plan` 与 `test-cases` 使用）。

## 8. 阻塞与待确认

- 阻塞项：无
- 待用户确认的问题：无（Gate 4 已于 2026-12-15 批准）
- 需要的下一步：Gate 4 已批准（2026-12-15），进入 plan 阶段（Stage 5 Plan，无人工门禁）

## 9. 状态历史

| 时间 | 状态变化 | 原因 / 操作 | 操作者 |
| --- | --- | --- | --- |
| 2026-12-15 | pending → waiting_approval | 技术设计草案已完成（变更记录 §6 设计方案、配套 API 契约、长期测试计划、新增 ADR-0002），创建 design State，等待 Gate 4 人工审批；调用来源：Full 子工作流（design-workflow，chained / caller: full） | state-agent |
| 2026-12-15 | waiting_approval → in_progress | Gate 4 技术设计人工审批通过（用户批准修订后的技术设计、API 契约、长期测试计划与 ADR-0002，并确认 HS256 对称密钥、撤销模型与前端 id_token 校验限制）；next_stage → plan | state-agent |
| 2026-12-16 | in_progress → done | finalize：六个 State 齐全（Full），文档非空、Gate 4 批准有效、无未解决阻塞；plan/test-cases 受保护 TEST-EVIDENCE 区块经 `state_evidence.py --verify` 通过，final_verdict FINAL_PASS、manifest 与 summary/final result 哈希一致；变更记录状态「已完成」且 §10/§11/§12 已回填；索引 overall_status → done、next_stage → none | state-agent |
