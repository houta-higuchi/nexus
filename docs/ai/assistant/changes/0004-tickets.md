# 0004 发布企业 AI 助手实施工单

## 变更背景

用户已批准将[开发规格](../../../../.scratch/ai-assistant/spec.md)按六个阶段拆分为 47 张工单，并确认阶段顺序与直接阻塞关系分别管理。

## 变更内容

按照[本地任务规范](../../../agents/issue-tracker.md)逐张发布。每张标记 ready-for-agent，记录直接前置编号、用户可观察结果、故事与验收编号、边界和自动化验收条件。外部能力按名称单列，避免与同号的本功能工单混淆。

## 变更范围

仅新增本记录和企业 AI 助手的本地实施工单。编号 01～06 对应 Phase 0，07～16 对应 Phase 1，17～32 对应 Phase 2，33～39 对应 Phase 3，40～43 对应 Phase 4，44～47 对应 Phase 5。

## 不涉及范围

不修改父规格、历史记录、已批准 ADR、IAM 或 File 工单。不创建远程 Issue，不开始工程实现，不包含报告文件生成、LangGraph 或多 Agent 调度。

## 影响分析

本次仅落实排期与验收边界，不引入运行时依赖。可并行开展的原型限用合成资料。真实联调依赖 IAM 与 File 提供的公开能力，受阻时按[验收计划](../tasks.md)记录 BLOCKED，不能用替身验收替代。

## 最终实施结果

已发布 [47 张本地工单](../../../../.scratch/ai-assistant/issues/)，共 143 条待执行的自动化验收条件。可并行启动 [01 最小宿主](../../../../.scratch/ai-assistant/issues/01-minimal-host.md)、[05 文档解析与中文检索实验](../../../../.scratch/ai-assistant/issues/05-document-retrieval-probe.md)和 [06 隔离计算实验](../../../../.scratch/ai-assistant/issues/06-offline-runner-probe.md)。[32 文件问答回归](../../../../.scratch/ai-assistant/issues/32-file-qa-milestone.md)验证首个正式里程碑。

Static Analysis 通过。逐张核对文件名、状态、直接前置、阶段、验收类型与讨论入口。编号连续，依赖无环且无冗余传递边。80 条故事和 25 项验收均有对应工单，17、18、25、30、40 已单列外部前置条件。父规格内容未变。本次验证仅覆盖工单发布，未执行工程构建或功能测试。
