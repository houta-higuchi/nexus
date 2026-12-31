# 0080 来源修订与完整对账

## 变更背景

[联合评审 D 组](../../../ai/assistant/changes/0073-file-qa-approval.md)批准[工单 25](../../../../.scratch/ai-file-qa/issues/25-source-reconciliation.md)。单靠事件不能恢复漏发和启动前的历史状态。

## 变更内容与范围

Knowledge 同步任务增加启动、缺口与定期全范围核对，持久暂停及代次保护，独立于指定版本读取。

## 不涉及范围

不开放企业资料、生产部署、全量统计或完整知识库检索。不变更已批准的 ADR 或原版删除语义。

## 影响分析

沿用隔离单租户与公开契约。Assistant / Knowledge.Sync 下 Knowledge.Reconcile 独立发布、启用和分配 SourceScope Edit 同名用途的 scopeId、revision、members 读写权限，File 仍按独立索引机器核验。无新跨栈依赖。按批准的任务、消息及真实 HTTP 入口检查重启、缺页和撤权，运行受影响构建、静态与架构检查。

## 最终实施结果

[Knowledge 订阅任务](../../knowledge/design.md#来源完整对账)增加 start、schedule 与受信 resolve。来源消费检测修订缺口和未恢复状态时另取对账决策。启动、定期和缺口均从首轮重查到末页后复核。PostgreSQL 迁移为已有范围补充规则和暂停标记，旧状态默认暂停。每轮先递增代次并保留旧成员，只有同代完整结果才能发布。读取前后核对双修订与代次，检索时逐版复核用户资格，返回双 ID。首次建账、删除还原、缺口、换版、失权和缺页恢复均已在真实隔离环境验证。退出成员不触发原版清理。

2026-12-27 在含 24 的 7b64a745 基线上构建受影响 .NET 工程。开启 NEXUS_NODE_FILE_ACCESS=1 执行 [SourceEventTests 与 IAM 架构检查](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#file-来源事件与增量消费)共 6/6，通过第 24、25 票共用的 Nexus.Architecture.Tests 183/183。使用真实 AuthServer、IAM、网关、File、Worker、Node、PostgreSQL、Redis 与 RabbitMQ，服务间 HTTP 通过 TestServer 转交。未验证生产网络 TLS、企业资料或完整 Phase 2。

Node 24.19.0、pnpm 10.33.4 冻结安装，Knowledge 构建、类型检查及工作区依赖边界检查通过。在含 07 的 fc19136f 基线上启用临时 PostgreSQL 16 与本地页区解析，Knowledge 回归 30/30，无跳过。07 仅补充其他测试和文档，本票未配置其新增的可选测试钩子。核对两项默认关闭的 KnowledgeSync 操作、字段权限、文档路径及链接。仅限隔离 T12 来源同步专项。
