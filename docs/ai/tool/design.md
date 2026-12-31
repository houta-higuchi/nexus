# Tool 注册、发现与调用

[架构](../architecture.md) · [运行时](../agent-runtime/design.md) · [技能](../skill/design.md)

## 业务扩展路径

例如已有设备查询 API。管理员在 AI Admin 登记可信服务，导入 OpenAPI YAML 或 JSON，明确选取操作，隐藏分页等内部字段，映射参数、指定默认值与结果投影。声明“查询测量记录”及适用情形，测试后按风险授权并发布。助手下次提问可发现它。设备服务负责设备范围和业务规则。API 变化只提示差异，不自动扩大能力。

代码工具用独立 Tool SDK 的 defineTool 函数或显式依赖工厂声明，由 NestJS 在宿主装配。运行时 Schema 推导 TypeScript 类型，跨语言交换 JSON Schema。新工具随部署登记，无需手工复写。首批 Local 与 HTTP，远程主动注册、MCP、高级工作流和子 Agent 后续评审。普通强流程直接写业务用例。

## 最小契约

| 协议 | 必需语义 |
| --- | --- |
| ToolDefinition | 稳定标识、版本、展示名、用途、分类、输入 Schema、输出约束、权限、风险、超时、幂等和可取消性。示例辅助发现 |
| Invocation | Run、ToolCall、工具版本、校验后的参数和执行键。身份、预算、取消与资料范围从可信上下文传递 |
| ToolResult | success、partial 或 failed，摘要、受限结构化数据、Artifact 与证据描述、警告和稳定错误码。部分成功须附预期、成功、失败与排除口径 |

例：文件工具请求 30 份，完成 28 份，2 份解析失败。结果为 partial，含失败范围和重试能力。不能按 28 份计算后声称覆盖全部文件。返回空集合、拒绝、超时、未知结果必须分开。

## 目录与调用

- 工具定义、管理启用状态、实例可用版本分别存储。重启仅更新实例状态。兼容版本在健康实例可路由后切换，接口不兼容或权限扩大重新审核。新能力默认待启用，可预授可信模块自动启用。人工停用优先，旧实例不得删除新版本。调用绑定版本，失效时重新决策，禁止偷换。
- 常驻小集合加助手配置。规模增长后按授权搜索候选，再向 Pi 提供独立参数结构。调用范围为 Agent、Internal、Restricted、Disabled。发现和执行都检查平台开关、助手、使用者与业务范围，内部工具不可借父调用提权。
- 风险分 L0 计算、L1 读取、L2 个人中间资源、L3 修改、L4 高影响操作。当前只开放受控的 L0～L2，外发和数据敏感度可提高要求。L3、L4 待独立确认及审批机制。
- Pi 调度，Tool Executor 在统一入口复核版本、身份、参数、预算和风险，施加限流、超时和取消。业务服务最终授权。只重试安全的瞬时失败，未知结果先对账。校验返回结构、脱敏、限制大小、大结果转引用、登记证据、记录尝试，避免多层重试。HTTP 目标、凭据、重定向和接口白名单由平台控制，模型不能指定任意网络地址。

## 滚动发布示例

AI Admin 按工具展示来源、定义版本、可用实例、最近登记时间、启用策略、绑定助手、风险、变更人和最近失败。管理员可分别查看“已登记”“已开放”“当前可调用”及不可用原因。指定用户的实际可用范围还需经业务服务确认。

| 时点 | 目录与实例 | 调用结果 |
| --- | --- | --- |
| 部署设备查询 V1 | 宿主按工具标识、版本和定义摘要幂等登记，初始待启用。同版本异摘要拒绝覆盖 | 用户暂不可见 |
| 授权发布 | 管理员测试通过，绑定维修助手并启用。提交发布修订，通知实例刷新 | 下一次提问读取已发布修订。若本地缓存落后，先刷新再发现 |
| V2 与 V1 共存 | 新实例仅申报自身提供的版本。V2 新增敏感字段，独立审查投影和权限 | 发布前只开放 V1。Local 工具只在装配相应版本的宿主执行，缺失时返回不可用 |
| 发布 V2 | 有可用实例后更新目标版本。实例失联仅令其可用性过期 | 新任务选择 V2。旧任务调用 V1 前仍需复核，版本不可用则停止该调用并重新决策 |
| 紧急停用 | 平台保留停用记录，旧实例心跳、滚动回退和自动登记只更新可用性 | 下一次发现与执行均被拒绝。无法核实当前开关时关闭调用，恢复需显式启用 |

