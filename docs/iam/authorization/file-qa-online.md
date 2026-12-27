# 在线问答委派

[联合约定](../../ai/assistant/file-qa-review.md)和[HTTP 契约](file-qa.draft.yaml)适用于本次隔离接入。独立发布者按应用当前基线发布 [Assistant / FileBridge](../../ai/assistant/file-bridge.json) 和 [File / FileRead](../../file/authorization/file-read.json)。先完成 FileCutover 2.0.0。仅在首次发布前明确启用 FileQa.DelegateQa、FileRead.Check、FileRead.Metadata 和 FileRead.Content。该路径不处理其他用途。

用户需要 Assistant.Access、FileQa.DelegateQa，以及目标操作的 File 角色功能、行和逐字段读取权。File 站点准入独立。调用方是归属 Assistant 的专用机器，使用独占角色，在 File 获得 File.Access、明确的 service 机器主体、操作功能、全局行和逐字段读取权。此角色不分配给人员、岗位或其他机器。角色功能分别为 QaCheck、QaMetadata、QaContent。对照 [File 的许可要求](../../file/authorization/file-qa-online.md)另授资源范围。

## 受信配置

在 Authorization:MachineExecutors 下设置独立的签发和目标执行器。仅配置 Application、Stage、FileQaProfile 和 Sha256，分别取 Assistant / service / issue 和 File / service / target。Sha256 为各自独立凭据的 SHA-256 十六进制摘要，凭据不得作为发布或站点执行器复用。

在 Authorization:FileQa:Bindings:online 设置如下键，值均由部署者固定。内网请求只能选择已登记绑定下的具体调用。

| 键 | 值 |
| --- | --- |
| Source、Target | 签发和目标执行器名称 |
| Mode、Purpose | delegated、qa |
| ClientId、RoleId | 专用机器客户端和独占角色 UUID |
| SourceRevision、TargetRevision | 两应用当前完整目录版本 |
| Operations | 问答用途允许的 FileRead 操作编码数组 |
| PreviewOperations | 可选，另行批准的预览操作数组，支持 FileRead.Lines、FileRead.Page |
| DownloadOperations | 可选，在线原件下载单独配置数组，仅 FileRead.Download |
| LifetimeSeconds | 1 到 60 秒，且不超过两份原凭据到期时间 |

