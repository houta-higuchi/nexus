# 指定版本许可的提供方评审稿

**工单 01 提交稿。** 已批准的范围、执行状态和现行部署方式见 [IAM 0146](../../iam/authorization/changes/0146-file-version-implementation.md)、[File 0004](changes/0004-version-grants-implementation.md)与[隔离部署](version-grants.md)。以下为提交评审时的设计。

[IAM 记录](../../iam/authorization/changes/0145-file-version-decisions.md) · [File 记录](changes/0003-version-grants.md) · [增量规格](../../../.scratch/ai-file-qa/spec.md) · [交接](../../ai/assistant/file-qa-handoff.md)

请评审以下三项取舍。通过后只在隔离资料上实施 [01](../../../.scratch/ai-file-qa/issues/01-version-grants.md)，真实 T10 仍需后续工单。

1. 新增 [IAM 服务决策](../../iam/authorization/file-version-decisions.draft.yaml)，只表达单个贡献功能、明确全局或授权组织本级、没有附加强制谓词的分配。其他策略关闭。网关沿用现有预判协议。
2. 新增 [File 许可与资格接口](version-grants.draft.yaml)。File 管理员的可管版本受部署方显式限定。组织管理员只管本组织。全局授权与专用索引角色由有明确范围的全局管理员处理。
3. 本票在 File 站点验证用户三种用途及索引专机的资格，均无内容交付。整文件与余权归 03，委派、机器读取及任务归 04～06。旧预览、下载和机器路径无新授权。

## 一个版本如何授权

隔离资料管理员先取得手册 V3 的文件与版本 UUID，以及一厂质量工程师的 IAM 角色、组织 UUID。File Admin 提供独立的「指定版本许可」面板，按两个 UUID 查询。旧站点的 [File 迁移演练](../../iam/authorization/file-migration.md)未开放完整历史列表，面板无需调用全量列表或历史下载。版本显示号、同名角色、文件名和 Blob 均不作键。

管理员在授权范围内选择用途，填写角色、授权组织，显式选择全局时才发送空组织。向 V3 的 `grants` 提交以下示例，写入成功后按原路径重查。界面只显示当前服务端允许的记录和按钮，禁用未知状态，刷新后从服务器恢复。无需给 File 站点角色目录查询权。

```json
{"roleId":"69d645ef-9d4e-4107-a4ae-6c249cc430be","scope":"organization","organizationId":"4611b4d1-2c13-46d0-a4ed-7c4dc96324ee","purpose":"qa"}
```

用户对 V3 发起 `POST …/eligibility/qa`。IAM 必须有同一角色在一厂贡献的问答分配，File 必须有上述同版许可。二厂同名角色、全局同角色、V2、V4 和其他用途都不命中。成功仅返回 204，不能作为后续调用凭据。撤回后重新核验。

## 清单与执行入口

应用 `File`，新模块 `VersionGrants`，使用[清单 1.0](../../iam/authorization/openapi.yaml)。下表是完整操作映射。路由前缀为 `/api/file/files/{fileId}/versions/{versionId}`，三种路径参数均为 uuid。API 编码、operation 和 OpenAPI operationId 相同。每行一个用途，资源均为 `VersionGrant`，功能同时为 linkedFeatures 和唯一 contributingFeatures。所有 API 均为 HTTP，初始 enabled=false。

| 页面操作或主体 | 方法及路径后缀 | API 与业务操作 | 功能 | 动作 / 用途 |
| --- | --- | --- | --- | --- |
| 查看指定版本许可 | GET /grants | File.VersionGrant.List | GrantList | Read / list |
| 授予一项 | POST /grants | File.VersionGrant.Create | GrantCreate | Create / create |
| 撤回一项 | DELETE /grants/{grantId} | File.VersionGrant.Revoke | GrantRevoke | Delete / revoke |
| 用户核验预览 | POST /eligibility/preview | File.Eligibility.Preview | VersionPreview | Read / preview |
| 用户核验下载 | POST /eligibility/download | File.Eligibility.Download | VersionDownload | Read / download |
| 用户核验问答 | POST /eligibility/qa | File.Eligibility.Qa | VersionQa | Read / qa |
| 索引机器核验 | POST /eligibility/index | File.Eligibility.Index | VersionIndex | Read / index |

