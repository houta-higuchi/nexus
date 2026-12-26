# 指定文件问答联合契约评审稿

**A、B、C、D 四组均已获人工批准，仅限增量工单 03～25 在隔离环境实施和验证，不接入企业资料。** [批准记录](changes/0073-file-qa-approval.md) · [增量规格](../../../.scratch/ai-file-qa/spec.md) · [工单](../../../.scratch/ai-file-qa/issues/) · [实施交接](file-qa-handoff.md) · [01 基线](../../file/authorization/version-grants-review.md)

| 提供方 | 变更登记 | 获批公开契约 |
| --- | --- | --- |
| IAM | [0147](../../iam/authorization/changes/0147-file-qa-review.md) | [签发、复核与分配](../../iam/authorization/file-qa.draft.yaml) |
| File | [0005](../../file/authorization/changes/0005-file-qa-review.md) | [管理、选版、交付、删除确认与来源事件](../../file/authorization/file-qa.draft.yaml) |
| Assistant | [0072](changes/0072-file-qa-review.md) | [启动、任务核对、会话与引用](file-qa.draft.yaml) |

保留 [ADR 0004](../adr/0004-file-access.md)、[ADR 0005](../adr/0005-file-grants.md) 与 01 已确认边界。按工单依赖逐票登记、实施和验证。来源同步专项独立验收。

| 组别 | 已批准的取舍 | 条件未满足时 |
| --- | --- | --- |
| A · 03～07 | 完整余权仅限获准调查指定人员的管理员。在线、Worker 角色分别授权。IAM 签发单次证明，任务两次回查 AI 的可执行状态。独立机器走机器站点 | 保留 01 资格边界，尚未具备条件的管理或读取关闭 |
| B · 08～17、20～23 | 单独选版投影与助手入口，使用反向委派绑定启动。另询最新用当前版条件保护到交付。预览仅限本版原始行或页图 | 普通个人站点不接收文件来源，不使用旧预览兜底 |
| C · 18～19 | 分离待发占额与首次披露。File 持久确认原版本永久不可恢复后才允许清理 | 无可靠计量只发独立事实和结构定位，无确认保留计量 |
| D · 24～25 | 按已获准的最小订阅范围增量刷新，范围修订与授权指纹共同约束完整分页 | 暂停受影响检索，独立指定版另行核验 |

## 共同约定

- 遵循[接入指南](../../iam/authorization/integration.md)和[清单协议](../../iam/authorization/openapi.yaml)。下表每个编码同时为 API 与 operation，拼接指定前缀。无额外说明时，功能列是 requiredFeatures、linkedFeatures 及唯一 contributingFeatures。每行单用途，动作默认 Read。清单模板中操作默认 enabled=false。没有公开匿名入口。
- 用户站点为 http、feature、[user]。机器为 service、[service]。委派为 delegated、[user, service]。只有 /api 进入网关目录，File 路径参数均为 uuid，Assistant 的 conversationId、runId、evidenceId 为 segment。/internal 是受信网络专用 HTTPS 传输，固定绑定 internal 操作。internal 与 task 都用 routes=[]。外网、普通代理和旧兼容入口拒绝这些地址。直接应用调用缺少本次已复核的上下文、绑定实参与用途时拒绝。
- 资源均 controlled。下表列字段即最大 fieldCeiling，默认 plain、permissions=[]。W 为 hidden、[write]，F 和 S 分别追加 filter 和 sort。空集写作 ∅。UUID 为 id，布尔与整数按原型，时间为 instant，正文、流、嵌套投影按明确 DTO 的逻辑 string 字段控制，严禁据此透传任意属性。未列字段和能力全部关闭。标识仅用于定位时不产生返回权。允许提示、相关号和协议分页信息不作写字段。
- 沿用[组合规则](../../iam/authorization/policy-engine.md)。每项受控用途检查来源、唯一 sourceId、角色、组织、功能、资源、动作、用途、边界、强制条件与字段。File 只接受 01 的 global、machine 明确全局及 assignment、position 的授权组织本级。组织取自命中的许可，不能由文档名推断。Assistant 本人范围只接受明确全局用户分配下的 self，owner 必须等于当前用户。服务端机器仅显式全局。在本行命中的同一贡献功能内取并集，委派再取双方交集。禁止借用未命中分配的字段。只有确无附加强制谓词时才接受 mandatory.type=all。缺项、超出能力、未知功能组合、无法解释的限制均拒绝。
- 执行时始终加上可信租户、对象状态、当前业务范围与实际用途。任何操作均逐项验证响应所需字段。对写入核验实际提交字段及变更前后完整范围，拒绝未知字段、重复键、零 UUID、歧义路径及未声明查询。先限制记录与字段再过滤、排序、分页、计数或检索。无统计、导出或通用筛选授权。

