# 0012 来源修订与完整对账

## 变更背景

[联合评审 D 组](../../../ai/assistant/changes/0073-file-qa-approval.md)批准[工单 25](../../../../.scratch/ai-file-qa/issues/25-source-reconciliation.md)。单靠事件不能恢复漏发和启动前的历史状态。

## 变更内容与范围

复用 File 已批准范围接口和独立版本授权。增加真实多页、换版、删除还原及失权验收，复核 24 与 25 的架构约束并修正发现的问题。

## 不涉及范围

不开放企业资料、生产部署、全量统计或完整知识库检索。不变更已批准的 ADR 或原版删除语义。

## 影响分析

沿用隔离单租户与公开契约。Assistant / Knowledge.Sync 下 Knowledge.Reconcile 独立发布、启用和分配 SourceScope Edit 同名用途的 scopeId、revision、members 读写权限，File 仍按独立索引机器核验。无新跨栈依赖。按批准的任务、消息及真实 HTTP 入口检查重启、缺页和撤权，运行受影响构建、静态与架构检查。

## 最终实施结果

沿用 [File 范围读取](../source-events.md#权威读取)接口、配置和权限清单。仅扩展隔离测试资料装配和联调，未修改 File 生产代码。真实 File 中有 101 个获准文件，第二页响应不可用后受影响范围暂停，完整重读后恢复。页间换版时 File 返回 409。另以用户当前 QA 资格和独立索引机读取核实原版，未获准新版不可读。删除后退出，还原或重新授权后重新按规则判断。

2026-12-27 在含 24 的 7b64a745 基线上构建受影响 .NET 工程。开启 NEXUS_NODE_FILE_ACCESS=1 执行 [SourceEventTests 与 IAM 架构检查](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#file-来源事件与增量消费)共 6/6，通过第 24、25 票共用的 Nexus.Architecture.Tests 183/183。使用真实 AuthServer、IAM、网关、File、Worker、Node、PostgreSQL、Redis 与 RabbitMQ，服务间 HTTP 通过 TestServer 转交。未验证生产网络 TLS、企业资料或完整 Phase 2。

Node 24.19.0、pnpm 10.33.4 冻结安装，Knowledge 构建、类型检查及工作区依赖边界检查通过。在含 07 的 fc19136f 基线上启用临时 PostgreSQL 16 与本地页区解析，Knowledge 回归 30/30，无跳过。07 仅补充其他测试和文档，本票未配置其新增的可选测试钩子。核对两项默认关闭的 KnowledgeSync 操作、字段权限、文档路径及链接。仅限隔离 T12 来源同步专项。