- 前六行 mode=feature，subjects=[user]。最后一行 mode=service，subjects=[service]，只接受绑定 File 受众的指定索引客户端和显式允许 service 的机器角色。站点不能代办机器请求。每行的功能、角色行范围、入口启用、应用准入和 File 本地范围均须独立满足。管理功能不产生内容许可。
- 资源 classification=controlled，organizationField=organizationId。字段 grantId、roleId、organizationId 为 id，scope、purpose 为 string。五项均受控。List 的 fieldCeiling 只给五项 plain、permissions=[]，要求对应读取许可齐全。Create 只给 roleId、scope、organizationId、purpose 四项 hidden、permissions=[write]。本版拟将对该创建用途的显式行授权与这四项写字段绑定，IAM 逐份返回字段许可，File 核对完整输入与目标边界，grantId 由服务生成。Delete 和四个核验用途上限均为 {}。路径键仅用于定位，无修改归属权。所有用途禁止筛选、排序、统计、导出。缺少字段许可拒绝，不返回残缺记录。
- List 在 uses.previewOperations 声明 `File.VersionGrant.Create`、`File.VersionGrant.Revoke`。专用决策在 `assignments[].previewOperations` 中按同一来源、角色、边界返回已启用且具备相应用途范围和字段的操作提示。仅 List 可带提示，其他操作携带则拒绝。按[操作提示约定](../../iam/authorization/field-permission.md)返回两个必填布尔值，均属于展示能力，不属于资源字段，禁止提交。实际写入必须重新鉴权。
  - 顶层 `canCreate` 在至少一份附有 Create 提示的分配匹配该版本的本地可管范围时为 true，列表为空也可创建。它不证明任意目标都能授予。
  - `items[].canRevoke` 在附有 Revoke 提示的分配同时匹配该行的管理范围、组织、版本和用途时为 true。禁止借用其他行的提示。两者缺少匹配提示时均返回 false。
- 无公开、内部独立执行或任务入口。应用服务只在同次已验证主体、操作、资源与用途上下文中执行，未建上下文的直接调用拒绝。禁止通过旧的文件 ID 许可、匿名上传、List 提示或工作台权限放行。

## 网关和逐次决策

[工单 43](../../iam/authorization/changes/0143-file-migration.md)的 File 用户 HTTP 决策只处理全局功能和空 uses。[机器决策](../../iam/authorization/machine-identities.md)也未支持上述资源用途。已有 [1.0 协议](../../iam/authorization/integration.md)不能提供逐份分配。以下均为拟议增量。

1. WebGateway 从受信 File 站点取上游，按当前目录匹配实际方法、路由和 UUID。用户 BFF 复核会话，非 GET 校验同源 Origin 和 X-Nexus-CSRF=1。独立机器站点只接收目标 Bearer。剥离外部操作、角色、权限和证明头。沿用 `GET /authorization/v1/applications/File/routes`、`POST /authorization/v1/decisions`，stage=gateway、capabilities=[]、mode=user 或 machine。只对本表匹配的新操作增加非空 uses 的准入预判，检查目录、主体、应用、功能及有效分配资格，plans=[]。拒绝时不转发，不把分配送到网关。
2. File 即使直连也复核真实凭据、端点和操作，拒绝不一致的操作头。按本地可信映射调用 `POST /authorization/v1/file-version-decisions`。执行器 Bearer 与 X-Nexus-Subject-Proof 分开。该协议端点与其他 IAM 决策一样仅供受限执行器，禁止普通代理发布。只发当前操作和版本能力，**仅新增**另交 target 作为待授对象。IAM 验证该角色有效、非保护角色、具备目标用途对应的 File 功能与合法范围，核对组织状态和主体种类，禁止给自己当前持有的目标角色新增许可。拒绝不透露角色是否存在。撤销以 File 旧记录为准，目标失效仍可撤回。
3. IAM 从可信执行器和主体确定同一租户，隔离环境固定单租户。校验 File 受众、客户端、当前会话或机器状态、应用、清单修订、主体资格和用途。在一致快照内逐份解析全局、有效任职与岗位或明确机器绑定，保留来源标识。不返回角色目录、未贡献的分配或其他用途。请求不传文件、版本或调用者自报的角色。IAM 不记录文件许可。
4. File 要求响应主体、协议、阶段、模式、版本、API、操作均与当前请求一致，决策号和指纹齐全。先逐份检查来源和唯一 sourceId、角色、组织、功能、资源、动作、用途、边界、mandatory 与字段。协议缺项、矛盾、超出能力或混入其他用途时整次拒绝。正常的多份分配分别匹配，按[组合规则](../../iam/authorization/policy-engine.md)对同一贡献功能的有效行取并集。不能把一份分配的角色接到另一份的组织或字段上。若有效清单覆盖改变已支持的功能表达式或映射，本版拒绝。
5. IAM 对 assignment、position 仅接受启用的授权组织本级且范围为 organization 或 all，准入必须覆盖该组织。global、machine 必须有明确全局准入与 all，组织显式为 null。全局分配不匹配组织许可，组织分配不匹配全局许可。缺少范围不贡献。子树、自定义策略、依赖本地代码的强制条件等无法完整表达时拒绝，不降级为 all。只有 IAM 已确认无附加强制谓词时才可返回 mandatory.type=all，File 仍应用租户隔离、业务状态及本地边界。

