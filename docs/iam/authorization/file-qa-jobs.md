# 代用户任务的文件委派

[联合评审](../../ai/assistant/file-qa-review.md)的任务路径复用[任务发起关系](task-identity.md)和[在线委派](file-qa-online.md)的防重记录，只在隔离环境授权。跨服务协议见 [IAM](file-qa.draft.yaml)、[File](../../file/authorization/file-qa.draft.yaml) 和 [Assistant](../../ai/assistant/file-qa.draft.yaml)。

## 入口与清单

独立发布者按当前基线依次发布 [FileJobs](../../ai/assistant/file-jobs.json)、[FileQa](../../ai/assistant/file-qa.json)，按在线交付依赖发布 FileBridge、FileRead 和 FileGrants。模板默认关闭。首次发布前明确启用本次操作并核对覆盖、角色影响及各端目录修订。用户需全局 Assistant.Access、RunFileQa、目标 File 操作及行和字段权限。取回处理结果另需在线委派权限。无需为发起人补授 File 站点准入。

1. POST /authorization/v1/decisions 沿用 submit 和 worker 配对，应用 Assistant，TaskApi 为 FileQa.Run，operation 同名。提交为 service/user，执行为 task/onBehalfTask。只做准入，不返回数据计划。发起关系使用同一 IAM 共享密钥环。
2. POST /authorization/v1/file-qa-delegations 与 POST /authorization/v1/file-qa-decisions 复用在线的请求结构，改用 onBehalfTask。前者 source 固定为 Assistant 的 FileQa.Run，X-Nexus-Upstream-Proof 传发起关系，后者传短期单次证明。两跳都按 File 受众机器令牌、当前用户及服务资格、call.taskId 和登记实参复核。签发与目标复核在开启数据库事务前分别回查一次 Assistant，不要求发起会话在线。签发不能代替 File 的独立复核。
3. 回查专机归属 IAM，经 POST /connect/token 使用 client_credentials 请求单一 Assistant 受众。Assistant 以自己独立的机器执行器和该令牌调用 POST /authorization/v1/file-qa-decisions，stage=service、mode=machine，仅允许 FileQa.VerifyTask，不触发进一步回查。专机需要 Assistant.Access、独占的 service 机器角色及显式全局核对用途。未知、失配、过期、任务取消或超时均拒绝。

## 受信配置

- 在 Authorization:MachineExecutors 中为 submit、worker、委派签发、File 目标复核和 Assistant 回查入口分别配置独立高熵凭据的 Sha256。签发与目标使用 issue、target。回查入口为 Application=Assistant、Stage=service、FileQaProfile=machine，ClientId 绑定 IAM 回查专机，Operations 仅含 FileQa.VerifyTask。
- 在 Authorization:FileQa:Bindings:worker 按[在线字段](file-qa-online.md)配置，Mode=onBehalfTask，Purpose=qa，Submit 和 Worker 分别绑定发起和执行准入执行器名称。Source、Target、ClientId、RoleId 均与在线分离。Operations 限 FileRead.Check、FileRead.Metadata、FileRead.Content 中已启用项。有效期至多 60 秒且不超过 File 受众令牌。
- 在 Authorization:FileQa:Verification 配置 Assistant 的 HTTPS 根地址 Origin、IAM 专机 ClientId、Secret 和独占 RoleId。禁重定向、Cookie、敏感日志与自动重试。回退前停止新发起和调度，撤销绑定，保留未结任务所需密钥和共享调用号表。

按任务号关联 TaskAllowed、TaskDenied 和两跳 DelegatedCallAllowed、DelegatedCallDenied，再由 callId 核对 [File 读取](../../file/authorization/file-qa-online.md)。身份或实参根本无法验证时没有获准决策。结果、凭据、原始关系与短期证明均不入审计。

## 文件等待的数据用途

[问答执行器](../../ai/assistant/file-jobs.md#指定文本等待与恢复)按 FileQa.Run 逐次重新准入。站点另行登记并授权 FileQa.Tasks、FileQa.Ack 和 FileQa.Cancel，独立发布 [FileQa 模板](../../ai/assistant/file-qa.json)。在隔离首次发布前明确选择启用项，并分别配置 self、字段、创建或变更写入以及任务顺序所需的排序权限。FileQa.Tasks 的 createdAt 只能单独授予 sort，不可读。撤回排序许可后不再列出任务。取消和确认已读只影响本人记录。

在 Authorization:MachineExecutors 下另配高熵凭据的 Sha256。Application=Assistant、Stage=task、FileQaProfile=taskData、Admission=FileQa.Run，Worker 必须与 Authorization:FileQa:Bindings:worker 中配对的任务执行器同名。Operations 仅显式允许 FileQa.Parse、FileQa.Retrieve、FileQa.Tool、FileQa.Model、FileQa.Publish 的所需项。需要邻段时另行授权 FileQa.Expand。仅在[隔离重排](file-qa-online.md#隔离重排的任务用途)验证中另行允许 FileQa.Rerank。两者默认不装配。不要设置 TaskApi 或 ClientId。POST /authorization/v1/file-qa-decisions 使用 stage=task、mode=onBehalfTask、taskId 和本次 internal 入口。X-Nexus-Subject-Proof 传受保护发起关系。IAM 校验绑定、当前准入与该用途的数据字段，通过后返回本人分配。委派读取仍经两次机器回查，用户或 Worker 失权即停止。

## 等待时立即补充

用户在等待期间调用 POST /api/ai/file-qa/runs/{runId}/commands。JSON 的 action=steer 选择 FileQa.Steer，action=cancel 仍选择 FileQa.Cancel。两者独立授权。按[助手清单](../../ai/assistant/file-qa.json)在应用当前基线下检查既有覆盖和角色影响，隔离环境首次完整发布前单独确认启用项。给站点执行器增加 FileQa.Steer，用户另需 Assistant 准入和 Assistant.FileQa.Steer，只允许本人 QaConversation 的 Edit / steer、写入 text、读取 commandId。不要把补充操作加入任务执行器或委派给 File。

网关按实际路径和选择器预判，站点直调独立复核。补充不改变原选择或服务身份。撤权后重试原回执也须拒绝。缺少可信操作、字段或有效分配时保持关闭。验证见 [IAM 0169](changes/0169-file-qa-steer.md)。
