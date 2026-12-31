# 私有附件与稳定清单联合评审稿

**A、B 两组均已获批，并分别通过[附件](changes/0110-30-real.md)和[统计](changes/0109-40-real.md)的隔离联调，生产仍关闭。** [本次批准范围](changes/0105-remaining-approval.md)仅适用于本稿，两组独立编号、互不依赖。[0073](changes/0073-file-qa-approval.md) 单独记录指定文件问答的批准范围。[评审登记](changes/0102-remaining-review.md) · [现有边界](design.md) · [原规格](../../../.scratch/ai-assistant/spec.md)

| 已批准组别 | 最小公开契约与隔离实施 | 前置缺失时 |
| --- | --- | --- |
| A · [原 30](../../../.scratch/ai-assistant/issues/30-private-attachments.md) | 单次一份合成 TXT，仅提交人可在不同会话问同版。File 成功提交起 **24 小时** | 入口关闭，保留 0/3 |
| B · [原 40](../../../.scratch/ai-assistant/issues/40-stable-manifest.md) | Phase 4 专项，两个受控目录、合成 CSV、固定超温规则。File 截止点起 **15 分钟**，允许同次统计翻页 | 禁止全量结论，保留合成消费端 2/3 |

用户已批准下文两组的契约、用途、期限、隔离实现与验证。各提供方据此逐票登记变更、同步 OpenAPI 与清单。仅限单租户隔离环境，期限均不设定生产策略。批准不自动发布或授权。

## 两组共同遵守的约束

- 沿用 [IAM 接入流程](../../iam/authorization/integration.md)、[版本与任务边界](../adr/0005-file-grants.md)。下文操作编码同时作为 API、操作和独立功能，前缀见各组，用途逐项授权。仅 Assistant 的 `/api` 接收 SSO 用户，按本人、助手与场景收窄。网关按实际方法与路由预判，剥离外部证明，目标服务及直调独立复核。内部 HTTPS 只允许指定客户端，internal 与 task 不注册网关路由。页面按服务端许可展示。
- 拟为 IAM 新增 `POST /authorization/v1/{group}-delegations` 与 `POST /authorization/v1/{group}-decisions`，A 的 group 固定为 `private-attachments`，B 为 `statistics`。按[既有证明流](file-qa-review.md)分开签发和目标执行器。参照 [IAM 契约](../../iam/authorization/file-qa.draft.yaml)的主体、有效分配与错误结构，分别新增独立能力及严格实参类型。委派绑定可信租户、用户会话或任务、服务令牌、目标受众、双方操作及目录修订、用途、调用号与下表全部实参。上传字节绑定长度和摘要。证明单次消费，最长 60 秒且不超过凭据有效期。File 按实际请求重建并复核。不得转发用户令牌。
- 用户角色按当前授权组织匹配 File 许可，全局只匹配显式全局。在线服务与 Worker 用独立机器角色，逐用途取用户和实际服务的交集。逐分配检查组织、强制范围与字段，先限制行再筛选、排序、分页、计数。写入复核实际字段和变更前后范围。未列字段、用途和导出关闭。普通问答、管理、索引权限不授予新增能力。
- 按应用绑定可信上游、客户端、执行器和相容版本。新增操作默认关闭，独立发布者按当前基线发布完整模块版本，核对覆盖和旧角色影响，再单独确认启用、准入、功能、行列及 File 本地许可。节点不相容时关闭。回退先停业务入口及调度，撤销绑定，保留必要清理、审计与防重。
- 未知或重复字段 400，用户凭据失效 401，操作不足 403，隐藏对象统一 404，已授权请求异参重试 409。依赖、执行器、目录版本、能力或计划不明返回 503。错误仅含 code 和 correlationId，响应禁止缓存。审计关联主体、操作、调用号、决策、版本或清单、结果，禁止正文和证明入日志。

## A · 本人私有附件

[普通上传](../../file/upload/openapi.yaml)的上传会话到期不约束已提交原件。拟新增独立私有资源，禁止接到共享目录。Assistant 前缀 `Attachment.`，P 为 `/api/ai/private-attachments`，C 为 `P/conversations/{conversationId}`，E 为 `P/runs/{runId}/evidence/{evidenceId}`。File 前缀 `FileAttachment.`。表中箭头从 Assistant 指向 File。F 为 `/internal/file/private-attachments`，V 为 `F/{fileId}/versions/{versionId}`。

