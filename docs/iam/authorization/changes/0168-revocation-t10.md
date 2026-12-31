# 0168 文件问答任务重排与逐环节撤权联调

## 变更背景

[工单 22](../../../../.scratch/ai-file-qa/issues/22-revocation-t10.md)要求在真实身份、授权和资源服务上验证逐次复核与故障拒绝。依据[联合评审批准](../../../ai/assistant/changes/0073-file-qa-approval.md)。

## 变更内容与范围

按[联合契约](../../../ai/assistant/file-qa-review.md)将 FileQa.Rerank 加入 Assistant 内部任务用途。复用 POST /authorization/v1/file-qa-decisions 的 taskData 执行器与 FileQa.Run 的当前发起人，不新增外部路由。隔离联调验证两跳决策、实际读取、出站和输出。

## 不涉及范围

不更改 File 许可规则、任务关系、角色组合、生产配置、共享环境或任何已批准 ADR。

## 影响分析

[Assistant 登记](../../../ai/assistant/changes/0094-revocation-t10.md)的完整清单由独立发布者以当前基线首次发布。重排默认关闭，单独校验同名功能、本人 QaConversation 的 Read 和 scope、candidates、context 字段，任务执行器需显式允许。没有新增跨模块依赖。

## 最终实施结果

[任务执行器](../file-qa-jobs.md)按获准范围显式允许 FileQa.Rerank。仅隔离角色获准读取本人范围。未增加普通站点、网关路由、通用任务或索引能力。保留原始三类身份绑定。任务的 IAM 用途许可与 File 最终许可分别核对，审计先按本次请求号定位，再以 Worker 实际调用号关联 File 结果，按目标 decisionId 查 IAM 双跳。

验证命令、基线、各组结果和验证边界汇总于 [Assistant 0094](../../../ai/assistant/changes/0094-revocation-t10.md#验证命令和基线)。84447ad0 合入后，清单校验、.NET 构建、IAM 架构 5/5 和通用架构 183/183 通过。[撤权用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileRevocationBrowserTests.cs)复验通过。撤销独立重排功能被 IAM 拒绝。仅撤回 File 许可时，IAM 仍可允许委派，但 File 拒绝该次版本检查。两种情况下均无受限候选送至重排接收端。
