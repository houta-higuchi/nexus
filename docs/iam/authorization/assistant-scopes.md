# 本人附件与受控目录统计授权

适用[联合评审 A、B](../../ai/assistant/remaining-review.md)的单租户隔离部署。两组可独立启用。仅使用合成资料，不发布到共享环境。参见 [IAM OpenAPI](assistant-scopes.yaml) 和[接入流程](integration.md)。

## 发布和映射

按各应用当前完整目录修订提交完整模块，独立发布者各自仅绑定一对应用和模块。首次发布前逐项核准启用、既有覆盖与角色影响。模板默认全部关闭。启用时只变更选定 API 的 enabled 和本次 baseRevision。File 先完成 FileCutover 2.0.0。IAM 嵌入批准的模板，核对当前资源、所需 API 有效定义和强制条件。业务服务仍须逐个核对每份分配并执行本地资源限制。

| 应用与模块 | 清单 | 执行器 |
| --- | --- | --- |
| Assistant / Attachment | [本人会话](../../ai/assistant/attachment.json) | 用户入口、内部处理、Run、VerifyTask 和 Purge |
| Assistant / Statistics | [统计](../../ai/assistant/statistics.json) | 用户入口、Resolve、Compute 和 Deliver |
| File / FileAttachment | [本人附件](../../file/authorization/file-attachment.json) | 仅委派及独立 Expire |
| File / FileStatistics | [稳定清单](../../file/authorization/file-statistics.json) | 仅在线委派及独立 Expire |

每项 API、operation、功能同名。人员需全局 Assistant.Access、相应 Assistant 功能和 self，另需对应 File 角色、行列及 File 本地许可。仅受托使用 File 时无须增授 File 站点准入。在线服务和 Worker 均归属 Assistant，使用独立 service 客户端和独占机器角色，分别授权 File.Access、限定的操作功能及 all 行。机器角色不能分给人员或另一个客户端。每份 File 人员分配仅匹配同角色、同授权组织的本地许可。全局仅匹配全局。机器和用户逐方、逐项核对，禁止跨分配拼接字段能力。

按角色的 contributions 设置行范围，按清单 fieldCeiling 设置 reads、writes 和 queries。hidden 仅可取得单列的其他能力。上传和提问要写权。目录和类型要 filter，fileId 要 sort，命中和总数要 aggregate，设备要 filter，温度及计算结果要 aggregate。未登记字段或导出均不开放。任务准入的空 uses 不授数据权。

## 请求和逐跳复核