| 页面或服务操作 | 方法与路由 | 用途、输入与最大交付 |
| --- | --- | --- |
| Upload、Create | POST P → POST F | 在线创建，requestId、安全文件名、UTF-8 TXT 字节，最大 1 MiB。File 返回 fileId、versionId、版号、文件名、expiresAt。助手绑定本人 selectedOnly 新会话并附 conversationId |
| Reuse、Check | POST C/reuse → POST V/check | 在线复用，requestId，按原会话绑定版本核权。Check 的用途由可信来源操作确定。File 仅回 204，助手返回同版新会话 ID |
| Ask、Content | POST C/messages → GET V/content | requestId、问题。仅按原版提问，返回 runId。File 字节只给获准的在线或代用户问答处理器 |
| History、Result、Cancel | GET C、GET P/runs/{runId}、POST P/runs/{runId}/cancel | 逐项核验本人会话、任务及版本。仅原选择和轮次、状态和已核验答案及引用、按 requestId 取消的回执，分别授权 |
| Replay | GET P/runs/{runId}/events | 在线回放，仅限 Result 已获准片段。连接、重连和每次交付前复核，失权关闭流并清空视图 |
| Preview、Lines | GET E/preview → POST V/lines | 在线预览，按已采纳证据确定 first、last，限同版原始行，最多 100 行和 64 KiB |
| Download、Original | GET E/download → GET V/download | 在线下载，独立复核后仅返回同版原件和安全文件名 |