## A · 许可与三种身份

### 03、04、06 管理入口

File 新模块 FileGrants，前缀 `File.VersionGrant.`。F 为 `/api/file/files/{fileId}`，V 为 `F/versions/{versionId}`。资源 GrantSource，组织字段 organizationId。G 表示 roleId、scope、organizationId、purpose、versionScope。

| 方法与路径 | 编码 | 功能 | 动作 / 用途 | 字段 |
| --- | --- | --- | --- | --- |
| POST F/grants | GrantAll | GrantWhole | Create / whole | G W |
| DELETE F/grants/{grantId} | RevokeAll | RevokeWhole | Delete / whole | ∅ |
| GET V/grant-sources | Sources | GrantSources | Read / sources | grantId、principal、G |
| POST V/remaining-access | Remaining | GrantInspect | Read / remaining | userId F（hidden）、purpose F、grantId、principal、roleId、scope、organizationId、versionScope、allowed |
| POST F/delegate-grants | GrantService | GrantCaller | Create / caller | principal、versionScope、versionId、roleId、purpose 均 W |
| DELETE F/delegate-grants/{grantId} | RevokeService | RevokeCaller | Delete / caller | ∅ |

1. 03 仅增前四项。沿用 01 指定版面板和用户、index 目标校验。整文件必须显式选择 wholeFile 并确认覆盖历史和未来。新增 File:Authorization:WholeGrantAdministrators，逐文件设置与 01 相同的角色、组织与用途。可管一版不代表可管整件。整文件、指定版互不替代，按同租户同文件生效。撤回整件后经 01 改授 V1、V2、V3、V5。V4、V6 均不从该项获得资格。所有资格与读取路径从 03 起同步检查两类范围。
2. Sources 在预览操作中登记本模块其余操作。IAM 只返回同分配获准的提示，File 结合本地管理范围返回 allowedActions 与逐行 canRevoke。01 的指定版撤销仍取 01 List 的同一 grantId 提示并调用原地址。撤销后重读 Sources 及适用的 Remaining。普通管理员只显示可管来源，不宣称用户已无权。
3. Remaining 只查一个 userId 和一种用户用途。IAM 由 Authorization:FileQa:Inspectors 显式登记管理员角色与可分析用户 UUID，拒绝枚举和管理委派越界。File 另要求受保护配置明确授予该管理员该文件、版本、用途下**跨全部组织的只读分析**，不产生写权限。IAM 同次核对管理员与目标用户，返回 inspect 及仅对应 01 Eligibility 操作的 inspectedAssignments。确认目标无资格才可返回空数组。File 逐份匹配全部未撤销来源，返回 allowed 与命中的 sources（含 grantId，撤回提示恒为假）。覆盖不足或资格未知时拒绝下结论。结果限当前站点资格，不证明助手与调用服务有权。
4. 04 开 online，06 开 worker。仅全局授权管理员另配 File:Authorization:ServiceGrantAdministrators，逐角色、文件、固定版或整件及用途登记。两者使用专用全局机器角色，显式 machineSubjects=[service]。online 可逐项获 qa、preview、download，worker 仅 qa，index 仍只获 index。IAM 按受信 clientId、机器、角色映射检查角色有效、独占且具备对应用途，拒绝用户或其他机器混用。GrantTarget 由 File 构造，用户或索引由用途区分，服务固定 global 与空组织。禁止自授。撤回按原行，即使目标已停用仍能撤销。
5. 许可持久化补 principal 和 versionScope，旧记录只有 index 用途映射为 index，其余 user，全部 fixed，不为服务补权。整件行不填版本。对未撤回记录按租户、文件、范围、可空版本、主体种类、角色、组织范围、可空组织及用途保证唯一，空值也去重。重复提交返回 204，撤回重授生成新 grantId，事务中核对旧行与路径并审计。01 的 List、撤销保持原行类型，旧节点无法落实新约束时隔离流量。

### 04～07 与后续 File 交付

File 模块 FileRead，编码前缀 `FileRead.`，资源 FileVersion。B 为 `/internal/file/files/{fileId}`，I 为 `B/versions/{versionId}`。M 表示 fileId、versionId、fileName、version、type。相同字段也须按每项操作独立授权。

| 方法与路径 | 编码 | 功能 / 用途 | 主体 | 字段 |
| --- | --- | --- | --- | --- |
| POST I/qa/check | Check | QaCheck / qa | 在线或任务委派 | ∅，204 |
| GET I/qa/metadata | Metadata | QaMetadata / qa | 在线或任务委派 | M |
| GET I/qa/content | Content | QaContent / qa | 在线或任务委派 | content |
| GET B/qa/current | Current | QaCurrent / qa | 在线委派 | M |
| GET V/index/metadata | IndexMetadata | IndexMetadata / index | 索引专机 HTTP | M |
| GET V/index/content | IndexContent | IndexContent / index | 索引专机 HTTP | content |
| POST I/preview/lines | Lines | PreviewLines / preview | 在线委派 | lines |
| POST I/preview/page | Page | PreviewPage / preview | 在线委派 | pageImage |
| GET I/download | Download | OriginalDownload / download | 在线委派 | fileName、content |