## File 的本地边界

- 现有文件和版本没有可直接用于授权的工厂归属。拟由隔离部署方在 File 受保护配置 `File:Authorization:GrantAdministrators` 中逐项登记管理角色 UUID、scope、授权组织 UUID 或显式 null、fileId、versionId 和允许管理的用途。不得接受浏览器设置、通配符或从文件名推断。无匹配配置关闭管理。管理者的有效分配必须匹配配置，且只管理同 scope 与同组织的目标。索引仅允许 global 和指定机器角色。配置本身不授予任何读取资格。
- 在受信租户内，先限制可管或可核验的范围，再按实际 fileId、versionId 关联未删除文件与归属正确的版本。列表仅投影当前管理范围下未撤销的许可，不查询人员成员关系。登录用户的核验则将每份有效分配的角色、组织边界和对应用途与同版有效许可精确匹配。机器来源只允许 index。禁止从 Blob、当前版本指针、旧文件 ID 许可或另一文件推导权限。
- 仅 Create 接受请求体。检查真实提交字段，拒绝重复键、未知字段、零 UUID、缺失组织字段、非法 scope 与用途组合。写入对拟新增的完整记录校验管理边界、字段和版本归属。以租户、文件、版本、角色、显式范围、组织及用途保证未撤销记录唯一，全局空组织也必须去重。重授生成新 grantId，重复授予未撤回记录返回 204。撤销在事务内按 grantId 与旧行、版本归属和当前管理范围条件更新，不能借路径更换文件，不能撤回重授的新记录。保留操作者、时间和审计。无修改或批量替换接口。
- 每次查询、写入、独立重试重新鉴权。快照只在同次执行内有效。IAM 或 File 许可变更后下一次操作立即按新状态判断。不给浏览器原文、文件名、链接、下载头、角色来源、计划或授权凭据。

## 发布、配置和回退

按[发布流程](../../iam/authorization/registration.md)核对归属。由 `Authorization:Publishers:version-grants` 单独限定 Application=File、Module=VersionGrants、TokenHash。使用当前模块基线（首发 0）和新 moduleVersion 向 `PUT /authorization/v1/applications/File/modules/VersionGrants/manifest` 发布完整清单。核对路由冲突、已有覆盖、适用角色及权限差异，逐项批准启用，再单独设置应用准入、功能、范围及字段。不复用 Batch、Workbench 或 Download 功能。发布身份不授予运行主体。

