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

已在永久删除事务内写入原租户和双 ID，数据库拒绝重用已删除标识。按[永久删除确认](../file-qa-online.md#永久删除确认)校验专用客户端、恢复与备份策略及本地清理范围。未确认或未知租户不返回 true。回退保留删除凭据。

[真实清理联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/DisclosureRetirementTests.cs) 1/1，无跳过。真实 File 上传同内容的两个文件，回收、回滚、恢复和永久删除后策略未确认均保留账本。双 ID 不符、范围外及错误受众均不能确认。两项恢复策略明确排除且同版永久删除后，仅清理范围内的一条，同 Blob 的另一文件保留。已核对授权模板、HTTP 路由、文档链接和实际 File 宿主构建。

File 迁移、永久删除后保留历史、并发删除与重上传 3/3 通过，无跳过。合入第 13 票后保留独立 Expand 授权，重建 AI API 与 IAM 集成工程。通用架构初测发现共用测试夹具的非显式属性，修正后复验 183/183，IAM 架构 5/5，均无跳过。真实浏览器和清理专机专项在合并前运行。未发布共享或生产环境。