FileVersion 的 organizationId 是许可行匹配键，不能将同一文件全部许可合并为单个组织。每次由 File 按实际路径核对同租户、文件、版本归属、状态和两类版本范围。只接受本用途的本地许可。举例，一厂用户的 V3 qa 许可命中，online 的 V3 qa 未命中，Check、Metadata 和 Content 均无权。给 online 单独授权后也不能替代 worker。索引专机不需要用户许可，不能参与任何用户执行。问答与索引原始流只交受控处理器，不带下载头、外部 URL 或重定向。

### 证明流转与目标复核

[报告委派](../../iam/authorization/delegated-calls.md)只支持单记录、全局与单字段。[01 决策](../../iam/authorization/file-version-decisions.draft.yaml)的七个编码和 exactAssignment 保持原形。以下仅走新增契约。IAM 两条控制面地址只对白名单执行器开放，不注册成普通代理 API。

| 调用 | Authorization Bearer | X-Nexus-Subject-Proof | X-Nexus-Upstream-Proof |
| --- | --- | --- | --- |
| IAM POST /authorization/v1/file-qa-delegations | 来源签发执行器 | 目标受众机器令牌 | 当前源站令牌或任务发起关系 |
| 受信目标 /internal 委派调用 | 同一机器令牌 | 禁传 | IAM 返回的 X-Nexus-Delegation-Proof |
| IAM POST /authorization/v1/file-qa-decisions 委派 | 目标执行器 | 收到的机器令牌 | 收到的委派证明 |
| IAM 同一决策，用户或机器独立调用 | 目标执行器 | 本次真实用户或机器令牌 | 禁传 |
| IAM 同一决策，任务本地用途 | 任务数据执行器 | 发起关系或独立系统任务机器令牌 | 禁传 |

- **04 在线。** Assistant 模块 FileBridge 登记 internal、feature、[user]、uses=[] 的 FileQa.DelegateQa、FileQa.DelegatePreview、FileQa.DelegateDownload，分别要求同名独立功能。来源必须已通过实际用户操作与范围校验。由受信映射固定对应 qa、preview、download 组。IAM 在签发与目标复核两跳都查源会话、源应用准入及功能、服务绑定和目标应用的当前用户功能与范围、服务准入及功能与范围。用户无需新增 File 站点准入。目标复核需可撤销的会话引用与原凭据有效期，禁止将登录令牌嵌入证明。
- **05 机器。** [客户端凭据](../../iam/authorization/machine-identities.md)经 POST /connect/token 获取单目标令牌，独立索引客户端仅请求 File。专用机器网关预判，File 以 machine 复核。禁止附上游证明、任务关系或用户身份。online、worker 无权使用索引路径。
- **06 任务。** Assistant 模块 FileJobs 登记 task、feature、[user]、uses=[] 的 FileQa.Run，功能 RunFileQa。沿用[任务准入](../../iam/authorization/task-identity.md) POST /authorization/v1/decisions，X-Nexus-Task-Id 绑定非零 UUID。提交为 service/user，持久化 X-Nexus-Task-Proof、发起人、不可变版本集合、实参和 Run 关系。队列仅传 taskId。启动、恢复、重试为 task/onBehalfTask，复核 X-Nexus-Task-Actor 和任务号。跨服务每次另以 Run 为来源重新申请 onBehalfTask 委派。IAM 校验受保护关系、用户当前资格、专用 Worker 和实际任务，不要求登录会话仍在线。退出后取结果仍需重新登录。
- **06 取消与实参。** 现有 IAM 任务关系不含 AI 的取消状态。每次调用先由 Worker 在受限任务记录登记 callId、租约及规范化参数。签发与目标复核时，IAM 用独立 Assistant 受众机器令牌调用 POST /internal/ai/file-tasks/{taskId}/verify。Assistant 校验客户端和独立机器用途，按本地任务检查发起人、有效租约、未取消、调用、目标、版本和用途，只有完全匹配返回 204。该机器操作不再触发任务回查。超时、失配、取消或不明即拒绝。回查期间不持有跨服务事务锁。调用结束清除登记，重试用新调用号。

