# 0169 指定文件问答等待中的立即补充

## 变更背景

[第 23 票](../../../../.scratch/ai-file-qa/issues/23-milestone-t16.md)要求真实执行验证 R4 补充。[已批准的联合契约](../../../ai/assistant/file-qa-review.md)已有 Steer，先前仅接通 Cancel。

## 变更内容与范围

Assistant / FileQa 的用户 POST /api/ai/file-qa/runs/{runId}/commands，按 JSON 的 action=steer 区分 FileQa.Steer。网关和目标站点通过独立 IAM 决策校验操作，隔离浏览器联调核对重试、字段、撤权与直调。

## 不涉及范围

不启用 FollowUp，不改变取消、工作任务授权或 File 准入规则，不修改生产配置、ADR 或历史记录。

## 影响分析

默认关闭。独立发布者按当前基线完整发布后，须单独启用并授予 Assistant.FileQa.Steer，限定本人、Edit / steer、text 写入和 commandId 明文读取。沿用现有用户执行器，不增加模块依赖。资格不明时拒绝。

## 最终实施结果

已把 FileQa.Steer 纳入 IAM 的站点和本人操作决策，沿用既有完整清单、角色和字段范围核对。[清单检查](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py)最初因缺失 Steer 失败，补齐[操作与命令接入](../../../ai/assistant/changes/0097-file-steer.md)后通过。补充与取消均由网关和站点按实际操作复核。

基于 db749d1e 合并本次改动，.NET 解决方案还原、构建通过，零警告和错误。通用架构 183/183、IAM 架构 5/5、[真实 SSO 补充与取消](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMilestoneBrowserTests.cs) 1/1，均无跳过。Chrome 下补充更正和输出条件，同参重试与直调保留回执。撤回补充功能后，网关拒绝且目标到达数不变，服务直调也返回 403。重启助手后独立 Worker 补查，只收到一个有效问题。另一名用户已停止的任务经重投后仍无回答。仅限隔离测试，未接入企业资料。
