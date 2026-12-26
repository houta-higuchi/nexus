# 0077 File 来源变更通知与增量消费

## 变更背景

[联合评审 D 组](../../../ai/assistant/changes/0073-file-qa-approval.md)批准[工单 24](../../../../.scratch/ai-file-qa/issues/24-source-events.md)隔离实施。现有合成来源通知不足以验证真实事务和撤权。

## 变更内容与范围

Knowledge 按可信订阅消费 RabbitMQ，使用索引专机重读范围，原子更新候选成员并持久去重。沿用 [05 的机器权限](../../../file/authorization/index-machine.md)，严格限隔离单租户批准订阅。

## 不涉及范围

不开放企业资料、共享检索、统计、目录标签管理或用户访问。首次、缺口与定期对账另属 25。保留已批准 ADR。

## 影响分析

按[联合契约](../../../ai/assistant/file-qa-review.md)经公开 HTTP 与 RabbitMQ 连接。新增 FileSource、FileSourceJobs、KnowledgeJobs、KnowledgeSync 清单默认关闭，需独立发布、启用、授予专机、行和字段。验证入口为真实 File、IAM HTTP、任务执行与 RabbitMQ 投递，覆盖事务回滚、失败重试、重启、乱序、撤权和持久成员。另做工程构建、清单与模块边界检查。

## 最终实施结果

[来源消费](../../knowledge/design.md#隔离来源事件消费)按绑定交换机及路由接收，使用 amqplib、独立任务机和 05 的索引令牌。对完整范围复用现有成员规则，适配不可见当前版。Knowledge 在本模块 PostgreSQL 持久化成员、代次与事件去重键。默认不接入用户检索。

[真实隔离联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#file-来源事件与增量消费)覆盖 AuthServer、IAM、File、网关与 Worker。测试仅限隔离合成资料，不证明真实网络 TLS、生产部署、T10 整体或 T12 完整对账。

新增 amqplib 0.10.9 与开发依赖 @types/amqplib 0.10.7。真实验收发现 PostgreSQL 列名与保留字冲突，改用 authorization_version。拒收后立即断开连接可能留下未处理的旧消息，现等待消息通道关闭后再断开连接。复验确认错误路由和跨租户消息未触发授权，队列未残留。撤权后的消费失败不确认，恢复授权后重投成功。新进程对重复和乱序事件核对持久化成员，未获准的新版本不替代当前版。

2026-12-27 在含 06 的集成基线上验证。Knowledge 使用独立 PostgreSQL 和 RabbitMQ，Node 通过匿名管道连接各 TestServer。受影响的 .NET 工程构建及开启 NEXUS_NODE_FILE_ACCESS=1 的 SourceEventTests 与 IAM 架构检查共 6/6 通过。Knowledge 在临时 PostgreSQL 上回归 30/30，修复后再通过冻结安装、构建、类型与依赖边界检查及上述跨栈联调。核对四份清单、六项操作、OpenAPI 和文档链接。Nexus.Architecture.Tests 由集成阶段统一执行，未计入本票结果。