- **单次绑定。** Issue.source 与 target 按执行器配对固定应用、API、操作及相容目录修订。IAM 绑定租户、用户、会话或任务、服务主体与客户端、机器令牌指纹、双方入口、用途、callId、有效期和 Call 全部实参。证明只经受信通道传递，最长 60 秒且不超过原凭据有效期。目标从方法、路径、查询、正文和 X-Nexus-Call-Id 重建 Call，任务号另由委派请求的 X-Nexus-Task-Id 提供。禁止其他模式携带任务号。IAM 重新校验上述绑定，跨副本以受保护共享存储原子消费调用号，多次签发、重复消费、过期或状态丢失拒绝。独立重试重新签发，不重放写入。
- **响应矩阵。** Request.capabilities 固定 [fileQaAssignment]。Decision 严格回显 stage、mode、entry，验证 schemaVersion、decisionId、snapshot 和主体。service 阶段委派必须有 subject=user、service=service、chainId、call，其他决策只有 subject。stage=task 必带 taskId，按任务关系返回用户或独立机器。GrantAll 与 GrantService 请求和响应必须带已核验 target，仅 Remaining 返回 inspect 与 inspectedAssignments，仅 Current 返回目标解析的 resolvedVersionId，仅来源修订与分页返回 authorizationVersion。其余额外分支拒绝。单租户取可信宿主，双方相关标识与令牌认证结果必须一致。
- **07 关联。** IAM 审计签发 decisionId 作为 chainId、目标独立 decisionId、执行器、主体、来源、受众、操作、修订、用途与结论。File 审计实际版本、用途、命中许可、执行结果和管理前后状态。Assistant 关联 Run、证据、任务、调用号及两跳结果。只记必要标识，禁止凭据、证明、整份分配和正文进入普通日志、浏览器、URL 或队列。审计标识没有授权效力。

## B · 可信启动、问答与同版交付

### 08～09 启动

File 模块 FileSelection，操作前缀 `File.Qa.`，用户站点，资源 QaChoice。采用 01 的组织限制。每个操作在自身分配之外，另查 01 的 File.Eligibility.Qa，分别按版本许可命中，禁止将任一项的资格当作另一项。选择投影只返回可启动的项。保留[旧站点迁移](../../iam/authorization/file-migration.md)限制，不通过旧的全量列表和版本预览获得名称或版号。

| 方法与路径 | 编码 | 功能 | 动作 / 用途 | 字段 |
| --- | --- | --- | --- | --- |
| GET /api/file/qa/files | Current | SelectCurrent | Read / qa | M、fileId S |
| GET F/qa/versions | Versions | SelectVersions | Read / qa | M、version S |
| POST /api/file/assistant-launches | Launch | LaunchAssistant | Create / qa | selection、fileId、versionId 均 W，launchId、expiresAt |

1. 列表显示实际当前版，详情按同文件展示获准历史版，分别按 fileId 升序与 version 降序分页。游标绑定用户、目录、范围、文件、版本与授权修订，变化后重查。Current、Versions 用 previewOperations 预判 Launch，业务层仅投影逐行可启动项。提交当前版须带所见版本，在同一快照先核对所有原始项（含重复项）的选择语义，再按双 ID 去重保序。08 开一项，09 上限十项。同文件不同版分列。
2. File 以 Launch 为来源，单独的 Assistant 受众服务客户端走反向在线签发和目标复核。Call.purpose=launch，launch 固定服务端助手、requestId 与有序版本集合。IAM 核实 File 会话、来源功能和 Assistant 接收资格。File 会话不能替代兑换时的 Assistant 登录。Assistant 从受信决策取得用户，禁止自报用户和转发用户令牌。以租户、用户、来源和 requestId 去重，异参拒绝。只跨站传 `?launch=<uuid>`，固定助手站点，禁止外部回跳、引用来源泄漏及日志采集。SSO 后删除地址栏参数。
3. 首次兑换以服务时钟严格小于签发时刻加 120 秒为准。校验租户、用户、来源、目标、助手和全部已固定版本，按 Assistant 当前登录、在线服务与 File 元数据逐项复核。兑换时可选 temporary，默认 false，绑定后不得改变。事务内按 launchId 唯一绑定会话。双标签、换 requestId 或过期后的已兑换重试只返回复核后的原会话。原会话删除后不得凭旧启动重建。异参、未兑换过期、身份或任一项失效整体拒绝，统一提示重选。不得因途中换版改选新版。

### 08～23 助手入口

Assistant 模块 FileQa，前缀 `FileQa.`。A 为 `/api/ai/file-qa`，C 为 `A/conversations/{conversationId}`，R 为 `A/runs/{runId}`，E 为 `R/evidence/{evidenceId}`。资源 QaConversation，owner 为可信用户。前两项另用 QaLaunch 和 QaTask，余下只限本人。两个选择器按[兼容规则](../../iam/authorization/api-permission.md)分别登记，source=json、maxBytes=65536，网关和服务双重识别。功能名取 `Assistant.FileQa.` 加下表编码，每行独立。

