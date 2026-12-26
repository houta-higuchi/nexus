# 另询最新版本与换版保护

## 变更背景

按[0073 批准范围](../../../ai/assistant/changes/0073-file-qa-approval.md)实施[工单 12](../../../../.scratch/ai-file-qa/issues/12-latest-version.md)，避免等待或交付期间把过期结果当作最新版本。

## 变更内容与范围

IAM 站点决策、委派签发与目标复核接入[联合契约](../../../ai/assistant/file-qa-review.md)中的 FileQa.Latest、FileRead.Current 和 requireCurrent。用户显式选择原范围内一份文件，新会话独立绑定获准版本。复用指定版等待，读取、模型外发和首次交付前核对条件。

## 不涉及范围

不自动追版，不改原会话，不接入企业资料、生产环境、其他格式或知识库同步。

## 影响分析

按[在线委派](../file-qa-online.md#另询最新版本)独立登记 Assistant.FileQa.Latest 及 File 的 QaCurrent。用户、在线客户端均要显式获准，读取条件进入证明，目标解析的版本进入决策快照。无 IAM 数据迁移。

清单默认关闭，隔离验收单独授权。沿用在线和代用户委派，Current 只给在线委派，File 解析指针并向 IAM 补充 resolvedVersionId。无法确认时隐藏，无跨模块实现依赖。

## 联调补充范围

另选固定 V4 时并发读取事件和快照，一次快照请求返回 503。通过 PostgreSQL 16 的两个可重复读事务复现并发清理过期 FileQaCalls 导致的 40001。补充 IAM 防重仓储的并发签发测试，将过期清理与授权快照分离。签发、审计和原子消费仍受原委派事务、有效期与调用链约束。无新权限、无数据库迁移，不重试旧授权。

## 最终实施结果

在 68d57d01 上登记默认关闭的 FileQa.Latest 和 FileRead.Current。仅隔离测试授予用户与在线调用方所需许可。任务委派继续绑定原版本和当前版条件，不允许解析新版。授权决策对目标解析的版本做精确回显，未改变持久化结构。

并发签发的两个可重复读授权快照都看见同一条过期记录，先提交的删除使后一个清理抛出 PostgreSQL 40001。旧仓储在真实 PostgreSQL 16 和 ABP 模块中复现 IssueAsync 的 InvalidOperationException，委派端点将其映射为 503。原浏览器失败只观察到 503，未保留可逐条关联的原始数据库异常。现在仅当有过期记录时，在独立工作单元中按过期时间删除最多 100 条并跳过锁定行。签发及审计仍在原可重复读事务中完成，没有旧许可回退。相同的[仓储回归](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Bootstrap/DatabaseConstraintTests.cs) 1/1 通过。两次签发都能独立消费，仍拒绝重复标识、错链、过期和重复消费。

[真实浏览器测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileLatestBrowserTests.cs) 1/1 通过。移除在线 QaCurrent 后，另询、过期快照、历史及事件均只返回 404 和通用错误信息。移除决策中的 resolvedVersionId 后停止，返回 503。撤销用户另询操作后，网关返回 403 且未到达助手，服务直调也返回 403，审计记录允许和拒绝。受影响 .NET 工程构建、IAM 架构 5/5、通用架构 183/183 与清单检查通过。限隔离环境，未发布或启用生产授权。