这组规则允许在单体内先用数据库发布修订和进程内缓存实现。新增代码工具需要部署其实现。已有受信 HTTP 服务可通过配置开放选定操作，无需为每个业务接口改动主循环。

## Phase 1 合成设备接入

[工单 09](../assistant/changes/0013-09-device-query.md)提供进程内 Local 目录。在 [Node.js 工作区](../../../nodejs/README.md)构建后用 `pnpm --filter @nexus/tool-core test` 复现。[公开入口](../../../nodejs/modules/tool/core/src/index.ts)供宿主装配，示例使用隔离身份。

```ts
import { createToolCatalog, deviceQuery } from '@nexus/tool-core';

const catalog = createToolCatalog();
const device = deviceQuery();
catalog.deploy(device);
const subject = { tenantId: 'factory', subjectId: 'user', assistantId: 'repair' };
catalog.configure(device.definition, [{ ...subject, maxRisk: 1 }]);

const run = catalog.beginRun({
  ...subject, runId: 'example', maxCalls: 3,
  scope: () => ({ permissions: ['device.read'], resources: ['E001'] }),
});
```

- 部署按名称和版本登记，相同定义重放不改策略，同版异定义拒绝。新版本默认关闭。由部署方配置授权列表，空列表停用该版本。同名工具当前只能开放一个版本。
- 每个 Run 建立一次执行入口。宿主每轮向 Pi 提供 `run.discover()`，执行时经同一 `run.invoke(ref, input, callId, signal)` 复核版本、主体、权限、范围和剩余次数。`scope` 由宿主读取当前授权，无法确认时拒绝。ToolCall 在进入业务前占用次数，同一 Run 内重复 ID 被拒绝。
- `device_query` 版本 `1` 只接受设备编号 `code` 和 UTC 秒级时间 `from`、`to`，左闭右开。E001 在 2026 年 1 月 1～3 日零时分别为 75、76、70℃。合成规则以大于 75℃ 判定超限。4～5 日缺记录，覆盖数按时点统计并列明缺失时间。样本外区间返回成功空集合。
- 设备结果在返回模型前检查结构、条数、时间范围和重复时点。部分成功使用 `partial`。受控失败使用 `failed` 及稳定错误码，区分五秒超时、取消、未知结果等情况。RuntimeTool 将业务状态作为 JSON 结果交给模型，Pi 协议错误另由运行时处理。执行器不重试。
- 本阶段只验证本地模型和合成服务，未开放生产查询。目录、次数和重复调用保护均在内存中，跨重启恢复依赖任务检查点。实例健康、管理发布及 HTTP 工具留给后续阶段。

## Phase 3 只读能力目录

[AI Admin](../../../apps/ai-admin/README.md) 通过[目录接口](openapi.yaml)读取同一进程的 Local 工具快照。入口权限为 `AiAdmin.Access`，工具目录另查 `AiAdmin.Tools.Read`。只投影公开展示字段。内部描述、Schema、授权主体、执行参数和凭据不返回。