| 方法与路径 | 编码 | 动作 / 用途 | 最大字段 |
| --- | --- | --- | --- |
| POST /internal/ai/file-launches | Issue | Create / launch，反向委派 | assistantId、items 均 W，launchId、expiresAt |
| POST /internal/ai/file-tasks/{taskId}/verify | VerifyTask | Read / verify，IAM 专机 | ∅，仅比对 |
| POST A/launches/redeem | Redeem | Create / redeem | launchId W、temporary W、conversationId |
| GET A/conversations | Search | Read / search | conversationId、title F、text F（hidden）、snippet、updatedAt S、pinned S、archived、branch |
| GET C | Read | Read / history | conversationId、assistantId、temporary、mode、launchFiles、turns |
| DELETE C | Delete | Delete / conversation | ∅ |
| POST C/messages，intent=ask | Ask | Create / ask | text、scope、editMessageId、parentMessageId 均 W，runId、inputMessageId |
| POST C/messages，intent=regenerate | Regenerate | Create / reuse | parentMessageId W、runId、inputMessageId |
| POST C/messages，intent=reanalyze | Reanalyze | Create / analyze | parentMessageId W、runId、inputMessageId |
| POST C/latest | Latest | Create / latest | fileId W、conversationId |
| GET A/tasks | Tasks | Read / tasks | runId、conversationId、text、state、unread、retryable、stage、reason、result、createdAt S（hidden） |
| POST A/tasks/{runId}/ack | Ack | Edit / receipt | unread W，固定为假 |
| GET R | RunRead | Read / snapshot | snapshot |
| GET R/events | Events | Read / replay | sequence、event、data |
| POST R/commands，action=steer | Steer | Edit / steer | text W、commandId |
| POST R/commands，action=followUp | FollowUp | Create / followUp | text W、commandId |
| POST R/commands，action=cancel | Cancel | Edit / cancel | commandId |
| GET E | Evidence | Read / evidence | evidenceId、source、locator、excerpt |
| GET E/preview | Preview | Read / preview | lines、pageImage，按类型互斥 |
| GET E/download | Download | Read / download | fileName、content |

- [原助手契约](openapi.yaml)仅复用已列明的响应和状态。requestId、路由枚举和水位为协议控制项。会话标记区分真实文件与合成个人资料，[Personal 和 History](sso.md)以及旧任务、历史、搜索、快照和事件按类型隔离。页面只显示当前允许操作。不能确认许可时不展示敏感按钮，点击重新授权。
- 提问、编辑、追问只接受 selectedOnly 和与服务端完全一致的有序双 ID。父节点及编辑对象必须属于本人当前会话。按主体、操作、目标和 requestId 做幂等，异参 409。派生仅指定原回答，重生成复核原证据及指纹并按新 Run 重绑证据 ID，保留原分支，不检索、不计算、不执行外部副作用。缺少可复用依据且仍可见时返回 409 reanalyze，明确确认后重新分析。撤权先隐藏。
- 12 另询最新只接受原范围内一个 fileId，Current 签发时无版本，requireCurrent=true。File 在同一读取快照解析实际当前指针，向 IAM 补 resolvedVersionId 后核验该版，只给获准者返回 M。另建会话绑定该版与当前版条件。后续 Check、Metadata、Content 必须显式带 requireCurrent，普通固定版为 false。读取、外发和首次交付前复查，V4 被 V5 取代时仅在可确认新版可见时返回 409 Recheck，否则统一不可见，不泄漏新版。原问题、已交付历史和引用始终按原固定版复核。
- 15～17 按 Run 及已采纳证据定位，拒绝客户端传页码、路径或版本。每次复核问答及独立预览或下载许可。TXT、Markdown 保留原始空行，1 起算含两端，最多 100 行、64 KiB UTF-8 文本，越界拒绝。PDF 只交单页 PNG，按旋转后左上角归一化矩形高亮，区域不可靠只标页。未装配局部交付时拒绝。原件只在最终授权后写入安全附件头，不随问答或预览返回。
- 21 按实际依赖追溯历史、摘要、标题、搜索片段、缓存、证据和每一帧。SSE 连接与重连独立鉴权，按十进制水位去重，授权变化时关闭或 resync 并清除旧视图。不能安全拆分则整体隐藏，其他独立获准分支仍可读。[证据规则](evidence.md)同样适用于快照与派生内容。

### 后台与内部操作

独立准入任务放入只含空 uses 的 FileJobs 或下表所列 Jobs 模块，使用[原任务协议](../../iam/authorization/task-identity.md)。系统任务均为 task、service、[service]，机器令牌的受众为任务所属应用。随后的受控用途用新决策，stage=task，按 taskId、任务 API、实际执行器及本次主体固定映射到下表 internal。在线执行使用 stage=service、mode=user。不存在从首次准入取得后续数据权的路径。

