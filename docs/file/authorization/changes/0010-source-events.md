# 0010 File 来源变更通知与增量消费

## 变更背景

[联合评审 D 组](../../../ai/assistant/changes/0073-file-qa-approval.md)批准[工单 24](../../../../.scratch/ai-file-qa/issues/24-source-events.md)隔离实施。现有合成来源通知不足以验证真实事务和撤权。

## 变更内容与范围

在 PostgreSQL 事务保存范围修订和待发事件。独立任务投递 RabbitMQ，提供索引专机受控读取。沿用 [05 的机器权限](../../../file/authorization/index-machine.md)，严格限隔离单租户批准订阅。

## 不涉及范围

不开放企业资料、共享检索、统计、目录标签管理或用户访问。首次、缺口与定期对账另属 25。保留已批准 ADR。

## 影响分析

按[联合契约](../../../ai/assistant/file-qa-review.md)经公开 HTTP 与 RabbitMQ 连接。新增 FileSource、FileSourceJobs、KnowledgeJobs、KnowledgeSync 清单默认关闭，需独立发布、启用、授予专机、行和字段。验证入口为真实 File、IAM HTTP、任务执行与 RabbitMQ 投递，覆盖事务回滚、失败重试、重启、乱序、撤权和持久成员。另做工程构建、清单与模块边界检查。

## 最终实施结果

[来源协议](../source-events.md)限定一套单租户隔离目录，应用契约按订阅校验可信租户和客户端。PostgreSQL 触发器同事务写入连续修订和待发通知，默认没有订阅。Worker 用 RabbitMQ.Client 的 mandatory、持久消息和逐条确认，只有确认成功后才清除待发记录。范围读取按获准版本过滤后分页，不泄漏当前未获准的版本。

[真实隔离联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#file-来源事件与增量消费)覆盖 AuthServer、IAM、File、网关与 Worker。测试仅限隔离合成资料，不证明真实网络 TLS、生产部署、T10 整体或 T12 完整对账。

为同时要求路由命中和发布确认，Worker 在 ISourceTransport 适配器使用 RabbitMQ.Client。没有改动通用消息总线。验收在切换前通过原 File HTTP 路径准备文件、目录、标签和删除还原，切换后经真实网关管理许可、直调受控范围。切换后的新版本由隔离 File 夹具在事务中发布，没有重开已停用的追加入口。核对九类事件、回滚、停机未发、发布宿主重建后送达及最终撤权。

2026-12-27 在含 06 的集成基线上验证。受影响的 .NET 工程构建及开启 NEXUS_NODE_FILE_ACCESS=1 的 SourceEventTests 与 IAM 架构检查共 6/6 通过。Knowledge 在临时 PostgreSQL 上回归 30/30，修复后再通过冻结安装、构建、类型与依赖边界检查及上述跨栈联调。核对四份清单、六项操作、OpenAPI 和文档链接。Nexus.Architecture.Tests 由集成阶段统一执行，未计入本票结果。
