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

待验证。