| 应用 / 模块 | 编码 | 主体及用途 | 资源、动作 / 字段 |
| --- | --- | --- | --- |
| Assistant / FileQa | FileQa.Parse、FileQa.Retrieve、FileQa.Expand、FileQa.Tool | 用户或代用户，分别为解析、检索、邻段、受控取证 | QaConversation Read / scope、content |
| Assistant / FileQa | FileQa.Rerank、FileQa.Model | 用户或代用户，重排、模型外发 | QaConversation Read / scope、candidates、context |
| Assistant / FileQa | FileQa.Publish | 用户或代用户，核验并发布 | QaConversation Create / segments、evidence 均 W |
| Assistant / FileQa | FileQa.Meter | 用户或代用户，首次交付与去重 | Disclosure Edit / positions、count 均 plain 加 write |
| Assistant / FileJobs | FileQa.Cleanup | 计量清理专机 | task / ∅ |
| Assistant / FileQa | FileQa.Retire | 计量清理专机，按永久删除确认清理 | Disclosure Delete / fileId、versionId |
| File / FileSourceJobs | FileSource.Dispatch | 来源发布专机 | task / ∅ |
| File / FileSource | FileSource.Send | 来源发布专机，投递获准事件 | SourceScope Read / id、tenant、scopeId、kind、revision |
| Assistant / KnowledgeJobs | Knowledge.Sync | 来源同步专机 | task / ∅ |
| Assistant / KnowledgeSync | Knowledge.Consume、Knowledge.Reconcile | 来源同步专机，消费和对账 | SourceScope Edit / scopeId、revision、members 均 plain 加 write |

上表按编码逐项独立登记，功能与用途各取完整编码。代用户 internal 的主体为 [user]、feature，按发起人当前资格执行。机器 internal 只允许指定客户端、显式全局范围与本地绑定记录。每个跨服务请求再用独立目标受众令牌。机器索引初次读取由专用客户端直接发起，05 不要求先启用来源消费或用户检索。

- 10～14 复用[统一处理](../knowledge/processing.md)，先登记等待再复查，按租户、共享范围、双 ID、策略和阶段合并。任务、租约、所选版本与等待关系持久化，重复唤醒、补查、重启以 Run 和实际调用去重。取消只解除该用户等待。无索引许可仍可按用户资格处理，结果隔离。任务正式提交后退出可继续。活跃任务删除冲突，取消后不得重启。结束临时会话使用同一 Delete，删除会话不清理独立披露账本。
- 每次独立操作重新核对应用、助手、场景和全部来源。按实际版本调用 Check，需正文才用 Content。候选仅来自所选版本，区分编号与中文词法，冲突并列。等待、解析失败、覆盖有限与缺证分别呈现。首批仅开放已独立通过的文字 PDF、TXT、Markdown。无 OCR、向量、共享索引写入或跨库检索。Rerank 只在 T10 的隔离验证开放。模型外发另查数据策略，未获准不得发送。
- 证据按 Run、实际工具调用、原版、解析修订、位置与指纹登记，逐项核验陈述、数值及单位后才发出。重复交付以原事件水位、同一终态和完成通知唯一键防重。已核准的同次执行沿用快照，恢复、重试、历史与下载须新决策。

## C · 18～19 披露与永久删除

1. 逐字标题、正文与引用合计。按原版规范位置给已核验可见字符编号，排除隐藏内容、重复文字层和未核验 OCR。按单条 80 字符、同版单答 200 字符、累计 min(1000, floor(可核验可见字符数 × 10%)) 同时检查。事实、计算及纯结构定位按[披露规则](evidence.md)豁免。计量未接通前不发原文。
2. 发出前在租户、用户、文件及版本下串行比较位置并预占新增额度。以服务首次成功交付对应内容为计量点，同位置幂等归并。未发送候选不扣减，确定未交付释放预占，进程中断无法确认时冻结不明位置并停止新增原文。跨设备、分支、重放、删除会话、临时会话结束、撤权再授和重解析不清零。账本仅留上述键、位置及必要计量状态，不保存问题、回答、摘录或可重放的权限结果。
3. 新增 File / FileRead 的 internal `FileRead.Retirement`，功能 ConfirmRetirement，资源 RetiredVersion，Read / retention，字段 fileId、versionId、retired。仅专用清理客户端 POST /internal/file/version-retirements/check，以受限账本已有的双 ID 请求。File 仅对本租户、本清理范围、同一双 ID 且有权威凭据返回 true。其他业务状态统一 false。AI 只有确认返回版本匹配且为 true 时才原子清理该版，重复清理幂等。无需依赖 24～25。
4. 在 File [永久删除事务](../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Repositories/Files/EfCoreRecycleRepository.cs)删除版本前保存最小标识和永久删除状态。只有原版本关系不可恢复、标识不可复用且恢复与备份策略也排除恢复时才确认。共享 Blob、延迟物理清理、回收站、404、授权故障、撤权、缺页或成员退出都不足以单独作证。没有可信凭据的旧删除保留账本。

