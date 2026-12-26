# 0151 任务委派读取指定版本

## 变更背景

按[联合评审批准](../../../ai/assistant/changes/0073-file-qa-approval.md)实施[工单 06](../../../../.scratch/ai-file-qa/issues/06-task-delegation.md)。正式提交的任务在退出后仍需按当前资格执行。

## 变更内容与范围

复用受保护的任务发起关系和调用号防重。两跳各自复核发起人、Worker 与目标许可，独立 IAM 专机回查 Assistant。只在隔离环境使用测试资料，遵循[评审契约](../../../ai/assistant/file-qa-review.md)。

## 不涉及范围

不续期登录，不保存用户令牌，不开放生产、企业资料、问答生成、索引、预览或下载。不将任务凭据作为结果交付凭据。

## 影响分析

沿用受保护任务关系与共享防重库。Assistant 独立 PostgreSQL 存储，IAM 以专用客户端回查 Assistant，三端经 HTTPS 契约协作。按当前基线独立发布，模板默认关闭，新增角色、执行器、范围和许可必须分别配置。未知状态拒绝。

## 最终实施结果

[任务委派配置](../file-qa-jobs.md)登记独立的提交、准入、签发、目标与回查执行器。签发和消费分别检查固定任务关系、当前账号与应用资格、双方角色和字段、调用号及 Assistant 在途状态，回查不跨数据库事务。使用原有密钥环和 FileQaCalls，无新增 IAM 迁移。

[真实联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#代用户任务读取文件)开启 NEXUS_NODE_FILE_ACCESS=1，TaskDelegationTests 通过 1/1。退出真实 SSO 后，独立 Node 进程从 PostgreSQL 恢复获准任务，两次经专机回查，按固定 V3 读取测试手册并生成受限处理标识。原会话取回失败，重新登录可取，撤销在线资格后不可取。换发起人、目标、任务、机器、用途或双 ID、重复消费、过期、取消、账号停用、撤权和回查资格不明均拒绝。IAM 提交与准入审计按任务号核对，File 读取的链路号关联 IAM 两跳。审计公开投影未增字段。测试使用匿名管道、TestServer 和 Fastify 注入，不验证生产 TLS、浏览器页面、正式问答或队列中间件。

Node 24.19.0 下三个受影响包的构建、类型检查与工作区依赖检查通过。文件访问包 13/13，Assistant 核心补配隔离 PostgreSQL 后 17/17，AI API 135 项通过，29 项因未配专项数据库或独立计算环境跳过。IAM 集成项目及所引 IAM、File 宿主构建通过。在 IAM 集成工程按 IntegrationTests.Architecture 与 TaskIdentityTests 过滤，回归通过 9/9。通用 .NET 架构由集成分支统一复验。完整 T10、T16 与 Phase 2 仍为 BLOCKED。