- 每行代表一个已登记的名称和定义修订。沿用定义结构等价检查，重放刷新登记时间和本机实现，冲突保持原记录。启用策略独立保存。
- `catalog.deploy(device, healthy)` 可接收宿主提供的同步健康检查，默认本机已装配的实现可用。不提供共享登记时，每个版本健康数为 0 或 1。失联或检查异常时目录、发现、执行均判不可用。平台可调用仍需按用户、助手和设备复核。
- 只读账号不提供发布入口。[隔离登录测试](../../../apps/ai-admin/README.md#隔离-iam-登录)的[首发清单](../assistant/AiAdmin.json)只启用用户 `GET /api/ai-admin/tools`。该 API、操作与功能均为 `AiAdmin.Tools.Read`，仅返回合成工具元数据，不涉及业务资源，`uses` 为空。页面的 `GET /api/ai-admin/tools/releases` 对应 `AiAdmin.Tools.Releases`，要求读取和管理两项功能且显式停用。该请求返回 403 时仅显示目录。`POST /api/ai-admin/tools/releases`、其他管理操作、内部调用和任务未登记。
- 仅在隔离新库使用独立发布者按基线 `0` 发布 `AiAdmin/Tools`，核对版本和覆盖后由管理员单独授予角色读取功能。新角色默认不持有目录功能。WebGateway 和 Node 使用不同的 IAM 执行凭据，分别限定应用 `AiAdmin`、用户 HTTP 模式及 `gateway` 或 `service` 阶段。网关绑定 HTTPS 目标并按实际路由预判，Node 通过 [adminSession](../../../nodejs/services/ai-api/src/admin.ts) 将独立路由表绑定到 AiAdmin，按实际方法和 Fastify 模板独立复核操作、版本和空计划。两站点共用[决策字段与响应大小限制](../assistant/sso.md#隔离装配)。直调、撤权后重试均须重新决策。配置由夹具临时提供，不发布生产凭据或开放真实业务数据。
- 网关的 `AiAdmin__Api` 指向管理服务，`AiAdmin__Authorization__Authority` 指向 IAM API，均使用受信 HTTPS 根地址。`AiAdmin__Authorization__Revision` 绑定核对过的当前版本，`AiAdmin__GatewayCredential` 仅用于预判。管理服务使用 `createAdminApp({ https, session: adminSession({ issuer, authority, revision, credential }), catalog })`，其中 `issuer` 是 AuthServer，`authority` 为同一 IAM API，`credential` 只能用于服务决策。更新清单后需重新核对本地路由和两端版本。

## Phase 3 Local 工具发布

[工单 34](../assistant/changes/0038-34-tool-releases.md)沿用只读目录。管理操作通过[发布接口](openapi.yaml)，在原有入口、读取授权之外检查 `AiAdmin.Tools.Manage`。普通目录不返回审核记录与权限详情。

- 宿主通过 `createToolCatalog(Date.now, { bindings })` 预置命名范围。每项包含 `id`、面向管理员的 `label` 和 `grants`。每条授权约束租户、使用者、助手、风险上限。页面选择整组绑定，不能提交任意主体或篡改风险。业务执行时仍查当前权限与资源范围。
- 部署提供 `LocalTool.sample` 的隔离输入和资源。测试以合成身份通过执行入口验证，只接受成功结果，不把业务输出发给管理端。没有样本、业务拒绝和部分成功均不产生测试通过记录。
- 每个版本独立测试，每次发布或回滚都要审核绑定。权限扩大、风险变化和不兼容契约因此无法沿用旧审核。审核只保留同名工具最近的一组待发布授权。发布时再次核对授权快照和健康状态。回滚限曾发布过的其他版本。
- 管理员在操作时传入工具当前修订。操作成功递增修订，按版本保留时间、操作和管理主体。测试期间发生并发变更时丢弃旧结果。接口只读当前状态，不重放旧命令。

### 单机滚动演示

`openLocalToolRegistry(path, instanceId)` 是单机合成验证适配器。每个宿主打开同一 SQLite 文件并提供唯一实例标识，传入 `createToolCatalog(Date.now, { registry, bindings })`。重启复用标识。仅装配的本地版本可执行，宿主每隔十秒调用 `catalog.heartbeat()`，三十秒未续约的其他实例不计入健康数。退出时调用 `registry.close()`。默认不传 registry 时为进程内演示。

人工停用按工具名称生效，清空待发布授权。即使当前版本失联也允许停用。定义登记、实例租约和管理修订分开写入，部署 `configure` 不能覆盖已发布或停用的策略。实例发现和执行分别读取最新策略，开关不可确认时关闭。适配器不用于生产或多机共享文件系统。

## Phase 1 合成会话查询

[工单 15](../assistant/changes/0019-15-multi-turn-query.md)在本地演示中将 `device_query` 与 `manual_query` 装入同一目录。仅为合成账号绑定通用助手。自动范围允许查询 E001，只有明确要求对照手册或说明书时才开放手册样本。仅选中 A、B 时不装配此目录。

合成模型将“近期”固定为 2026-01-01 至 01-06 的 UTC 左闭右开区间。设备服务按已观测时点给出测量与固定规则，分别列出预期、成功、排除、失败数和缺失时点。合成样本外不推断完整性。对照时重新查询设备并读 E001 手册 V3 第 32 页。手册工具验证独立资源授权与固定样本内容，维修建议与设备判定分开显示。这条路径不读取正式 Knowledge 或 File。

## Phase 3 受信 HTTP 查询

[工单 35](../assistant/changes/0039-35-http-tools.md)在[管理端](../../../apps/ai-admin/README.md)按服务选择单个 GET。宿主通过 `createAdminApp({ catalog, httpServices, session })` 显式装配，个人会话通过 `catalogToolChat` 复用同一目录。未配置时服务列表为空。管理授权、测试、审核、发布、回滚、停用和调用复核沿用上文规则。导入只登记所选版本。当前实现为单进程合成演示，重启需用相同配置重新登记，SQLite 模式仍复核定义摘要及已发布策略。

- 部署在 `TrustedHttpService` 指定服务标识、HTTPS 源、固定说明路径、允许的 GET 路径与操作标识、工具名和用途、资源及条数参数名、读取权限、测试设备、凭据引用列表、投影上限字段和超时。仅回环 127.0.0.1 支持明文 HTTP。地址只取部署配置。接口说明和业务调用均拒绝重定向，不使用 OpenAPI servers、远端引用或原始描述。
- [接口预览](openapi.yaml)读取 256 KiB 以内的 OpenAPI 3.0 或 3.1 YAML / JSON，截止时间三秒。仅接受内联设备查询子集，参数为字符串设备编号和整数条数两个 query 参数。管理端选择凭据引用、默认条数、字段和版本。登记时复读比对 GET 摘要。重新预览标出与当前接口有差异的已登记版本。接口移除或不兼容时禁止新登记。已有版本仍按登记时的映射和输出校验执行。
- 模型只能传入 `code`，长度 1～32，限英文字母、数字、下划线和连字符。目录按当前授权复核设备。宿主的 `issue` 按租户、主体、助手、操作、权限、单一设备和所选引用签发最小范围 Bearer，拒绝或无法确认时不请求业务服务。测试由合成主体 test 发起。业务服务仍负责最终授权。
- 设备服务返回不超过 64 KiB 的 JSON 对象，`device` 必须匹配请求，`items` 为对象数组，条数不超过选定值（1～20，且符合接口声明的上下界）。逐行仅取 1～8 个审核字段，限定有限数、安全整数、布尔或最多 128 UTF-8 字节的字符串。缺字段、嵌套对象、原样回显的令牌、类型不符或越限均拒绝。来源由平台生成，仅包含服务、操作、版本和本次设备编号。
- HTTP 200 支持空数组。合成服务约定 206 同时提供 `coverage`，含 expected、failed、excluded 和从 1 开始的缺失位置 missing。成功数取实际行数，核对总量及范围后返回 partial。401/403 返回 denied，超时为 timeout，禁止重放。管理端测试仅接受完整成功。

[回环服务](../../../nodejs/services/ai-api/test/http-device.mjs)和[管理到会话的集成测试](../../../nodejs/services/ai-api/test/http-tools.test.mjs)使用合成凭据与受控模型。未接入真实委派授权或生产业务服务。

## 目录结果的交付

会话只投影 Local 已校验摘要和 HTTP 受控字段，附工具或服务、操作、版本、资源和部分覆盖口径。每次实际模型发送及重试重新检查绑定工具与原输入的资源授权，交付和历史读取仍核对资源。进程内复核器丢失时禁止回放相关结果。手册与实测对照从相同目录发现设备工具，停用后无法继续调用。