使用单租户独立的认证中心、数据库与密钥环。按[任务密钥配置](task-identity.md#密钥与实例)提供全部 IAM 实例一致的保护用途，先应用 FileQaCalls 迁移。每个受信身份均经 HTTPS 使用独立凭据。请求禁止 Cookie、附加身份头、重复或未知字段。用户入口走 Assistant 网关和站点两次决策，直调也须站点决策。网关只加载 HTTP 路由，按方法与实参匹配，剥离外部证明。上传 Base64 JSON 包络上限 1,500,000 字节，各目标还须独立校验解码后 1 至 1,048,576 字节。

站点向对应 decisions 发送 service / user、entry、唯一能力和用户令牌作为 X-Nexus-Subject-Proof。Attachment 使用 privateAttachmentAssignment，Statistics 使用 statisticsAssignment。仅批准的 HTTP 操作和本地处理可以使用站点执行器。签发向同组 delegations 传 source、target、call。Authorization 为独立签发执行器 Bearer，X-Nexus-Subject-Proof 为 File 受众的机器令牌，X-Nexus-Upstream-Proof 为 Assistant 用户令牌或任务关系。响应 X-Nexus-Delegation-Proof 只交给本次目标。

Assistant 向 File 发送机器 Bearer、X-Nexus-Upstream-Proof 短证明、X-Nexus-Call-Id，任务另发 X-Nexus-Task-Id。仅附件 Check 另发 X-Nexus-Purpose。不得转发用户令牌。File 按实际请求重建 call，使用独立目标执行器调用同组 decisions，X-Nexus-Subject-Proof 为同一机器令牌，X-Nexus-Upstream-Proof 为短证明。IAM 核对凭据、原会话或任务关系、实际参数、受众、操作和当前许可。签发和消费均限制到原凭据有效期，最长 60 秒。防重表按调用号原子消费。重试业务请求须换新调用号。

| 来源 | 目标 | call.purpose 与 callId 以外的字段 |
| --- | --- | --- |
| Attachment.Upload | FileAttachment.Create | upload，requestId、fileName、length、sha256 |
| Attachment.Reuse、Ask、History、Result、Cancel、Replay、Preview、Download | FileAttachment.Check | 依次为 reuse、qa、history、result、cancel、replay、preview、download，均传 fileId、versionId。分配的用途是 check，File 再按实际用途核对双方本地许可 |
| Attachment.Ask | FileAttachment.Content | qa，fileId、versionId |
| Attachment.Preview | FileAttachment.Lines | preview，fileId、versionId、first、last |
| Attachment.Download | FileAttachment.Original | download，fileId、versionId |
| Attachment.Run | FileAttachment.Check、Content | qa，fileId、versionId、taskId。仅 onBehalfTask |
| Statistics.Temperature | FileStatistics.Freeze | statistics，requestId、scopeId、sourceRevision、directoryIds、ruleId |
| Statistics.Temperature | FileStatistics.Page、Input、Check | statistics，均传 id。Page 加 offset，Input 加 fileId、versionId |

## 隔离配置

在 Authorization:MachineExecutors 下为每个执行器配置 Application、Stage、独立凭据的 Sha256。网关沿用 Assistant / gateway / UserHttp=true，配置受信上游、当前修订和专用 GatewayCredential。其余执行器不共用网关凭据。下表中的 Profile 键按组分别写成 AttachmentProfile 或 StatisticsProfile。

| 用途 | 应用和阶段 | 其余键 |
| --- | --- | --- |
| 站点 | Assistant / service | Profile=site，Operations 明确允许的用户与内部操作编码数组 |
| 委派签发 | Assistant / service | Profile=issue，各机器独立 |
| 目标复核 | File / service | Profile=target，各机器独立 |
| 任务回查 | Assistant / service | AttachmentProfile=machine，ClientId 为回查专机，Operations 仅 Attachment.VerifyTask |
| 任务处理 | Assistant / task | AttachmentProfile=taskData，Admission=Attachment.Run，Worker 为任务执行器名称，Operations 仅允许的 Parse、Retrieve、Rerank、Model、Publish、Meter 完整操作编码 |

在 Authorization:Attachment:Bindings:online 或 Authorization:Statistics:Bindings:online 下配置 Source、Target（两执行器名称）、Mode=delegated、ClientId、RoleId、SourceRevision、TargetRevision、LifetimeSeconds（1 至 60）、Operations（目标操作编码数组）。Attachment 另配独立 worker 绑定，Mode=onBehalfTask，Operations 限 FileAttachment.Check、FileAttachment.Content，另填 Submit、Worker。来源与目标修订分别是 Assistant 和 File 当前完整目录修订。

Attachment.Run 使用[任务准入](task-identity.md)的提交和执行执行器，按 POST /authorization/v1/decisions 取得并重新核对发起关系。本地任务处理以该关系作 X-Nexus-Subject-Proof，stage=task、mode=onBehalfTask、顶层 taskId。委派的两跳均由 IAM 回查 POST /internal/ai/private-attachment-tasks/{taskId}/verify，正文仅含 actorId、clientId、target、call。Authorization:Attachment:Verification 绑定 Origin（Assistant HTTPS 根地址）、ClientId、Secret 和 RoleId。回查专机归属 IAM，独享仅含 Attachment.VerifyTask、全局 all 和 Assistant.Access 的角色。仅 204 匹配，404 拒绝，其他响应视为不可用。

清理任务各用归属目标应用的独立 service 客户端、仅含清理功能的独占机器角色和机器任务执行器，Stage=task，ClientId 与 TaskApi 分别限定清理专机和 Attachment.Purge、FileAttachment.Expire 或 FileStatistics.Expire 的单项，使用目标应用受众，仅处理可信到期记录。不得使用委派或索引凭据。

通过 ApiAllowed、ApiDenied、TaskAllowed、TaskDenied、DelegatedCallAllowed、DelegatedCallDenied 和 MachineAllowed、MachineDenied 复核授权。按 chainId、callId 和决策号关联两跳与业务结果。证明或主体无法认证时无获准决策。审计不含正文、凭据或证明。回退先关闭对应的用户入口、提交及调度，撤回绑定和授权，保留防重、必要清理、审计与未结任务所需密钥。