## D · 24～25 来源同步专项

- File 将已批准的订阅拆为不透明 scopeId，每项绑定可信租户、受控范围和索引专机。24 以受影响范围为增量单位，不发送可能已失权的文件 ID。File 在变更事务内推进每个受影响范围的连续修订并保存待发事件，移动或权限变化覆盖新旧范围。回滚不发。RabbitMQ 仅开放绑定的交换机、路由和消费身份，发布确认后标记成功，失败、重启或未确认重发。事件 `File.SourceChanged.v1` 严格按 SourceChanged 传 id、tenant、scopeId、kind、revision，覆盖创建、追加、改名、标签、目录关联、子树、删除、还原与许可变化。
- File / FileSource 增加两条 internal 索引专机操作。设 S 为 `/internal/file/index-scopes/{scopeId}`。GET S/revision 为 FileRead.Revision，功能 IndexRevision，SourceScope Read / index，字段 revision、authorizationVersion。POST S/members 为 FileRead.Members，功能 IndexMembers，SourceScope Read / index，另含 fileId S、name、type、origin、directories、tags、versions、current、formal。IAM 对两项返回同一机器、两操作和相关角色与范围的完整依赖指纹。相同来源修订下授权变动也须重读。
- 先按本地范围和逐版 index 许可过滤，按 fileId 严格升序，每页最多 100 个文件。只投影获准的文件元数据，目录为根至直接父目录的 ID 序列。无可见版本则整项省略。current、formal 仅在真实指针可证且属于可见 versions 时给出，名称无权时省略。版本类型不一致且无权威文件类型、缺目录或标签等无法完整判定规则时停止该范围。沿用[来源协作](../knowledge/design.md)，消费模型需允许省略 current，不能把最后可见版当作当前版。
- 25 首次、启动、修订缺口和定期触发完整对账。24 连续事件只重读受影响范围，事件按可信来源、租户、范围、id 幂等。每页必须与 expected 的双修订一致。游标绑定租户、机器、范围、双修订、下一页号及末键，服务校验，过期或失配返回 409。消费端检查从 1 连续、键严格递增、无重复游标，末页须 complete=true 且 nextCursor=null。再读修订仍一致，才按已发布代次做条件更新，将完整范围原子替换。旧任务不得覆盖新的授权结果。中断、缺页、失权或失败保留旧状态并暂停受影响检索，不能据此推断删除。重试从首轮权威读取开始。
- 消费与对账只改变候选成员，查询仍实时确认修订、机器与用户当前资格，不能依赖消息撤权。指定版问答独立运行。此查询不提供统计清单，不开放知识库检索或全量结论。

## 配置、发布与回退

| 部署端 | 新增或沿用的受信配置 |
| --- | --- |
| IAM API | Authorization:MachineExecutors 下按应用、阶段、Sha256 和用途分开配置。新增 FileQaProfile 限定 site、machine、issue、target 或 taskData，绑定确切编码和模式。Authorization:FileQa:Bindings 固定来源与目标执行器、clientId、双应用目录、操作、用途、允许的任务关系和有效期。禁止混用 UserHttp、通用报告、TaskApi、01 或发布凭据 |
| IAM 与任务 | 沿用[持久密钥环](../../iam/authorization/task-identity.md)及独立 submit/worker 配对，证明隔离保护用途。为 callId 建立跨实例共享且可原子消费的记录，过期后回收。配置固定 Assistant 任务核对地址及专用客户端。迁移前不恢复无关系的旧任务 |
| WebGateway | 沿用[File 双站点](../../file/authorization/version-grants-review.md)及[助手 BFF](sso.md)。独立 HTTPS 上游与 gateway 凭据。GET /authorization/v1/applications/{application}/routes 取相容目录，按方法、模板与选择器预判。剥离外部身份与证明头，校验会话、Origin 和 X-Nexus-CSRF=1。机器站点不接收 Cookie |
| File | File:Authorization 下分开配置新用户、机器、委派目标及反向签发执行器、应用 revision、管理与订阅范围。持久化许可范围、删除确认、范围修订和待发事件。既有文件初始范围需一次权威建账 |
| Assistant / Knowledge | 沿用 ASSISTANT_AUTHORITY、ASSISTANT_ISSUER 与 ASSISTANT_REVISION。新增独立站点、委派、任务、机器执行器凭据和固定 File、IAM 服务地址。每一角色、客户端与队列限制到本职。持久化启动绑定、受限任务、调用登记、证据依赖、披露、消息去重和已完成对账修订。合成来源和无可靠历史的旧数据不得自动迁入 |

