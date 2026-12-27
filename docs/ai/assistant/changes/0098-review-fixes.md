# 0098 指定文件问答集成评审修复

## 变更背景

在 6042f78c 复核[增量规格](../../../../.scratch/ai-file-qa/spec.md)、[联合评审](../file-qa-review.md)及[批准范围](0073-file-qa-approval.md)后发现实现遗漏。按功能变更登记，沿用已确认的观察入口。

## 变更内容与范围

- WebGateway 补齐未切换时的 File 拦截，通过 HTTP 核对目标零到达。
- File 将输入关系校验放在契约、业务错误码映射放在 HTTP 边界，按分配批量匹配并在数据库分页。通过许可与选择接口验证非法输入、余权及跨页变化。
- Assistant 收回问答和交付规则，统一执行登记、选择校验与路由映射。通过执行、模型出站、重试和删除验证中断收尾。
- Node 按受控码识别授权故障，在委派、任务及来源对账边界拒绝歧义响应。通过 HTTP 和任务入口验证故障分类。
- 补验真实 T16 在途解析中断、租约接管和完成通知重投，更正 [0095](0095-milestone-t16.md) 的证据范围。
- File Admin 复用获准版本详情，助手按可见分支控制任务，事件首发保留另询最新的重查原因。通过页面和事件响应核验。
- 已确认重新分析在产物回收后复用等待流程。PDF 核验完整型号和所问指标，文字规则不因装饰图改变。Markdown 排除隐藏注释并维护原行计量。连续更正按最后编号保留限制条件。通过查证、计量、任务及恢复结果验证。

## 影响分析

沿用原有清单、独立身份和公开契约，保持未开放操作关闭。不扩大应用准入、角色、字段或资料范围。持久状态变更须在隔离环境验证迁移，未确认的外发不得因重试而重复执行。

## 不涉及范围

不修改原工单、历史记录或已批准 ADR，不接入企业资料，不修改共享或生产环境，不开放后续格式、私有附件、全库检索或统计。

## 评审项与复验入口

