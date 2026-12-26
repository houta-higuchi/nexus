# 跨会话披露记录生命周期

## 变更背景

按[联合评审 C 组](../../../ai/assistant/changes/0073-file-qa-approval.md)实施[第 19 票](../../../../.scratch/ai-file-qa/issues/19-disclosure-lifecycle.md)。删除会话或失去资料访问权不能重置同一版本的原文额度。

## 变更内容与变更范围

Assistant 按租户、用户与文件版本复验跨会话计量、会话删除和隔离。File 在永久删除事务内登记凭据，按可信清理范围、备份恢复策略和双 ID 经 POST /internal/file/version-retirements/check 确认。IAM 为 FileRead.Retirement、FileQa.Cleanup 和 FileQa.Retire 分别登记并核验独立机器用途，助手只清理已确认版本。更新契约、测试和文档。

## 不涉及范围

不改变会话、审计、记忆的其他保留规则，不把退出知识库、404、撤权、索引重建、回收站或 Blob 状态当作清理依据。不开放企业资料，不发布到共享或生产环境。

## 影响分析

沿用隔离 PostgreSQL、[公开契约](../../../ai/assistant/file-qa-review.md)和机器令牌，无新增模块间实现引用。内部入口和任务默认关闭，分别核对发布基线、应用准入、机器专用角色、全局范围、字段及执行器绑定。先迁移 File 再配置清理，回退停任务并保留账本与凭据。按规格在 Assistant 持久接口验证并发、隔离和生命周期，真实 IAM、File 及助手验证清理任务与授权，静态核对最小字段及清单并构建受影响工程。

## 最终实施结果

已将 FileQa.Delete 接入本人普通和临时会话，检查来源后锁定本人绑定，活跃任务或未发布的执行不允许删除。删除标记阻止再次打开、重新兑换及读取既有结果。独立账本保留原始位置与未结预占，清理由受信任务宿主按[清理协议](../file-answer.md#披露记录清理)启动。无外部传入的候选版本，不存储摘录正文或授权结果。

- Unit Test、Integration Test 通过。Assistant Core 29/29，File Access 15/15，AI API 文件专项 24/24，无跳过。[双连接](../../../../nodejs/modules/assistant/core/test/disclosure-lifecycle.test.mjs)验证重叠位置、重启后重连、主体和版本隔离、并发清理。[隔离解析与索引](../../../../nodejs/services/ai-api/test/disclosure-rebuild.test.mjs)在 PostgreSQL 与 pgvector 实际重新解析、构建并激活新索引代次，换行归一后复用原位置，原文行序变化后停止摘录。索引样本独立使用受控向量，指定版问答未写共享索引。
- [真实浏览器](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileDisclosureBrowserTests.cs) 1/1，无跳过。隔离测试沿用第 11 票工作树的四个站点构建产物。撤销计量后仅返回事实，再授、回收还原和重新建会话不重置额度。非本人删除 404，本人删除 204，旧 Run 不可读。普通会话删除经真实 SSO，临时会话结束经相同持久用例验证。
- [清理专机](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/DisclosureRetirementTests.cs)联调 1/1，无跳过。真实 File 确认后清理一条，重复执行零条。Static Analysis、Build Verification 已通过 Node 三包类型检查、依赖检查、构建、清单、账本列与文档链接核对。

File 迁移、永久删除后保留历史、并发删除与重上传 3/3 通过，无跳过。合入第 13 票后保留独立 Expand 授权，重建 AI API 与 IAM 集成工程。通用架构初测发现共用测试夹具的非显式属性，修正后复验 183/183，IAM 架构 5/5，均无跳过。真实浏览器和清理专机专项在合并前运行。未发布共享或生产环境。