1. 控制面按[注册流程](../../iam/authorization/registration.md)使用 Authorization:Publishers 下每应用每模块的独立 Application、Module、TokenHash，调用 PUT /authorization/v1/applications/{application}/modules/{module}/manifest。按当前 baseRevision 和新 moduleVersion 发布完整清单，仅首次创建应用目录时基线为 0。沿用 01 的 IAM 升级限制，隔离验收须在模块首次发布前逐项确认需启用的操作。清单已声明停用的 API 不能通过升级直接重开，撤销管理员停用只恢复清单声明。核对覆盖、旧角色影响、路由冲突及字段。新增功能与 01、Workbench、Personal、History、索引等角色无默认关联。按依赖逐项确认启用、应用准入、机器种类、角色功能、行范围、字段及本地许可。
2. 网关沿用 POST /authorization/v1/decisions、stage=gateway、capabilities=[]、plans=[]，只对上列新增 HTTP 操作支持有资源用途的预判。目标无论是否经网关均调用新服务决策，严格匹配本地应用目录版本。仅受信内部来源可交委派证明。禁重定向、缓存、敏感头日志和不受控重试。跨栈只用公开契约，未实现的适配器保持关闭。
3. 先完成受限存储及增量迁移、目录兼容检查和所有执行节点升级，再切流。先关闭入口与调度再回退，按当前基线另发相容版本，撤销专用调用绑定，保留许可、证明防重、审计、披露及未结事件。禁止旧兼容路径读取新数据。

## 错误与验证

响应均 no-store。网关可无正文。服务错误仅 code、correlationId。400 Request 为语法或未知实参，401 Subject 为主体凭据失效，403 Operation 为操作资格不足，404 NotFound 统一隐藏对象、版本与本地许可，409 Conflict 为已获准对象的幂等冲突、并发、修订或游标失配，503 Unavailable 为依赖、计划、证明或目录不可确认。内部 IAM 401 Caller 与 409 Revision 对外转 503。助手首次兑换的不可用选择统一提示重选，可用 409 Reselect，不区分失效项。409 Recheck 和 reanalyze 只对获准范围提示。SSE 回放超窗返回 410，先刷新快照。拒绝时无名称、受限摘要、位置、链接、下载头、跳转或部分内容。

| 类别 | 实施时应补齐的自动判据 |
| --- | --- |
| Unit Test | 同角色跨组织、强制条件、字段拼接、调用实参、双 ID 去重、位置与额度边界。全文 3000 字，历史 280，新增请求 50 与历史重叠 30 后恰达 300 |
| Integration Test · 03～07 | 真实 IAM、File、网关和隔离手册 V3。整件与固定版、同 Blob、另一角色及最后许可分别撤回。三身份同版先允许再拒绝，替换来源、用户、机器、任务、版本和用途，两跳间撤权、退出与取消，跨副本并发消费。核对网关拒绝时目标零到达、服务直调、持久结果及审计 |
| Integration Test · 08～21 | 桌面与小屏经真实 SSO 测 1、10、11 项、同文件多版、120 秒临界、双标签、错主体、选择失效。重启恢复、双人取消、另询换版、编号冲突、文字覆盖、原始行和 PDF 高亮、用途分别撤回。验证重生成无重复取数与副作用，首发与回放并发计量、回收还原、重解析和永久删除确认 |
| Integration Test · 22～23 | 高权限预热后换窄用户。分别在恢复、重试、工具、邻段、**独立重排**、模型出站、交付、历史、回放、预览和下载前撤权及注入故障。关联 Run、证据、浏览器、File、模型和事件，V3 第 32 页 E001 仅答一次 75℃，重启和发布 V4 不换版，另询 V4 期间出 V5 则停止。复验原 29 真实 SSO 成功复用、完整 T16 与 R4 |
| Integration Test · 24～25 | 真实变更、事务回滚、消息中断、重复乱序、重启、缺页、许可变化及最后一页后换版。仅完整同修订结果收敛，失权无需等待事件，独立指定版仍可按当前资格访问 |
| Static Analysis、Build Verification | 校验 OpenAPI、清单展开、网关与目标路由、模块依赖及默认关闭。按 [.NET](../../../aspnet-core/docs/testing.md)、[Node](../../../nodejs/README.md) 与[前端](../../../apps/README.md)标准验证受影响工程 |

本次批准仅确认实施范围。真实 T10、正式 T16、完整 Phase 2 仍为 BLOCKED。指定文件问答需满足[规格放行条件](../../../.scratch/ai-file-qa/spec.md)。来源同步、私有附件、完整混合检索和稳定清单保持各自独立边界。
