# 指定文本版本问答

[可信启动](file-launch.md)后，已就绪的隔离 TXT、Markdown 与文字层 PDF 可以按报警编号核验温度上限。问题如「E001 的温度上限是多少？」。答复标出实际获准的版本和原始行号或页区。没有可靠条款时提示缺证。默认交付可独立核验的事实与结构位置。启用计量后可从原始依据补充短摘录，问答不内嵌整页或原件。获准预览的用户可点击引用打开原始行或原版单页。

## 发布与授权

按[联合约定](file-qa-review.md)和[接入指南](../../iam/authorization/integration.md)核对完整 [FileQa 模板](file-qa.json)的当前基线、覆盖及角色影响。新增操作默认关闭，隔离首次发布前由独立发布者选定启用范围。已部署的旧版本须先隔离，不能用升级绕过既有停用状态。站点、目标服务和使用者须分别获准，不能用应用准入替代用途和字段授权。

助手用户站点以 `/api/ai/file-qa` 为前缀。各行均使用同名 API 和 operation，功能为 Assistant. 加操作编码，资源为本人 QaConversation。用户登录后经网关预判，服务再按实参独立复核，拒绝其他人的会话或执行。

| 入口 | 操作 | 用途 |
| --- | --- | --- |
| GET /conversations?q= | FileQa.Search | 仅检索本人获准的普通文件会话，按最近活动倒序返回标题、命中片段与分支 |
| GET /conversations/{conversationId} | FileQa.Read | 复核选择与历史，响应头 X-Nexus-Actions 给出逗号分隔的提示，实际操作重新鉴权 |
| DELETE /conversations/{conversationId} | FileQa.Delete | 删除本人非活动会话或结束临时会话，成功 204，活跃任务冲突 409 |
| POST /conversations/{conversationId}/messages | FileQa.Ask | intent 为 ask，新增、编辑或追问，scope 只接受与持久绑定完全一致的 selectedOnly 和有序双 ID |
| POST /conversations/{conversationId}/messages，intent=regenerate | FileQa.Regenerate | 按原依据另建回答分支，Create / reuse |
| POST /conversations/{conversationId}/messages，intent=reanalyze | FileQa.Reanalyze | 确认原范围后查证，Create / analyze |
| POST /conversations/{conversationId}/latest | FileQa.Latest | 原会话中的一个 fileId，另建当前版会话 |
| GET /runs/{runId} | FileQa.RunRead | 仅已核验的执行快照 |
| GET /runs/{runId}/events | FileQa.Events | 从 Last-Event-ID 之后回放已核验片段和终态 |
| GET /runs/{runId}/evidence/{evidenceId} | FileQa.Evidence | 仅返回本次采纳的证据标识、版本双 ID、原始起止行号或 PDF 页区和另经计量的可选 excerpt |
| GET /runs/{runId}/evidence/{evidenceId}/download | FileQa.Download | 下载本人已完成回答采纳的原版文件，另查证据、全部问答来源及目标版本的下载许可 |
| GET /runs/{runId}/evidence/{evidenceId}/preview | FileQa.Preview | 读取本人采纳的同版证据原始行或单页 PNG，另核对 FileQa.Evidence 和 File 的问答及预览资格 |

受信 site 执行器还须在 Operations 中登记 internal 的 FileQa.Parse、FileQa.Tool、FileQa.Retrieve、FileQa.Expand、FileQa.Model、FileQa.Publish，各自的功能和用途等于操作全名。核对本人 self、写入及可读字段。用户和 online 服务角色按[在线委派](../../iam/authorization/file-qa-online.md)分别取得 FileRead.Metadata、FileRead.Check 和 FileRead.Content 及对应版本的 qa 授权。每次来源复核均使用新证明。

## 文件历史和撤权

