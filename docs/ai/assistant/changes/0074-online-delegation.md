# 0074 在线委派读取指定版

## 变更背景

[联合评审批准](../../../ai/assistant/changes/0073-file-qa-approval.md)后实施[工单 04](../../../../.scratch/ai-file-qa/issues/04-online-delegation.md)。原报告委派无法表达同一文件在不同组织、用途及版本的独立许可。

## 变更内容与范围

登记 FileBridge 来源清单，提供在线会话调用客户端，按已核验选择申请委派并用服务身份调用 File。按[获批契约](../../../ai/assistant/file-qa-review.md)仅在隔离环境验证。

## 不涉及范围

不改变旧报告委派，不给用户增加 File 站点准入或原件下载权。不开放索引、任务、另询最新、预览及下载，不接入企业数据或发布到共享环境。

## 影响分析

Assistant、IAM 和 File 使用独立执行器与 HTTPS 公开契约。清单操作默认关闭，按当前基线发布后另授角色、字段和版本许可。IAM 使用原有密钥环和独立 PostgreSQL 表防止跨副本重放。任一端未升级、凭据缺失或授权不明时保持拒绝。

## 最终实施结果

提供默认关闭的 [FileBridge 模板](../file-bridge.json)，新增 [onlineFileReader](../../../../nodejs/packages/file-access/src/online.ts)。受信宿主只为本次已核验的选择申请单次委派。隔离 Node 进程通过真实 IAM 与 File 宿主读到固定版本。验证 File 请求未携带用户登录令牌、两跳事件可关联，审计响应未出现真实令牌、委派证明或测试原文。pnpm 的 @nexus/file-access 构建、类型检查和 12 项测试通过，工作区 check:deps 通过。附带复跑 @nexus/knowledge-core 通过 24 项，另有 2 项 PDF 和 3 项解析存储测试按默认配置跳过，本次未为这五项启动解析进程和专项 PostgreSQL。

[联调说明](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定版本在线委派)中的 NEXUS_NODE_FILE_ACCESS=1 专项通过 1/1。IAM 集成项目构建通过，零警告、零错误。合入 03 与 05 后，通用架构 183/183、IAM 架构 5/5 通过。开启 Node 互操作，联合复跑 WholeGrantTests、OnlineDelegationTests、IndexReadTests 和 VersionGrantTests.Index 通过 4/4。仅在隔离资料上验证本票在线问答链路，未开放生产入口。完整 T10 仍需其他身份与助手专项通过。