编号分别沿用 6042f78c 的两份初评。Node 路径相对 nodejs，Gateway 路径相对 [IAM 联调工程](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。

| 规范 | 修复与核对点 |
| --- | --- |
| 1 在线中断 | Assistant 在外发前按 Run 登记，五分钟内允许提交一次结果。丢失响应不重复外发。modules/assistant/core/test/file-history.test.mjs 覆盖子进程外发预留后退出、迟到提交、发布异常、同参重试、异参冲突及删除。 |
| 2 网关预判 | SessionMiddleware 在缺少接管标记时拒绝新增受控路由。Gateway/FileMigrationTests 逐条核对拒绝、响应及目标请求数。 |
| 3 凭据分类 | packages/file-access 的 iamDenial 同时核对状态、错误码和关联号。services/ai-api/test/file-job-verify.test.mjs、file-answer-processing.test.mjs 与 packages/file-access/test/online.test.mjs 核对 Caller、Revision、Subject、Operation、空响应以及重试保留的任务证明。 |
| 4 歧义响应 | 共用受限读取和严格解码，校验机器角色与主体非空 UUID、来源和决策标识类型。前述核对与委派测试以及 modules/knowledge/core/test/index-machine.test.mjs 注入重复字段，来源对账同用 decodeFileJson。 |
| 5 模块边界 | Assistant 的 submitFileQuestion、answerSelectedFiles、prepareDisclosure 和 selectedEvidence 负责分流、查证、发布和交付。Knowledge 的 findSelectedEvidence 负责资料匹配，宿主装配端口。modules/assistant/core/test/file-answer.test.mjs 验证出站前复核和拒绝发布。 |
| 6 查询范围 | EfCoreVersionGrantRepository 按授权连接后去重，窗口聚合计算修订，最多投影 51 项。按许可范围及分配批查，字段仅由精确匹配贡献。Gateway/FileSelectionTests 核对 101 个文件、重叠许可、三页唯一排序和变更失效。 |
| 7 契约 | File 的许可输入实现 IValidatableObject。FileSelectionInputTests 直接调用契约验证，不经过 MVC。HTTP 保留精确键检查。 |
| 8 异常 | File 以 VersionGrantErrorCodes 和 BusinessException 区分业务原因，由 VersionGrantStatus 保持统一 HTTP 合同。FileSelectionInputTests、VersionGrantErrorTests 和 Gateway/FileSelectionTests 分别核对内部错误码、公开错误及游标冲突。 |
| 判断 1 重复登记 | 在线与排队路径共用 claimFileRun，在同一请求唯一约束下核对原参数和结果。file-history.test.mjs 和 file-recovery.test.mjs 分别检查重放。 |
| 判断 2 重复分派 | services/ai-api/src/file-launch.ts 在同一组路由登记方法、路径、操作选择与输入检查，沿用清单核对脚本和站点联调。 |
| 判断 3 重复参数 | Assistant 内共用 file-selection.ts 的版本对、UUID 和选版校验，各操作保留独立实参约束。file-answer.test.mjs 与 file-jobs.test.mjs 核对顺序、版本和数量。 |

| 规格 | 修复与核对点 |
| --- | --- |
| 1 T16 | [主场景](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMilestoneBrowserTests.cs)在真实 PDF 解析后且产物尚未提交时确认等待，断开页面再中断进程。租约内拒绝重领。发布 V4，租约到期后按原任务接管。两个进程并发重投同一解析完成通知，按 Run、调用号和证据标识核验唯一模型请求、通知、终态与页码。 |
| 2 历史版 | 从资源管理器已见文件的“问答版本”或已知 UUID 进入原 Versions。Gateway/FileSelectionTests 验证仅有历史版时当前列表为空且详情仅列获准历史版，FileLaunchBrowserTests 从页面查找并启动。 |
| 3 回收后重新分析 | 确认后复用普通提问就绪检查与排队。file-answer-processing.test.mjs 调用 forget 后重新取同一版本，核对原分支和输入标识。 |
| 4 PDF 型号与指标 | modules/knowledge/core/test/pages.test.mjs 验证 E001-A 和 BS-90 E001 压力问题不能采纳 E001 温度条款。 |
| 5 Markdown 注释 | 解析修订升级为 markdown-lines-v2。modules/knowledge/core/test/text.test.mjs 核对多行及混合注释、计量与原行定位。 |
| 6 分支任务 | apps/ai-assistant/test/file-qa.test.mjs 在两个等待分支之间返回早先任务，核对轮询、补充及停止的目标。 |
| 7 装饰图 | pages.test.mjs 用同一问题比较独立文字与带图页面，保持文字命中和图形覆盖提示。 |
| 8 连续更正 | modules/assistant/core/test/file-recovery.test.mjs 核对连续替换到 E003 并保留其他限制。 |
| 9 首帧换版 | 助手事件流与快照共用受控错误解析。file-qa.test.mjs 在提交和首帧之间返回 Recheck，核对重查提示。 |

## 最终实施结果

[0095](0095-milestone-t16.md) 中的 V3 单次读取证明首次领取前重启与消息去重，不能单独证明解析在途中断后的接管。本次中断点在读取 V3 后、持久化产物前，同一任务先后两次获准读取 V3，调用号各不相同。重投解析完成通知后不再读取原件。V4 只用于独立另询。

[主场景](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMilestoneBrowserTests.cs)在真实 Chrome、SSO、IAM、File、助手和 PDF 解析进程联调通过，1/1，零跳过。解析在途时看到等待，断开后终止执行器，旧租约内无法抢领。发布 V4 后，新的执行器接管原任务并完成解析。完成通知由两个进程并发投递三次，仅一个成功。按任务和调用号关联 File 与 IAM 审计，模型接收的证据号与快照、回放及定位一致。重启助手后只有一条 75℃、一条未读通知和一个终态。引用高亮 V3 第 32 页 E001，下载仍为原版。缺证追问无新增模型请求。另询 V4 得到 80℃。撤权后另一人等待任务未送模，原分支、引用、事件和下载均无受限交付。

- Node 24 工作区构建及类型检查通过，分包和脚本 175/175，API 及独立检索组 185/185，零跳过。重跑 12 项定向用例全部通过，包含隔离 PostgreSQL 的进程退出、迟到发布、同参重试、解析产物回收和执行器故障恢复。
- Nexus.slnx 构建通过，零警告、零错误。通用架构 183/183。FileSelectionInputTests 通过 3/3，FileSelectionTests 通过 1/1。未切换网关拒绝验证通过。File Admin 类型检查、构建及 52 项浏览器测试通过。FileLaunchBrowserTests 通过 1/1，手机宽度输入已获准文件 ID，启动 V3，复核双重兑换和撤权。
- ./deploy/nexus plan 只读核对通过。新增三个 Assistant 源文件登记为开发内容。未新增部署服务、应用、入口、清单项或默认授权。变更文档 335 个本地链接通过，含 59 个 Markdown 锚点。
- 真实 R4 补充与取消场景 1/1，零跳过。助手类型检查与构建通过。
