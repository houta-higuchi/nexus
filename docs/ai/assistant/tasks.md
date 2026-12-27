# 企业 AI 助手实施阶段与自动化验收

[隔离部署与恢复](deployment.md) · [评审决策](requirements.md) · [架构与依赖](../architecture.md) · [质量样本](../evaluation/design.md) · [工程规范](../../../nodejs/AGENTS.md)

**[指定文件问答](changes/0099-integration.md)已通过首批隔离验收。** 真实 SSO、IAM、File、网关与助手贯通 File Admin 选版、等待、回答、原版核验与撤权。首批仅限获准文字层 PDF、TXT 和 Markdown。[本人私有 TXT](changes/0110-30-real.md)和[受控目录 CSV 统计](changes/0109-40-real.md)另有独立的隔离联调。均使用合成资料，涉及模型的场景使用受控接收端。未接入企业资料，生产保持关闭。完整 Phase 2 仍为 BLOCKED。

[原始集成记录](changes/0061-integration.md)的 [47 张工单](../../../.scratch/ai-assistant/issues/)中，40 张的验收项已全部勾选。共 143 项，已勾选 127 项，原未勾选的 7 张共 16 项。按[增量规格](../../../.scratch/ai-file-qa/spec.md#out-of-scope)保留原勾选和历史，后续证据见下表及[本轮集成记录](changes/0114-integration.md)。工单条件、T01～T25 场景和测试执行次数分别统计。H5 为工单 18 追加一项、工单 32 追加两项双端验收后，前 47 张共 146 项，其中 127 项已勾选。[工单 48～54](#h5-验收环境)单列。

## 隔离登录及授权

主线 `614142da` 经 `aa62be91` 合入。IAM 授权工单 [31 机器身份](../../../.scratch/iam-authorization/issues/31-machine-identities.md)、[33 单记录委派](../../../.scratch/iam-authorization/issues/33-delegated-calls.md)、[34 任务身份](../../../.scratch/iam-authorization/issues/34-task-identity.md)、[42 检索范围](../../../.scratch/iam-authorization/issues/42-retrieval-scope.md)、[43 站点迁移](../../../.scratch/iam-authorization/issues/43-file-migration.md)已完成隔离验收。42 使用合成索引，43 在 Testing 按指定文件 ID 验证。AI 的[文件访问客户端](changes/0056-17-iam.md)已与真实 IAM 验证机器令牌、报告附件委派和任务准入。任务关系不能充当跨服务证明。身份不可确认时不得回退到管理员、索引账号或提交者标识。

[工单 33](../../../.scratch/ai-assistant/issues/33-capability-directory.md)在[AI Admin 站点](changes/0058-33-sso.md)独立验证登录。管理员只读合成工具目录，普通助手用户无管理应用准入。仅有站点准入的用户和已撤权的管理员均不能通过网关或直调读取。发布写入未开放。

### T06 个人会话复验范围

- [工单 10](../../../.scratch/ai-assistant/issues/10-personal-chat.md)使用 [Personal 的五个入口](sso.md)。两名用户通过真实 SSO 进入助手。一人选择助手与模型模式，逐段收到回答，刷新没有重复提交。另一人读取会话和订阅事件均被拒。同一登录双标签页同参重试返回原 Run，异参复用返回 409。经网关和直调提交未开放用途均不新增 Run。
- [History 专项](changes/0060-t06.md)在独立测试库单独发布九个操作，通过 Chrome 内同源 HTTP 和 SSE 验证搜索、重命名、置顶、归档、删除、编辑与追问的分支祖先、临时会话隔离、越权与撤权。关页后从任务列表返回本人原会话的同一等待项。首发页面仍隐藏这些操作，未接入长期记忆、后台执行与完成通知。
- 无证据时重生成返回 `409 reanalyze`，重新分析保留原分支。[工单 29](../../../.scratch/ai-assistant/issues/29-regeneration.md)已在[合成场景](changes/0033-29-regeneration.md)及[真实 SSO 的隔离文件会话](changes/0092-regeneration.md)成功复用原证据。后者由 IAM、File 逐版授权，仅限指定文本，不扩大个人会话和任务权限。

## 原工单基线与真实联调条件

条目号取原票编号和验收条件在票内的顺序，保留已勾选项所在的序号。表中 16 项均有对应的隔离证据，部分条件由多个用例分别验证。原票计数不随补验变化。各项只说明记录所列基线上的实际观察，评审问题和最终回归单列于[集成记录](changes/0114-integration.md)。

| 原条目 | 隔离结果 | 证据 |
| --- | --- | --- |
| [17.1](../../../.scratch/ai-assistant/issues/17-file-authorization.md) | 在线委派、索引机器和代用户任务分别读取同一 V3。逐项撤回用户、服务和机器许可，按主体及用途核对授权交集 | [同版读取和两跳审计](changes/0079-same-version-access.md) |
| 17.2 | IAM 决策后收窄索引权限，本次读取成功，下次经网关及直调均拒绝。另验撤权后 Worker 重启恢复和重试、伪造主体与任务号均被拒绝 | [索引快照与任务](changes/0079-same-version-access.md)、[在线委派](changes/0074-online-delegation.md) |
| 17.3 | 预热后换窄权限用户返回 404，授权中断返回 503。拒绝时未返回文件名、内容、下载地址或重定向 | [预热换人](changes/0079-same-version-access.md)、[原件下载](changes/0089-original-download.md) |
| [18.1](../../../.scratch/ai-assistant/issues/18-file-launch.md) | 桌面双选 TXT V3、Markdown V1，跨站仅传启动标识。手机另选同一文件 V3、V2。核对范围、版本和提交顺序 | [桌面双选](changes/0103-18-real-launch.md)、[手机问答](changes/0082-text-answer.md)、[双屏跳转](changes/0078-file-launch.md) |
| 18.2 | 错误来源、目标或主体被拒绝。版本失效、撤权或首次兑换恰满 120 秒须重选。过期重试未新增会话、读取或送模 | [启动](changes/0078-file-launch.md)、[整组失效](changes/0081-multiple-file-launch.md)、[时钟控制](changes/0103-18-real-launch.md) |
| 18.3 | 双屏十项有序选择，展示与提交一致。空选择、缺版本、换版或额外加入未经授权文件均不能扩大范围 | [多选](changes/0081-multiple-file-launch.md)、[启动实参](changes/0101-launch-argument-denial.md)、[提问](changes/0082-text-answer.md) |
| [20.1](../../../.scratch/ai-assistant/issues/20-file-wait.md) | TXT 等待期间发布 V4，模型只收到一次 V3 的依据。重新登录，从原 Run 打开 V3 第 4 行并核对高亮 | [等待与同版预览](changes/0104-20-wait-preview.md) |
| [30.1](../../../.scratch/ai-assistant/issues/30-private-attachments.md) | 桌面、小屏分别选择、拖放和粘贴单份 TXT。经 File 创建后按同版回答，核对第 2 行和下载字节 | [附件正向联调](changes/0110-30-real.md) |
| 30.2 | 同角色另一人持标识查看、下载或复用均返回 404。普通列表、搜索、索引专机和默认库对账只命中普通样本 | [账号与来源隔离](changes/0110-30-real.md) |
| 30.3 | 本人另开会话复用须复核，期限不重置。满 24 小时拒绝访问，清理失败后补扫，旧页隐藏。未装配时无上传请求 | [到期、补扫与入口关闭](changes/0110-30-real.md) |
| [31.1](../../../.scratch/ai-assistant/issues/31-revocation.md) | 宽权限用户预热两份手册，窄权限用户仅能使用其中一版。分别在启动、恢复、重试、工具、重排、推理、发布和交付时撤权，核对实际出站次数及受限标记 | [同一解析产物跨账号复验](changes/0111-31-warm-revocation.md) |
| 31.2 | 撤权后检查历史、分支、搜索、引用、下载、重生成、快照和 SSE 回放，受限正文、标题和派生摘要均未交付 | [历史裁剪](changes/0093-revoked-history.md)、[下载](changes/0089-original-download.md)、[T10](changes/0094-revocation-t10.md) |
| [32.1](../../../.scratch/ai-assistant/issues/32-file-qa-milestone.md) | File Admin 仅选 V3，询问 E001 时先等待。核对 V2、近似编号和无权手册未干扰本次回答 | [PDF 里程碑](changes/0095-milestone-t16.md)、[复验](changes/0112-32-r4.md) |
| 32.3 | 事故原因缺证未新增送模，另询最新等待 V4 后答 80℃。V3 等待时撤权阻止送模，回答后撤权阻止历史、搜索、回放和下载 | [T16 分段复验](changes/0112-32-r4.md) |
| 32.4 | 同一 Run 关联浏览器、File 审计、模型证据和事件。R4 补充方漏通知后补查、重连仅一次回答和一个终态，取消方仅一个终态，重复唤醒无新读取或送模 | [中断接管](changes/0098-review-fixes.md)、[R4 重连](changes/0112-32-r4.md) |
| [40.1](../../../.scratch/ai-assistant/issues/40-stable-manifest.md) | 两目录三次命中，去重为两份 CSV。页间发布 V2，原清单仍读 V1，总数和结束标记一致，新清单才读 V2 | [T20 跨页换版](changes/0109-40-real.md) |

### 单列的已勾选专项

- [原 25](../../../.scratch/ai-assistant/issues/25-source-sync.md) 的第 1、2 项在单租户下对接真实 File、RabbitMQ 和 Node，验证[重复和乱序事件](changes/0077-source-events.md)、[漏删、恢复和完整对账](changes/0080-source-reconciliation.md)。逐类变更和规则与权限同时变化的组合仍见[受控用例](../../../nodejs/modules/knowledge/core/test/source-sync.test.mjs)。第 3 项由独立 FileQa 验证[固定 V3、等待 V4 和防止 V5 换版误答](changes/0084-latest.md)。来源同步与指定版读取分开验证，未贯通企业知识库检索。
- [原 29](../../../.scratch/ai-assistant/issues/29-regeneration.md) 的[真实 SSO 复用](changes/0092-regeneration.md)在独立 FileQa 保留原分支，新回答重新关联同版同位置证据，未重复检索或计算。缺证时需确认范围再分析，跨人、跨会话或夹带新范围均拒绝。个人会话仍未因此获得文件用途。

### 各专项的适用范围

- [批准 A](changes/0105-remaining-approval.md) 仅限单租户本人上传一份不超过 1 MiB 的合成 UTF-8 TXT。File 成功提交起保留 24 小时。与指定文件问答、个人会话和知识库检索分开授权，禁止混选。
- [批准 B](changes/0105-remaining-approval.md) 属于 Phase 4 的 T20。仅经独立 API 对两个受控目录的合成 CSV 统计 E001 严格超过 75℃ 的读数。[实测](changes/0109-40-real.md)缺页或缺测只交付允许的部分结果，满 15 分钟、撤权或依赖故障均不披露计数。未验收通用盘点或完整 Phase 4。
- 真实业务服务、模型供应商和生产留存须在相应服务接通后复验。开发 Runner 的结果不放行生产动态代码，评测基线不设未获确认的质量阈值。

## 指定文件问答的独立验收

[Q242](requirements.md)允许指定文件问答在完整 Phase 2 前独立验收。[验收证据与基线](changes/0095-milestone-t16.md#验收证据范围)按[跨模块交接](file-qa-handoff.md)逐项核对了下列条件。原 T16 在首次领取前重启。[补充验证](changes/0098-review-fixes.md)覆盖解析途中进程中断、租约到期后接管和完成通知并发重投。

- 工单 17 及真实 T10 通过后方可接入企业资料。工单 18、20 贯通真实选版、等待、恢复和同版原文读取。工单 31 贯通逐环节撤权。
- 按实际开放范围验证 T11～T15。T11 验证启动并确认私有附件入口关闭。T12 验证共享等待、独立取消、恢复、指定版本与另询最新。T13 按[首批格式](../knowledge/processing.md)逐项运行。T14 按[首批检索范围](../knowledge/retrieval.md)验证获准候选、版本和邻段补全。完整混合检索和换代回退另行验收。[T10](changes/0094-revocation-t10.md)已独立验证重排前撤权。T15 检验事实、引用和撤权后的派生内容。
- 组织授权测试用同一角色在两厂的不同分配，覆盖缺失分配来源、组织错配、约束无法解释及最后一项有效许可被撤回。核对 File 无越界交付，不能沿用旧角色或由 AI 自报的范围。
- 首批检索对照近似编号、同文件两版、跨文件冲突和越权邻段。核对发往模型的上下文与引用，验证未触发向量或跨库检索。PDF 覆盖文字、装饰图、设备图纸、部分扫描和纯扫描五种情况。检查 OCR 调用次数为零，未分析的内容不得作为事实或“没有记载”的依据。
- 工单 29 用真实 SSO、IAM、File 下获准的隔离手册重生成。验证原分支保留、新证据标识、无重复检索计算、相同原文位置不重复计量和撤权后拒绝。无需为此额外开放业务工具。
- 工单 32 完整执行 T16 并重跑 R4。按同一 Run 关联浏览器、File、模型和事件，核对恢复、唯一终态及无重复副作用。

工单 25、30、40 的专项结果见上文。仅启用指定文件问答时，其他入口仍关闭。[完整 T14](../knowledge/retrieval.md) 的向量与混合召回、重排故障、索引切换和回退仍需在真实授权链路另验。隔离重排撤权和合成检索回归不能替代该项验收。

H5 的 T26～T28 计划见 [H5 记录](changes/0005-h5.md)，合入结果见[双端集成](changes/0117-h5-merge.md)。

## 路径与并行依赖

| 阶段 | 可交付结果 | 开放条件 |
| --- | --- | --- |
| Phase 0 | 可丢弃的技术原型与选型证据 | T01～T05、T26。验证移动端环境。明确 Pi 接入和恢复可行性，未通过的候选需记录替代路线 |
| Phase 1 | 基础单 Agent、个人会话、受控 Tool、最小模型和追踪能力 | T06～T09、T27。交付双端基础对话。仅用合成资料验证尚未具备真实授权的能力 |
| **Phase 2** | **首个正式里程碑为指定文件问答**，完整阶段还包括知识库同步和私有附件 | 里程碑按上文独立验收。完整阶段须通过 T10～T16、T28。双端同步验收。T10 为企业数据接入前提。每种开放格式须通过对应测试 |
| Phase 3 | AI Admin 配置发布、工具与技能治理、模型治理 | T17～T19。此前用受控的部署配置提供最小能力 |
| Phase 4 | 可复核的全量分析和隔离计算 | T20～T22。清单不可靠时禁用全量结论，隔离失败时关闭动态执行 |
| Phase 5 | 长期记忆、案例回归、持续优化 | T23～T25。先验证删除、权限和质量，再扩大使用范围 |

从 Phase 0 起并行协调 [IAM P7 和 P9](../../iam/authorization/tasks.md) 与 [File 契约](../knowledge/design.md)。先用替身验证协议，再用真实授权实现和隔离数据验证。未完成委派、执行身份或文件级授权时，保留开发环境，不用管理员、索引账号或提交者 ID 代替用户。私有附件依赖 File 受控业务附件能力，缺失时入口保持关闭。稳定清单是全量统计的前提，普通指定文件阅读无需等待清单功能。

各阶段可用合成资料并行开发。真实服务接入按 [File 契约边界](../knowledge/design.md)复核。只有全量统计依赖稳定清单，普通指定版本阅读可单独验收。

## 测试矩阵

类型缩写为 U（Unit Test）、I（Integration Test）、S（Static Analysis）、B（Build Verification）。每期重跑受影响包构建、依赖检查和已覆盖的回归集。浏览器场景通过自动化集成测试断言。

| 编号 | 类型 | 输入与可观察结果 |
| --- | --- | --- |
| T01 | B、S | 锁定 Node、pnpm、Pi 及 NestJS 版本。单独构建契约、实现和最小宿主。故意跨包导入实现、循环依赖、泄漏 Pi 类型的样例均被拦截 |
| T02 | I | NestJS + Fastify 装配 Pi Agent 与模型适配器。可控模型先请求新登记的工具再回答。变更下一轮上下文和工具集合，核对实际发送内容、调用顺序及流式事件 |
| T03 | I | 同轮两次读取，一次完成、一次等待。分别在登记前、落盘后、通知后中断，注入丢失和重复通知。恢复后按原 ID 补齐，已完成调用计数为一，旧租约不能提交 |
| T04 | I | 断开 SSE、重复续订、过期游标、立即补充、排队及取消竞态。核对快照水位、事件去重、补充生效轮次、队列顺序和唯一终态 |
| T05 | I | 合成扫描页、表格和大文件验证解析定位与资源消耗。独立开发 Runner 用合成数据验证离线计算、超限中止和清理。分别记录可用格式与隔离候选 |
| T06 | I | 两个用户通过 SSO 访问个人会话。编辑、追问、重新生成和重新分析产生正确分支。跨用户访问被拒，双标签提交只创建一个活跃 Run |
| T07 | U、I | 注册合成设备查询和固定规则工具。非法参数、越权、停用和超预算均不触发业务调用。部分结果带覆盖数，未知结果不自动重做，设备查询不访问 Knowledge |
| T08 | U、I | 外部模型请求受限资料时检查出站捕获。无匹配内部模型则停止。注入限流和流式失败，核对重试、预留、结算、每次尝试及无重复输出 |
| T09 | I、S | 从反馈定位 Run、轮次、工具、路由及错误。日志与事件中搜不到预置的敏感标记。禁用追踪采样仍有完整用量记录 |
| T10 | I | IAM 与 File 联调覆盖用户委派、索引机器和任务恢复。对同一资源在等待、重排、外发、回放和下载前撤权，后续独立操作拒绝。授权服务不可用时不泄漏来源 |
| T11 | I | 从 File Admin 带明确版本启动。覆盖同文件两版、1 和 10 个版本、空选择、11 个不同版本、重复项和双标签兑换。过期、错用户和失效选择均不能扩大范围。桌面私有附件在其他账户、企业搜索和默认入库列表不可见 |
| T12 | I | 同一版本两人等待，取消其一，另一人恢复。乱序、漏发和重复版本通知经对账收敛。处理 V2 时问最新只能等待，不能回退 V1 或绕过队列 |
| T13 | U、I | 逐项运行[格式表](../knowledge/processing.md)和 R1。核对页区、章节、单元格、行、对象及原图。低置信数字与失效公式不能悄悄进入计算 |
| T14 | I | 运行 R2。对比精确编号、词法、向量与混合结果。断开重排、切换索引并回滚，核对授权候选、索引空间、适用版本及降级标记 |
| T15 | U、I | 运行 R0、R3。把 75℃ 改成 85℃，替换为未知 ID 或其他 Run 引用，检查所有 SSE 帧和快照均无错误陈述。撤权后搜索、摘要与阅读器均隐藏相关内容 |
| T16 | I | 贯通下文首个里程碑，抓取 File、模型、事件及浏览器输出，关联同一 Run。重跑 R4，检查重启后结果和引用位置 |
| T17 | I | 部署 Local 工具和导入 HTTP 操作，测试、启用、停用及不兼容更新。下一次请求仅发现已启用的授权版本，旧实例心跳不能覆盖人工停用 |
| T18 | U、I | 发布两个技能并指定其一。缺必需工具、路径越界和包内脚本被拦截。回滚后新任务加载指定版本，进行中任务遵守紧急停用 |
| T19 | I | 非管理员无法变更策略。授权管理员发布或回滚助手和模型配置，核对审计、并发配额、各用途部署及价格版本，密钥不回显 |
| T20 | I | 两个目录共享同一文件，翻页期间新增版本。按截止清单去重，核对总数。已过期或缺一页时拒绝全量结论 |
| T21 | I | 逐项验证 Runner 无外网、无宿主数据、无凭据、输入只读和资源限额。超时或异常退出后无残留，另一 Run 读不到临时内容 |
| T22 | U、I | 运行 R5。固定时区重算已知数据集，核对行映射、覆盖率、结果、图表和修复上限。修改一个筛选条件后只重算依赖它的产物 |
| T23 | U、I | 运行 R6。缩小范围、切换分支、修改和清除偏好后检查实际模型请求。临时会话不读写长期记忆，已撤权摘要不能通过缓存返回 |
| T24 | I | 从脱敏反馈构建可复现样本，同条件比较两配置，插入错误引用使发布检查失败。复跑不能产生业务副作用 |
| T25 | I、B | 按相同样本及预算对照延迟、完成率、费用与质量。记录基线、阈值和偏差，构建仅装配选定模块的宿主，验证可独立替换适配器 |
| T26 | I、B | 构建移动原型，在四类浏览环境验证登录回跳路径、软键盘、安全区域、流式中断与前台恢复，记录环境及自动化限制 |
| T27 | I、S、B | 构建同一助手的两套视图。验证登录、主题、抽屉、中文输入、消息渲染、助手切换、任务控制、弱网恢复与换号隔离 |
| T28 | I | 从手机选择已有文件和知识库，跨设备继续同一任务，全屏核验指定版本后返回原消息。撤权及授权故障后受限内容不可见 |

## H5 验收环境

[专项设计](h5.md)对应以下七张[前端与自动化测试工单](changes/0007-h5-tickets.md)。表内只列直接前置。已规划的服务能力用于联调。

| 阶段 | 工单 | 直接前置 | 验收 |
| --- | --- | --- | --- |
| Phase 0 | [48 技术原型验证](../../../.scratch/ai-assistant/issues/48-h5-probe.md) | 无 | T26 |
| Phase 1 | [49 登录与基础对话](../../../.scratch/ai-assistant/issues/49-h5-chat.md) | 10、48 | T27 |
| Phase 1 | [51 历史会话管理](../../../.scratch/ai-assistant/issues/51-h5-history.md) | 11、49 | T27 |
| Phase 1 | [52 任务控制与跨设备接续](../../../.scratch/ai-assistant/issues/52-h5-tasks.md) | 14、49 | T27 |
| Phase 1 | [53 回答反馈](../../../.scratch/ai-assistant/issues/53-h5-feedback.md) | 16、49 | T27 |
| Phase 2 | [50 引用阅读与重新生成](../../../.scratch/ai-assistant/issues/50-h5-evidence.md) | 21、29、49 | T28 |
| Phase 2 | [54 文件与知识库选择](../../../.scratch/ai-assistant/issues/54-h5-sources.md) | 20、24、49 | T28 |

[H5 集成结果](changes/0100-h5-implementation.md)按提交列出桌面 Chrome 与隔离 IAM 复验。七张专项工单的 30 项条件已勾选 9 项，缺少真实宿主或服务的场景仍为 **BLOCKED**。

同一验收编号下的工单共同覆盖该项。T27 包含复制、评价和错误反馈，须在 Phase 1 验收。[32 双端回归](../../../.scratch/ai-assistant/issues/32-file-qa-milestone.md)依赖 31、50、51、52、54，验证 T16。Phase 3～5 回归受影响的双端能力。

iOS Safari、Android Chrome、企业微信及钉钉内置浏览器分别记录系统、宿主版本和自动化结果。T26 可用合成内容和模拟回跳。T27、T28 在各目标环境自动验证真实 SSO 回跳、输入、恢复及相应业务链路。桌面缩窄视口仅作布局回归。缺少工程、设备或必要服务时对应项记 BLOCKED。若必需验收无法归入四类自动化测试，设计阶段返回 `needs_input`。

## T16 的最小验收故事

主场景的用户同时获准对 V3 提问和在线预览。另用仅有问答许可的用户验证[证据展示范围](evidence.md)，允许核验后的回答、获准定位和必要短摘录，禁止交付整页、截图或原件。两组场景均须独立复核各自用途。仅问答场景还须验证单条、单次回答和累计额度的边界，覆盖正文与引用重叠、跨会话和设备、分支及重新生成。

1. File Admin 中选择设备手册 V3，设为“仅选中资料”。V3 第 32 页的 E001 上限为 75℃，V2 和另一本无权手册写有不同值。问“E001 上限是多少”。
2. V3 正在解析。界面显示等待，断线并重启 Worker，期间发布 V4。完成后恢复同一任务，仍用明确选中的 V3。只展示有依据的 75℃，点击引用打开 V3 第 32 页并定位原文。
3. 追问材料未记载的事故原因，返回证据不足。撤销 V3 访问权后再次打开历史或重连，受限正文、标题、片段和下载均不可取得。另测用户主动选择最新版本，此时必须等待 V4 就绪。
4. 在电脑发问后用同一用户在手机打开该消息。切后台再返回，同一 Run 只交付一次答案。手机全屏查看 V3 第 32 页后返回原消息，追问在电脑端可见。另测手机选择 V3 并限定仅选中资料后发问、电脑停止，以及撤权后双端重连。

**相关边界用例（Integration Test）**

- 使用未入库的授权文件另询最新，确认原会话不变、另开会话按需解析且不建立共享索引。等待 V4 期间发布 V5，核对停止交付并提示重查，没有自动追版。另测当前版不可见时不泄漏版本信息。
- 仅获预览时检查 File 交付的是指定页或片段，下载原件须另行获准。仅获问答时，核对删除会话、临时会话结束、重新授权和重跑解析后的累计额度，验证事实与摘录分开计量，无法核对历史位置时无新增原文。

**原型须给出结论的事项**　Pi Agent 能否接续未完成工具批次，流式事件与干预如何映射，运行时 Schema 如何与模型兼容，各格式解析质量与中文召回成本，隔离候选的兼容性及资源上限。若 Pi 接续失败，先对比同框架底层循环接口，再复审适配方案。不得据此直接增加第二套调度器。

## 隔离全量回归

业务代码基线 `efe66a10`，合成回归 23 组，全部通过，零跳过。前后端构建、类型与依赖检查通过。后续至 `a1bce44f` 新增 History 隔离测试、登记及说明。真实 IAM 专项与部署检查见[集成记录](changes/0061-integration.md)，未计入下表。

| 范围 | 通过次数 | 覆盖内容 |
| --- | ---: | --- |
| Python | 19 | 页区解析 5、解析实验 5、离线 Runner 3、隔离分析 6 |
| 独立检索实验 | 5 | 合成中文检索与候选边界 |
| Node.js 工作区 | 274 | 模块与组件 101、AI API 163、模型替换宿主 2、依赖及遥测检查 8 |
| 独立 PostgreSQL 检索复验 | 9 | 重跑 AI API 中默认用 PGlite 的检索与换代测试 |
| Chrome | 19 | AI Admin 2、AI 助手 17，含补充后排队、跨重启和 V3 第 32 页核验 |
| 合计 | 326 | 317 项不同用例，另有 9 次跨数据库复验 |

### 环境与数据

从仓库根目录在同一 Bash 会话执行。使用 [Node.js 24.19.0 与 pnpm 10.33.4](../../../nodejs/README.md)、Corepack、uv、Python 3.13、Chrome、OpenSSL、Tesseract 的 eng 和 chi_sim 数据。调整语言包路径。按[开发 Runner](../../../fast-api/runner-probe/README.md)准备基础镜像和独占的本地 Docker 引擎，支持 cgroup v2 与 seccomp。仅用合成资料。本次使用 PostgreSQL 16.14、pgvector 0.8.2。数据库绑定本机随机端口，退出该 Bash 会话时删除。不要指向已有数据库。

```bash
set -euo pipefail
export npm_config_workspace_concurrency=1 OTEL_TRACES_SAMPLER=always_off
export TESSDATA_PREFIX=/usr/local/share/tessdata
export NEXUS_PAGE_READER="$PWD/fast-api/page-reader"
unset NEXUS_R2_TEST_URL
for project in page-reader probes/document-parsing; do
  (
    cd "fast-api/$project"
    uv sync --frozen --python 3.13
    uv run --frozen python -m compileall -q ./*.py
    uv run --frozen python -m unittest -v
  )
done
(
  cd fast-api/runner-probe
  DOCKER_BUILDKIT=0 docker build --network=none -t nexus-runner-probe:dev .
  DOCKER_BUILDKIT=0 docker build --network=none -f Dockerfile.analysis -t nexus-analysis:dev .
  python3 -m compileall -q ./*.py
  python3 -m unittest -v test_runner
  python3 -m unittest -v test_analysis
)
ANALYSIS_TEST_IMAGE=$(docker image inspect --format '{{.Id}}' nexus-analysis:dev)
export ANALYSIS_TEST_IMAGE
(
  cd nodejs/probes/document-retrieval
  pnpm --ignore-workspace install --frozen-lockfile
  pnpm run build
  node --test --test-reporter=tap --test-concurrency=1 dist/retrieval.test.js
)
```

### 数据库与工作区

```bash
password=$(openssl rand -hex 18)
cid=$(docker run --detach --rm --publish 127.0.0.1::5432 \
  -e POSTGRES_PASSWORD="$password" -e POSTGRES_DB=assistant pgvector/pgvector:pg16)
trap 'docker stop "$cid" >/dev/null' EXIT
for ((i=0;i<90;i++)); do
  if docker exec "$cid" pg_isready -h 127.0.0.1 -U postgres -d assistant >/dev/null; then break; fi
  sleep 1
done
docker exec "$cid" pg_isready -h 127.0.0.1 -U postgres -d assistant
docker exec "$cid" createdb -U postgres retrieval
docker exec "$cid" psql -v ON_ERROR_STOP=1 -U postgres -d retrieval \
  -c "CREATE EXTENSION vector" \
  -c "SELECT current_setting('server_version'), extversion FROM pg_extension WHERE extname='vector'"
port=$(docker port "$cid" 5432/tcp | cut -d: -f2)
export ASSISTANT_TEST_DB="postgres://postgres:$password@127.0.0.1:$port/assistant"
(
  cd nodejs
  pnpm install --frozen-lockfile
  pnpm build
  pnpm typecheck
  pnpm check:deps
  NEXUS_R2_TEST_URL="postgres://postgres:$password@127.0.0.1:$port/retrieval" \
    node --test --test-reporter=tap --test-concurrency=1 services/ai-api/test/retrieval.test.mjs
  for manifest in modules/*/*/package.json packages/*/package.json services/*/package.json; do
    (cd "${manifest%/package.json}" && node --test --test-reporter=tap --test-concurrency=1 test/*.test.mjs)
  done
  node --test --test-reporter=tap --test-concurrency=1 scripts/*.test.mjs
)
```

### 两个前端

在工作区构建后执行，保留同一组数据库、解析和镜像变量。测试自行启动回环站点和浏览器，详见[助手说明](../../../apps/ai-assistant/README.md)及[管理后台说明](../../../apps/ai-admin/README.md)。

```bash
for app in ai-admin ai-assistant; do
  (
    cd "apps/$app"
    corepack pnpm install --frozen-lockfile
    corepack pnpm typecheck
    corepack pnpm build
    node --test --test-reporter=tap --test-concurrency=1 test/*.test.mjs
  )
done
docker stop "$cid" >/dev/null
trap - EXIT
unset ASSISTANT_TEST_DB password
```

核对各组实际运行数、错误和跳过项。Python 应输出 `OK`，各 TAP 汇总的 `fail`、`cancelled`、`skipped`、`todo` 均应为 0。缺少数据库、解析器、独立 Runner 或浏览器时，受影响的回归记为 **BLOCKED**，不能用命令退出码推断全部通过。