IAM 通过认证中心核实 Assistant 登录令牌及面向 File 的机器令牌。只从验证成功的原令牌提取会话、客户端和有效期，使用[共享密钥环](task-identity.md#密钥与实例)的独立保护用途签发证明。证明不含登录令牌。目标重新检查实际受众、服务身份与令牌指纹、原会话、双方当前准入和授权，按操作、用途、调用号、版本及参数逐项核对。只返回当前分配，组织授权限本级，不将机器授权借给用户。强制条件无法解释时拒绝。

先备份并用 IAM 迁移宿主应用 FileQaCalls，升级全部节点后再配置执行器。共享表仅保存调用号、链路号、过期时刻及是否已用。签发时清理过期行。消费以原子条件更新为准，重复、过期或记录缺失拒绝，重试使用新调用号。按 DelegatedCallAllowed 与 DelegatedCallDenied 事件中的 chainId 关联两跳。回退前关闭签发与调用，保留密钥、审计和防重记录，禁止使用旧报告证明代替。

[反向在线委派](../../ai/assistant/file-launch.md)另设 File 到 Assistant 的 launch 绑定。仅限 File.Qa.Launch 到 FileQa.Issue。启动证明绑定 1～10 项互异的文件与版本组合及其顺序。逐跳核对调用实参、当前 File 会话、双方资格和 Assistant 受众，兑换时另验 Assistant 会话和本人范围。同一调用号的有效启动证明不能授权变更后的启动参数。目标复核发现此类差异时按 403 Operation 拒绝。凭据失效、证明过期或调用号失配仍按 401 Subject 拒绝。

## 另询最新版本

仅在隔离环境显式启用 [FileQa.Latest](../../ai/assistant/file-answer.md#另询最新版本) 与 [FileRead.Current](../../file/authorization/file-qa-online.md#另询最新版本)。在 online 的 Operations 中单列 FileRead.Current，用户和在线服务各自需要 QaCurrent、适用范围和全部元数据字段。任务执行器不授予该项。

Current 使用 FileQa.DelegateQa 签发，call 仅含 callId、purpose=qa、fileId、requireCurrent=true。仅 File 目标复核在请求顶层补充 resolvedVersionId，IAM 将此值纳入决策快照并回显。Check、Metadata、Content 的在线及任务委派均须明确绑定实际版本和 requireCurrent。两跳或任务回查中改动条件无法复用原证明。固定版不要求当前指针一致。

事件与快照并发签发时，仅将过期防重记录的清理移出可重复读授权事务。单独一次删除至多 100 条已过期记录，跳过已加锁的行。有效 60 秒内的记录不删除，过期即使尚未清理也不得消费。签发、审计与按调用链一次性消费仍使用原来的授权事务。

## 指定版问答

[本人问答](../../ai/assistant/file-answer.md)另需按 FileQa 完整基线独立核对使用者的全局 self 分配、当前目录和清单字段。网关只识别用户 HTTP 操作。service / site 执行器的 Operations 另行列出当前允许的内部操作。Parse、Tool、Retrieve、Expand、Model、Publish 逐项按本次登录主体决策，不得走网关或作为机器任务。Assistant 仅在指定部署启用，File 委派和原有启动不授予上述权限。

FileQa.Expand 仅供在同一条目中补充邻段。它与 Retrieve 独立授权，默认关闭，实际补全还须复查所有选定版本的 FileRead.Check。按本次决策的 ApiAllowed 与 ApiDenied 审计核对申请和撤权。

### 本人文件历史搜索

在 [Assistant / FileQa](../../ai/assistant/file-qa.json) 完整清单中单独启用 FileQa.Search，登记到 service / site 的 Operations。网关和目标服务分别核验 GET /api/ai/file-qa/conversations，使用者须在同一全局角色中取得 Assistant.FileQa.Search、QaConversation 的 Read / search 和 self。title 需 plain 和 filter，text 只允许 filter 且保持 hidden，pinned 与 updatedAt 需 plain 和 sort，conversationId、snippet、archived、branch 需 plain。缺少任一项均拒绝。核对 ApiAllowed 和 ApiDenied 审计。回退停用该操作并撤回独立功能。

[文件搜索](../../ai/assistant/file-answer.md#文件历史和撤权)不授予打开历史、快照、事件、引用、预览或下载的权限。每次搜索还须取得当前在线委派及所选各版 FileRead.Check。旧个人会话的 History 和 Personal 与本入口隔离。

### 指定版回答派生

在 Assistant 的 FileQa 完整清单和 service / site 执行器 Operations 逐项登记 FileQa.Regenerate 和 FileQa.Reanalyze。前者申请 QaConversation 的 Create / reuse，后者申请 Create / analyze。两项均默认关闭，仅由本人角色独立取得对应 Assistant.FileQa 功能、self 范围、parentMessageId 写权及 runId、inputMessageId 明文读取权。POST messages 按 JSON 的 intent 区分，最大 65536 字节，网关和服务分别复核。

[重新生成与重新分析](../../ai/assistant/file-answer.md#重新生成与重新分析)复用当前用户在线委派、Metadata、Check 及独立模型与发布授权。重新分析另核 Tool、Retrieve 和必要的 Expand。两项均不授予普通提问、个人历史、业务工具、机器或任务权限。页面另查 Events 和 RunRead。撤回某项派生功能时，网关拒绝且服务直调亦拒绝。回退按当前基线停用新增操作并撤销对应角色授权，保留既有执行及计量记录。

### 原文计量

在隔离 Assistant 站点的 service / site 执行器 Operations 另行列出 FileQa.Meter。按[完整清单](../../ai/assistant/file-qa.json)独立启用并授予人员角色同名功能、Disclosure 的 self 范围、positions 和 count 的 plain 与 write。仅供服务按本人已采纳的原文位置计量。网关不提供计量路由。FileQa.Evidence 另需核对 excerpt 的 plain 权。撤销计量后，后续交付仅保留获准事实与定位，未结预占继续保留。见[摘录配置与限制](../../ai/assistant/file-answer.md#原文摘录)。

## 披露记录清理

[本人普通或临时会话删除](../../ai/assistant/file-answer.md)沿用站点用户，网关与服务分别核实 FileQa.Delete。site 执行器单列该操作。只授予 Assistant.FileQa.Delete、QaConversation 的 self 范围，无可读字段。删除不授权机器使用账本。

[Assistant FileJobs](../../ai/assistant/file-jobs.json)、[Assistant FileQa](../../ai/assistant/file-qa.json)与 [FileRead](../../file/authorization/file-read.json) 的清理入口默认关闭。由各自发布者核对当前基线、覆盖和角色，提交完整清单。独立注册归属 Assistant 的 service 客户端，Authorization:FileQa:Retirement:ClientId 与 [File 清理范围](../../file/authorization/file-qa-online.md#永久删除确认)一致。使用独占机器角色，分别授予应用准入，仅全局 all 和列出的 plain 字段，不授予索引或用户读取。

| 应用 | 操作 | 功能与用途 | Authorization:MachineExecutors 的独立绑定 |
| --- | --- | --- | --- |
| Assistant | FileQa.Cleanup | 同名任务，无资源用途 | Stage=task，TaskApi=FileQa.Cleanup |
| Assistant | FileQa.Retire | 同名功能与用途，Disclosure Delete，仅 fileId、versionId | Stage=task，FileQaProfile=taskData，Admission=FileQa.Cleanup，Operations 仅此项 |
| File | FileRead.Retirement | ConfirmRetirement，RetiredVersion Read / retention，仅 fileId、versionId、retired | Stage=service，FileQaProfile=machine，Operations 仅此项 |

每个执行器单列 Application、ClientId 和专用 Sha256，禁止复用发布、站点、委派或索引凭据。Assistant 任务准入与内部操作使用同一 taskId 和 Assistant 受众机器身份，目标读取另取 File 受众令牌。清理前再次核权。MachineAllowed、MachineDenied 记录各次决策。File 以 decisionId 关联确认结果。

## 在线行预览

[助手引用](../../ai/assistant/file-answer.md#原版行预览)由用户网关与 service / site 执行器分别复核 FileQa.Preview。仅当独立发布者按完整基线确认启用 FileQa.DelegatePreview、FileRead.Lines 时，才可在既有 online 绑定中按上表配置 PreviewOperations。用户需单独获 FileQa.DelegatePreview。用户和在线机器的 File 角色分别获 PreviewLines、适用范围和 lines 字段。另在 [File 授予版本许可](../../file/authorization/file-qa-online.md#受控行预览)。

IAM 在签发和 File 目标复核时都检查专属映射及本次授权。Call 固定 purpose=preview、callId、fileId、versionId、first 和 last。使用独立预览来源和目标操作，不接收 requireCurrent、taskId 或页码，问答和下载资格不产生预览许可。用 chainId 核对两跳审计。

## 在线原件下载

[助手下载](../../ai/assistant/file-answer.md#原版下载)需要用户网关与 service / site 执行器分别核验 FileQa.Download。单独核准 FileQa.DelegateDownload、FileRead.Download，并在 online 绑定显式配置 DownloadOperations。人员角色需 FileQa.DelegateDownload，用户和在线服务分别需要 OriginalDownload、适用范围与 fileName、content 明文权限。另由 [File 授予版本许可](../../file/authorization/file-qa-online.md#同版原件下载)。不向任务或索引开放。

签发和目标复核使用同一来源和目标映射。Call 只含 callId、fileId、versionId 和 purpose=download，不允许 requireCurrent、位置或任务号。用 chainId、callId 及不同 decisionId 核对 DelegatedCallAllowed。两跳之间撤销机器下载功能时，目标复核记为 DelegatedCallDenied。IAM 允许后仍需 File 本地授权。

## 在线页面预览

沿用 [FileQa.Preview](../../ai/assistant/file-answer.md#原版单页预览) 的本人操作和 FileQa.DelegatePreview，明确审核新增的 pageImage 字段。按应用当前基线发布[完整 FileRead 清单](../../file/authorization/file-read.json)并单独批准 FileRead.Page，默认关闭。仅 online 的 PreviewOperations 可增加该操作，用户和服务各需 PreviewPage、FileVersion Read / preview 的 pageImage 字段和[版本许可](../../file/authorization/file-qa-online.md#受控单页预览)。页面资格、行资格和下载资格独立。不得向任务机器授予任何预览能力。

签发及目标复核时 Call 仅允许 callId、fileId、versionId、purpose=preview 和一个从 1 开始的整数 page。实际页数由 File 核对。任一步授权、实参或绑定无法确认时拒绝。按同一 chainId 核对两跳 DelegatedCallAllowed，撤权后检查 DelegatedCallDenied。

## 隔离重排的任务用途

FileQa.Rerank 在 [Assistant 清单](../../ai/assistant/file-qa.json)中默认关闭，无 HTTP 路由，仅供[隔离任务](../../ai/assistant/file-jobs.md#隔离任务重排)。独立发布者在隔离目录首次发布完整清单时逐项启用。taskData 执行器须明确列出这一操作，重新验证 FileQa.Run 任务关系、当前发起人、应用准入、独立同名功能与本人 QaConversation 的 Read 范围，以及 scope、candidates、context 三个字段。普通站点和网关不接受此操作。该决策不替代 File 的许可复核，也不授予模型推理权。