1. File 在创建事务按已审定的隔离配置绑定租户、可信提交人、固定双 ID 和允许的角色、组织、调用服务及用途。提交人相等是额外必要条件，不授予个人许可。同角色、管理员、相同字节、已知 ID 均不突破本人边界。禁止外部指定所有者、目录、版本和期限。两端按租户、主体、操作、对象和 requestId 防重，重试复核后返回原结果，不延长到期时间。失败清除暂存，已提交未绑定的附件也按期回收。
2. 每次读取及交付前先查 Check，复核原版、当前用途、到期时间与双方许可。问答、复用、预览、下载分别核权，问答不授权原件。Assistant 内部 Parse、Retrieve、Rerank、Model、Publish、Meter 分别限制私有版本原文、候选、隔离撤权测试用重排、允许出站的上下文、核验证据与位置计量。沿用[摘录限制](evidence.md)。只连接受控模型。解析按租户、本人、双 ID 与策略隔离，经[统一等待与恢复](file-jobs.md)处理。附件不得出现在普通 File 列表、共享下载、目录、企业搜索、来源对账或自动入库中。
3. 代用户任务 Run 按[任务准入](../../iam/authorization/task-identity.md)绑定发起关系与唯一版本，队列只传任务号。启动、恢复、重试重新核权，Worker 仅获 Check、Content。IAM 在签发和目标复核时以专机调用 Assistant VerifyTask，即 `POST /internal/ai/private-attachment-tasks/{taskId}/verify`，核对租约、取消、版本和本次调用，匹配仅回 204。退出后任务可继续，取回须重新登录。禁用系统身份回退。
4. File 以提交时钟计算 expiresAt。到点即停读、停发，历史、引用、回放及派生内容同步隐藏，禁止在途写回。File Expire 与 Assistant Purge 为各自独立清理任务，只凭受保护的到期记录按租户和双 ID 幂等回收原件关系、无其他引用的原件字节、私有解析副本、缓存与派生正文。失败重试并补扫，不影响其他版本或共享字节。仅凭[永久删除确认](../../file/authorization/file-qa-online.md#永久删除确认)清理披露计量。

**原 30 三项 Integration Test（T10、T11）**

1. 桌面与小屏分别选择、拖拽和粘贴，核对真实 File 创建、本人回答、同版行定位与独立下载。
2. 预热后同角色第二人持 ID 查看、下载、复用均拒绝。核对企业目录、搜索、索引专机和默认入库只有普通对照文件。
3. 跨会话再核权。在恢复、隔离重排、模型外发、回放、下载前撤权或注入故障。用可控时钟验证 24 小时临界、清理重试及旧历史无原文。移除契约后无选择器，拖放与含文件粘贴不发送，纯文本仍可提问。

## B · 受控目录统计清单

[当前版分页](../../file/organization/openapi.yaml)与[索引对账](../../file/authorization/source-events.md)均不提供截止点冻结。依[ADR 0002](../adr/0002-evidence.md)单独建立清单。Assistant 前缀 `Statistics.`，File 前缀 `FileStatistics.`。表中首行为 Assistant，其余四行为 File。M 为 `/internal/file/statistics-manifests`，S 为 `M/{id}`。

| 操作 | 方法与路由 | 用途、输入与最大交付 |
| --- | --- | --- |
| Temperature | POST /api/ai/statistics/knowledge-bases/{baseId}/temperature | 在线用户，空正文。仅返回[统计结果](../knowledge/openapi.yaml) TemperatureStatistics 中获准的字段 |
| Freeze | POST M | 在线委派，requestId、受控范围 ID、来源规则修订、两个目录 ID、固定规则 ID。返回不可枚举 id、cutoff、expiresAt（Unix 毫秒）及去重 total |
| Page | POST S/pages | 在线委派，offset 从 0 连续。返回 id、offset、items（fileId、versionId、matches）及 end |
| Input | GET S/files/{fileId}/versions/{versionId} | 仅向受信统计处理器交付清单内同版合成 CSV，限设备、温度两列，不授予下载 |
| Check | POST S/check | 对清单范围及全部固定版本复核当前统计与交付资格，通过仅回 204 |

1. Assistant 应用内的 Knowledge 操作 Resolve 从当前获准库解析受控来源，File 核对已配置的范围、目录、规则与修订。拟新增独立统计用途，按固定版本为用户角色及统计在线服务分别配置 File 许可。无 Worker、索引或后台续期。IAM 需支持目录与类型 filter、fileId sort、来源命中与唯一文件数 aggregate、设备 filter、温度与结果 aggregate，另核对输入双 ID、状态、覆盖及派生值的展示许可。[只读服务计划](../../iam/authorization/integration.md#iam-用户服务决策)不足时拒绝。
2. File 在同一快照固定截止点及授权目录内合成 CSV 当时的实际当前版，按该版双方资格过滤后计数，禁止退选较旧可见版。按 fileId 去重并升序冻结，每个命中目录计一次，独立业务副本各计。最多一万份，每页最多一千份，超限拒绝。清单绑定租户、用户、调用服务、来源条件与修订。同请求重试不换集合、不续期，异参拒绝。仅累计唯一数等于 total 时 end 为真，空清单首个空页即结束。
3. 每页、每版读取和交付前复核会话、来源范围，向 File 发起 Check，含此前处理版本。新版本不替换旧版。任一失权、取消或授权不明不交付清单、部分结果或计数。Assistant 内部 Compute、Deliver 分别核对统计与展示。仅用[现有规则](../knowledge/design.md#合成稳定清单与全量统计)统计 E001 严格超过 75℃ 的行。仅含其他设备的文件排除。缺测或列不符整份失败。按已核验页报告匹配、重复、唯一、成功、失败、排除，缺失数为总数减唯一数。覆盖率 = 成功数 ÷（总数 − 排除数），分母零时为空。
4. 缺页、错序、重复、结束异常或关键输入缺失均禁止总体结论，仅当前复核通过才可给 partial 与原因。只有完整、有效且有有效读数才给 overallExceeded。到截止点加 15 分钟即停用，已授权调用返回 409 提示重建且不交付计数，不自动拼接。File 专机 Expire 幂等补扫删除快照和分页状态。Assistant 在完成、中断或过期时清除临时输入和中间统计，禁止跨请求缓存。

**原 40 Integration Test（T20）**　两目录共享一份文件，三次命中、两份唯一文件。每页一项，页间为第二页的 V1 发布获准 V2，本次仍为 V1，下次新清单取 V2。核对总数、结束、覆盖与超温行数。复测缺页、到期、缺测、下一页前撤权及交付前撤回已处理版本，区分受限部分结果与零披露。

## 验收与不涉及范围

两组分别以真实 SSO、网关、IAM、File 与 AI 隔离联调。先证明允许，再查拒绝、网关拦截时目标零到达、服务直调、委派两跳间撤权、越界字段与依赖故障。比对响应、出站、持久结果和审计。Unit Test 验证边界及去重，Static Analysis 核对契约、清单、路由与模块依赖，Build Verification 构建受影响工程。缺失前置仍记 BLOCKED，[附件替身](changes/0034-30-private-attachments.md)与[清单夹具](changes/0044-40-stable-manifest.md)仅作回归。

不开放共享目录兜底、主动另存、私有附件与企业资料混选、自动入库、完整混合检索、相似候选替代清单、动态计算、报告导出、企业资料或生产切换。两组各自通过也不代表完整 Phase 2 或 Phase 4 通过。
