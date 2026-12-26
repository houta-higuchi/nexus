# 0152 File 来源变更通知与增量消费

## 变更背景

[联合评审 D 组](../../../ai/assistant/changes/0073-file-qa-approval.md)批准[工单 24](../../../../.scratch/ai-file-qa/issues/24-source-events.md)隔离实施。现有合成来源通知不足以验证真实事务和撤权。

## 变更内容与范围

复核独立机器任务和 internal 数据资格。为范围读取提供覆盖修订与成员操作的授权指纹。沿用 [05 的机器权限](../../../file/authorization/index-machine.md)，严格限隔离单租户批准订阅。

## 不涉及范围

不开放企业资料、共享检索、统计、目录标签管理或用户访问。首次、缺口与定期对账另属 25。保留已批准 ADR。

## 影响分析

按[联合契约](../../../ai/assistant/file-qa-review.md)经公开 HTTP 与 RabbitMQ 连接。新增 FileSource、FileSourceJobs、KnowledgeJobs、KnowledgeSync 清单默认关闭，需独立发布、启用、授予专机、行和字段。验证入口为真实 File、IAM HTTP、任务执行与 RabbitMQ 投递，覆盖事务回滚、失败重试、重启、乱序、撤权和持久成员。另做工程构建、清单与模块边界检查。

## 最终实施结果

[来源专机](../machine-identities.md#来源同步专机)的准入与数据用途分开核验。IAM 对 Revision 和 Members 在同一事务检查两项操作、逐版本 index 资格、独占全局角色、字段、排序、身份与版本，返回一致的授权依赖指纹。发布和消费任务复用原 task 准入，taskData 再查角色、执行器和操作。

[真实隔离联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#file-来源事件与增量消费)覆盖 AuthServer、IAM、File、网关与 Worker。测试仅限隔离合成资料，不证明真实网络 TLS、生产部署、T10 整体或 T12 完整对账。

真实发布四个默认关闭的清单并按场景启用、授权。隐藏名称后，来源修订相同但授权指纹改变，旧页请求返回 409。撤回 IndexMembers 后下一次范围读取返回 403，恢复授权后重试成功。撤销版本许可后，同一令牌的独立资格查询立即返回 404，事件尚未送达。机器资格未授予任何用户问答权。

2026-12-27 在含 06 的集成基线上验证。受影响的 .NET 工程构建及开启 NEXUS_NODE_FILE_ACCESS=1 的 SourceEventTests 与 IAM 架构检查共 6/6 通过。Knowledge 在临时 PostgreSQL 上回归 30/30，修复后再通过冻结安装、构建、类型与依赖边界检查及上述跨栈联调。核对四份清单、六项操作、OpenAPI 和文档链接。Nexus.Architecture.Tests 由集成阶段统一执行，未计入本票结果。
