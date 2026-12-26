# 0149 在线委派读取指定版

## 变更背景

[联合评审批准](../../../ai/assistant/changes/0073-file-qa-approval.md)后实施[工单 04](../../../../.scratch/ai-file-qa/issues/04-online-delegation.md)。原报告委派无法表达同一文件在不同组织、用途及版本的独立许可。

## 变更内容与范围

在 IAM 登记专用执行器、来源与目标，签发一次性证明，独立复核登录会话、服务和两端角色功能与资源分配。持久化调用防重并审计两跳。按[获批契约](../../../ai/assistant/file-qa-review.md)仅在隔离环境验证。

## 不涉及范围

不改变旧报告委派，不给用户增加 File 站点准入或原件下载权。不开放索引、任务、另询最新、预览及下载，不接入企业数据或发布到共享环境。

## 影响分析

Assistant、IAM 和 File 使用独立执行器与 HTTPS 公开契约。清单操作默认关闭，按当前基线发布后另授角色、字段和版本许可。IAM 使用原有密钥环和独立 PostgreSQL 表防止跨副本重放。任一端未升级、凭据缺失或授权不明时保持拒绝。

## 最终实施结果

[在线委派](../file-qa-online.md)已接入独立签发执行器和目标执行器。FileQaCalls 在隔离数据库按调用号原子签发和消费。用真实会话、服务令牌和共享密钥的两个 IAM 宿主验证了一次跨副本成功及并发消费仅一次成功。撤销用户或服务功能、结束原会话后，待用证明与新请求均拒绝。两跳关联相同 chainId 和操作者，decisionId 各自独立，授权详情按原审计白名单展示。

[联调说明](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定版本在线委派)中的 NEXUS_NODE_FILE_ACCESS=1 专项通过 1/1。IAM 集成项目构建通过，零警告、零错误。合入 03 与 05 后，通用架构 183/183、IAM 架构 5/5 通过。开启 Node 互操作，联合复跑 WholeGrantTests、OnlineDelegationTests、IndexReadTests 和 VersionGrantTests.Index 通过 4/4。仅在隔离资料上验证本票在线问答链路，未开放生产入口。完整 T10 仍需其他身份与助手专项通过。