| 位置 | 配置与限制 |
| --- | --- |
| File 用户网关 | Site=File，File:Home、File:Api、File:Authorization:Authority 为可信 HTTPS，File:GatewayCredential 仅用于 gateway。与 File 服务固定相同的 File:Authorization:Revision 应用目录版本 |
| File 机器网关 | 隔离域名、File:MachineAuthority 和独立 File:GatewayCredential。只预判索引专机操作，不承载浏览器会话 |
| IAM API | 沿用 Authorization:MachineExecutors 下的 Application=File、Stage 和独立 Sha256。用户网关 UserHttp=true，机器网关独立登记。拟为两种新服务执行器增加 VersionGrants=user 或 machine，Stage=service，按表限定模式、操作和用途，机器侧另绑定索引客户端 ID。禁止混用于通用决策、网关、发布、委派及任务 |
| File API | 拟用 File:Authorization:VersionGrantUser 和 VersionGrantMachine 独立凭据，只访问固定的 IAM HTTPS 服务，禁跟随重定向。不得复用旧 Service、网关、发布或索引客户端密钥。另配置管理边界和索引专机 ID |

配置、目录或适配器缺失时保持关闭，未接管的部署与相容回退路径也不得绕过。回退先关闭这七个入口，按当前基线发布新版本，同步网关与目标目录。保留既有站点授权、许可和审计数据。

## 错误与审计

全部响应 no-store。网关拒绝可无正文。服务错误仅含 code 和 correlationId，IAM 与 File 的响应形态分别见两份草案。

| 状态 | 决策及 File 对外结果 |
| --- | --- |
| 400 Request | 格式、字段或参数组合非法 |
| 401 Subject | 主体凭据缺失或失效。IAM 对执行器凭据错误返回 401 Caller，File 对外映射为 503 |
| 403 Operation | 缺准入、操作、功能、写字段、合法分配或可执行策略。伪造权限不能取得资格 |
| 404 NotFound | 无匹配路由、对象不存在、版本不属此文件、无本地可见范围或指定用途未获许可，统一隐藏存在性 |
| 409 Conflict | 已确认可管理的写入并发冲突。IAM 409 Revision 只在内部处理，无法匹配相容目录时对外 503 |
| 503 Unavailable | 权威依赖失效、证明无法核实、IAM 响应缺项或不一致、目录不相容。禁止旧结果兜底 |

IAM 审计主体、执行器、应用、阶段、API、操作、决策号、修订和结论。File 受限审计按关联号连接决策号、实际主体、用途、版本、许可记录及变更前后状态。预判拒绝核对网关与 IAM 记录、目标未到达。无身份或依赖失效时记录可确认的最少信息。禁止记录证明、密钥、原文或整份分配响应。

## 获批后的隔离验证

| 类别 | 判据 |
| --- | --- |
| Unit Test | 构造同角色不同组织、同组织不同来源、全局与岗位组合。只允许完整分配命中。缺来源、未知强制约束、错用途、字段拼接和多余分支均拒绝 |
| Integration Test | 真实 IAM、用户和机器网关、File 服务、隔离库与磁盘、File Admin。独立发布后验证默认关闭，显式配置后给一厂质量工程师授 V3 问答，刷新与重启后仍有效。二厂同名角色、V2、V4、同 Blob 另一文件、全局同角色拒绝。四种用途逐一独立授予和撤销，验证索引专机与用户互斥，资格仅 204，撤回唯一许可后下一次拒绝 |
| Integration Test | 普通用户网关、HTTP 直调与无上下文应用调用不能写。替换路径、角色、组织、主体、用途、执行器与版本，测试越界读写、伪造头、重复提交、撤回重授并发、停用角色、撤权、配置缺失及 IAM 中断。核对到达、响应、持久状态与审计。协议异常注入只作拒绝测试 |
| Static Analysis | 核对两份 OpenAPI、七项映射、网关和服务路由一致性、独立发布身份和执行器配置、默认关闭及模块依赖。运行 .NET 架构测试与 File Admin 类型检查 |
| Build Verification | 按 [.NET 说明](../../../aspnet-core/docs/testing.md)和[应用说明](../../../apps/README.md)构建受影响项目 |

提交评审时尚未批准、实现或部署。缺少真实服务或公开契约时保留 BLOCKED。协议样例和文档检查不证明工单验收或 [T10](../../ai/assistant/tasks.md) 通过。