获准 [FileQa.Search](../../iam/authorization/file-qa-online.md#本人文件历史搜索) 后，用户可从文件会话打开「历史会话」。只接受单个可选 q，最多 128 个字符。空白显示已提问的普通会话。按问题及已核验回答的字面子串查找，标题取首问前 40 个字符，命中摘要最多在关键词两侧各保留 24 个字符。跳转到包含命中轮次的最近分支。不提供置顶、归档、重命名或临时会话检索。

每次查询先按租户、本人、助手和应用筛选，再逐版向 File 核验 qa。所有轮次和派生回答只能沿用该会话的整组固定选择。任何一版撤权时，无法独立分离的整组结果一并隐藏，其他独立会话仍按各自版本核验。授权服务不可用时请求失败，不复用旧结果。搜索只读受限执行快照的事实和说明，不读证据簿或追加原文，不持久化标题、派生摘要、检索结果或授权决定。另询最新版的回答只有在完成首次合规交付后才进入搜索，检索时按交付的固定版复核。启动迁移为 assistant.file_runs 增加 updated_at，记录提交与终态时间。旧记录用启动签发时间近似排序。

打开会话、切换分支、重生成、快照、引用和回放各自复核。回放按同一执行和同一组来源核验后在一次响应内返回水位之后的帧，重连重新鉴权。浏览器在搜索或关闭对话框时丢弃先前结果，进入浏览器往返缓存时清空原视图，恢复时重新加载。断流重同步时先清空旧帧，不能确认问答许可时移除原会话视图。仅撤销预览时保留合法的事实、摘要和结构定位。回退先停用 Search 并撤回专属授权，保留既有会话、计量和审计记录。

## 重新生成与重新分析

两项操作仅接收 requestId、intent 和 parentMessageId。最后一项必须指向本人当前文件会话中已完成的原回答。服务从该轮恢复原提问及其标识、父节点和有序原版，追问派生仍在原父节点下新建兄弟分支。相同请求重试沿用已完成的 Run，替换目标或意图造成冲突。客户端不能传证据、范围、模型、工具或任务身份。

重新生成先用当前身份逐版复核 File，再从原 Run 的受限证据簿取出采纳项，校验版本、归属与原文指纹。新证据保留实际调用、解析修订、原始位置和回溯关系。仅向受控模型发送原问题和换用新标识的最小候选。发布前复查问答资格及新陈述，重复原文按同一位置计量。此操作不启动解析、检索、计算、设备访问或后台任务。

原版仍可访问但依据缺失或失效时返回 409 和 `code: reanalyze`。助手先列出原文件及版本，取消不提交。确认后使用重新分析的独立权限，在原范围内重新查证并核验。若所选版本的解析产物已回收，在已启用任务的环境中按原选择登记等待，重新核权和解析。保留原回答分支及输入消息标识，恢复后使用新执行的证据。当前许可不成立时拒绝派生并清空页面上的受限内容。切换版本需另选资料。

## 另询最新版本

在获准的文件会话中，点击文件旁的“另询最新版本”。浏览器仅提交 requestId 和一个 fileId。助手复核本人原会话和全部选版，经[在线委派](../../iam/authorization/file-qa-online.md#另询最新版本)取得 File 核实的当前版。确认后进入独立会话，保留原临时会话设置。用户在新会话自行提问。重试只返回同一绑定，若已改版则拒绝，不能借此追版。仅在问题中写“最新”不改变指定版。

独立启用 Assistant.FileQa.Latest，在 service / site 的 Operations 加入 FileQa.Latest，授予本人 QaConversation 的 Create / latest、fileId 写入和 conversationId 读取。需要原会话读取、对应 File 权限及[等待装配](file-jobs.md#指定文本等待与恢复)。未入库的获准文件按需处理，不写入企业索引。知识库内的另询仍受所选库约束。

当前版条件与新会话绑定。每次提问、执行器恢复、模型外发、发布和首次交付都须核对该版仍为当前版。若 V4 已被替换，只有仍能确认原版和实际新版均获准时才返回 409 Recheck。请回到原会话，重新选择“另询最新版本”。无权或无法确认时不透露版本。已成功交付的回答按原版权限复核，固定 V4 的会话不受当前指针变化影响。

升级前暂停领取与提交，运行 openFileLaunches 的 migrate，增加来源会话、另询请求唯一约束和回答首次交付标记。未确认发送成功时继续核对当前条件。回退前关闭另询及相关会话访问，保留绑定，避免旧节点忽略新条件。

## 用型号和关键词查证

「BS-9 E003 冷却泵轴承温度上限」会在所选版本中匹配完整型号、报警编号和中文词语。只知道部件名时可问「绕组的温度上限是多少？」。条目和邻段须满足[指定文本查证规则](../knowledge/retrieval.md#指定版本文本查证)。同版无法唯一确定条目、编号不符或无法据此核实事故原因时提示证据不足。

补充邻段须单独启用 FileQa.Expand 并授予本人 QaConversation 的 Read，scope 和 content 均须可读。仍须逐项取得当前 FileRead.Check。任何一项失败时停止，拒绝和依赖故障不得当作缺证处理。仅查独立编号条款无需补全权限。

## 比较多个文件或版本

从 File Admin 依次选择手册 V2、V3 与维修记录 V1，进入同一会话，提问「比较 P017 冷却泵的压力上限和适用范围」。也可以只问「对比冷却泵压力上限」。保留选择顺序，同一文件同一版只占一项。助手只查这些版本，每版独立查找[可核验条款](../knowledge/retrieval.md#指定版本文本查证)。不同版本即使同名、内容相同，也有各自的依据。

每版事实给出条款对象、指标、数值、单位和可确认的适用范围。没有范围时明确说明。所有选项都能核验且对象、指标和单位相同时，才说明数值一致或不同。冲突时并列展示，不按发布时间决定优先级。缺证时指出未通过核验的选择序号，不推断整组结论。指标或单位不一致时不作换算。只有获准查看引用时才显示原始位置。

差异说明沿用各条事实的证据编号。摘录仅放在对应事实或独立引用中。重新生成时原依据逐项重绑一次。检索、模型出站、发布和再次获取结果时整组复核，任一项失效都停止，返回 File Admin 重新选择。

## 装配与数据

对启动存储调用 migrate 后，以最小权限运行。在 createAssistantApp 的 fileLaunches 下显式注入 answers，提供 Knowledge 的 processing.get、processing.revision 和 Model 的受信路由、部署、授权与发送配置。默认不启用。隔离[测试宿主](../../../nodejs/services/ai-api/test/file-launch.mjs)在兑换后用受控 prepare 向 Knowledge 的统一处理器登记已授权输入，实际从 File 取得 UTF-8 文本，保留空行。使用租户、用户、用途、策略、原版双 ID 和解析器修订隔离。未写共享索引。提问只读取已就绪结果，不从模型或用户接受候选。未配置后台任务时未就绪资料停止处理。启用[等待与恢复](file-jobs.md#指定文本等待与恢复)后，未就绪的 TXT、Markdown 与文字层 PDF 版本提交到同一条处理队列，Worker 只按问答用途获取原文，预览仍须本人在线重新申请。

每轮在当前执行登记真实调用、解析修订、原始行、内容指纹和证据。问题和最小候选均以 Restricted 进入 Model。出站前再查当前授权。部署不适用时停止，不切换到普通模型。数字、单位和证据归属一致才向用户交付结构化事实。原始陈述和未采纳证据不进入快照与回放。

本人会话按 requestId 防重，成功重试返回原 Run，同编号异参冲突。PostgreSQL 的 assistant.file_runs 保留受限提问、执行快照和已采纳证据。运行中并发重试遇到占用返回冲突。升级前停止提交和领取，运行 openFileLaunches.migrate 增加 deadline、model_sent 和未完成执行索引。新在线执行保留五分钟，模型出站前只允许原执行登记一次。明确未外发且报错才释放占用。外发结果不明或发布失败保留原执行，读回 Failed / unavailable。逾期或旧版遗留的空快照由读取、重试、删除和待办补查收尾，迟到结果无法覆盖终态。回退先关闭新增入口并停止模型发送，保留受保护记录。仅适用于隔离验证，参见[复验命令](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定文本版本问答)。

## 原文摘录

显式配置 `answers.excerpts` 为 true 采用[初始额度](evidence.md#原文摘录额度)。也可传入整数配置 `{ single: 80, answer: 200, cumulative: 1000, percent: 10 }`。单条不能超过引用契约的 80 字符。发布前核对 `FileQa.Evidence` 的 excerpt 读取授权及独立的 [FileQa.Meter](../../iam/authorization/file-qa-online.md#原文计量)。不配置摘录或计量未获准时保留独立事实与定位。

在 [Assistant](../../../nodejs/modules/assistant/core/src/disclosure.ts) 的启动迁移中建立独立账本 assistant.file_disclosures。只在空白隔离环境或已确认历史完整的实例启用。以租户、本人、文件和版本为键，用原版可见 Unicode 码点的零基位置去重。TXT 排除换行、控制及默认不可见字符。映射指纹固定规范化换行后的原始行序，重解析后无法可靠对应时不取新原文。未提供映射的旧证据只给事实和定位。

同一回答先核对整组同版原文上限，再按实际要发送的片段预占。历史、快照、引用和 SSE 回放各自授权，水位前的帧不计入本次发送。预占事务按版本排序锁定，提交后才写响应。服务完成响应时合并首次交付的位置，确定未发送则释放。异常中断、结算失败或未确认预占不自动超时释放，暂停新摘录。摘录额满仍可回答独立事实。回退先关闭摘录开关，保留账本及未结预占。删除普通会话或结束临时会话只关闭会话及其执行的访问，不重置额度。不同设备、重新登录、分支、重放、撤权再授、回收还原、重解析和索引重建沿用原版记录。

## 披露记录清理

独立[授权](../../iam/authorization/file-qa-online.md#披露记录清理)后，隔离任务宿主以 [fileDisclosureWorker](../../../nodejs/services/ai-api/src/file-job-execution.ts) 装配 [cleanupDisclosures](../../../nodejs/modules/assistant/core/src/disclosure-cleanup.ts)，传入受限账本数据库、可信租户和 [retirementAuthority](../../../nodejs/packages/file-access/src/retirement.ts)。执行器配置含固定 HTTPS 根地址 issuer、authority、origin，可信 tenant、Assistant 目录 revision，清理客户端 clientId、secret 以及独立的 admission、data 执行器凭据。默认不启动。清理角色仅需该租户账本中 tenant、file、version 的查询与对应行的删除权限。不得将配置或凭据交给浏览器、模型或其他任务。

任务按账本已有双 ID 分页读取，在数据库事务外逐版请求[永久删除确认](../../file/authorization/file-qa-online.md#永久删除确认)。只有返回双 ID 完全一致、retired 为 true 且再次获准时，单次原子删除该租户该版全部主体记录。超时、拒绝或异常停止本轮，保留未确认记录。新一轮从头复查，重复删除幂等。回退先停调度，保留账本和 File 凭据。

## 原版行预览

在隔离助手站点的执行器 Operations 登记 FileQa.Preview。按本人 self 授予 Assistant.FileQa.Preview 与 lines、pageImage 读取权，并完成 [IAM 委派](../../iam/authorization/file-qa-online.md#在线行预览)和 [File 版本授权](../../file/authorization/file-qa-online.md#受控行预览)。静态清单默认关闭。会话的 X-Nexus-Actions 返回操作提示。点击时重新核对本人、原执行、证据归属、原范围和双方当前资格。服务端只从已采纳证据取版本、起止行，拒绝额外路径参数或查询条件。

侧边阅读器显示原始行号，高亮温度条款。Markdown 的相邻标题由 File 随预览范围交付。未取得预览资格时不会把标题原文写入引用定位。关闭后清空，重开重新读取。预览失败仍可查看另行获准的独立事实和结构定位。预览不授予原件下载，也不能阻止截图。回退时停用 FileQa.Preview 和委派与目标操作，保留问答历史和独立计量。

## 原版下载

在隔离助手站点 Operations 登记 FileQa.Download，为本人角色授予 Assistant.FileQa.Download、QaConversation 的 Read / download、self 范围以及 fileName 和 content 的 plain 权限。另按 [IAM 委派](../../iam/authorization/file-qa-online.md#在线原件下载)和 [File 许可](../../file/authorization/file-qa-online.md#同版原件下载)分别配置。清单默认关闭。回退先停用下载入口，再撤销专用委派和目标许可。

X-Nexus-Actions 仅提示助手操作。页面在引用旁显示「下载原件」。每次点击按当次在线身份重新核验 FileQa.Download、本人 Run、所选各版问答资格和 FileQa.Evidence。文件与版本只取自已完成回答实际采纳的证据，不能从请求传入。换版或再次打开旧会话仍取同一原版。预览和下载各自独立。

助手校验成功状态、附件名、类型和完整长度后才返回原始字节。沿用隔离问答支持的最大文件范围，缓冲上限 16 MiB。失败不附带下载头、地址或部分内容。浏览器仅用临时对象地址保存成功响应，随后释放。拒绝后移除本次引用的下载按钮。

## 可见正文和原版定位

Markdown 使用 markdown-lines-v2。解析和计量均保留原行号，单行及跨行 HTML 注释所在行按空行处理。混合注释和正文时整行排除，避免把不连续文字作为原文交付。站点与执行器同步升级解析修订，旧产物不得当作新修订读取。原有计量账本继续保留。

PDF 图形只影响覆盖提示。纯文字与带装饰图的相同文字条款都须确认完整编号、温度上限及问题中的限定。不能匹配型号、指标或依赖未分析图形时提示缺证。另询最新在首次事件响应和快照上均保留 Recheck，交付前换版时提示重新检查。

## 原版单页预览

隔离环境在站点和 Worker 同时装配 [selectedParser](../../../nodejs/modules/knowledge/core/src/pages.ts)，用受信的 python 与 script 绝对路径指向[本地解析进程](../../../fast-api/page-reader/README.md#指定版-pdf)。问答用途只提取可靠文字。图纸、照片和扫描页不参与分析，已核验事实与覆盖限制一同保存和回放。纯扫描件按 unsupported 拒绝。当前只查证能独立确认的编号上限条款。没有稳定的原文计量映射时只给出事实与位置。

按[在线页面授权](../../iam/authorization/file-qa-online.md#在线页面预览)启用 [File 单页渲染](../../file/authorization/file-qa-online.md#受控单页预览)。助手站点的同一个 FileQa.Preview 操作要求本人 self、lines 与 pageImage 可读，响应按证据类型互斥。File 的目标操作、字段与预览许可另行核验。升级前核对已有覆盖，在未授权环境保持关闭。

FileQa.Evidence 返回 kind=page、原始物理页码和精度。区域可靠时带旋转显示后相对左上角的归一化矩形。侧窗每次打开只请求已采纳证据的预览地址，接收 no-store 的单页 PNG。仅页级精度时不画框。关闭即释放临时图片，重新打开时重新核权。无预览许可时不交付页图。回退先停用 FileRead.Page 并撤销绑定，保留原版记录。
