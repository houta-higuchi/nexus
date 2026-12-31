# 跨语言权限接入与一致性样例

[OpenAPI 3.0.3 评审稿](openapi.yaml) · [清单样例](registration.md) · [执行规则](policy-engine.md)

[指定版本许可](../../file/authorization/version-grants.md)使用独立的 [File 专用服务决策](file-version-decisions.draft.yaml)。只有已绑定的 File 执行器能按本次用途取得有效分配。网关沿用现有预判接口。该能力不支持委派或内容读取。

## 新增或修改功能的接入示例

[文件智能识别与治理](../../file/recognition/authorization.md)列出了拟增的入口、执行主体和资源用途。规划中的智能识别需独立授权，现有问答与索引许可不能推出识别或写入权限。新增契约、清单和执行器尚待评审与验证。

以 IAM Admin 的用户列表和资料编辑为例。以下代码展示本地执行路径，清单切换限于[隔离迁移演练](iam-migration.md)。新模块使用本模块契约和执行器，不能复制旧入口未切换时的兼容放行逻辑。跨语言接入先核对下文[只读服务决策的限制](#iam-用户服务决策)，不支持的用途保持关闭。

1. **列出入口和用途**。对照 [IUserAppService](../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Users/IUserAppService.cs)、[UserController](../../../aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Controllers/Users/UserController.cs) 与[完整清单](user-profiles.json)。列表的 `GetListAsync` 用 `OperationPermission` 保留原门槛，`PermissionApi` 标识 API 和操作，`ResourceUse` 指定贡献功能、用途及字段上限。列表、详情和保存分别登记，不能凭列表资格直接更新。

   | 路由 | API 与操作 | 贡献功能 | 资源 / 动作 / 用途 |
   | --- | --- | --- | --- |
   | GET /api/iam/users | IAM.User.List | User.View | User/Read/List |
   | GET /api/iam/users/{id} | IAM.User.Get | User.View | User/Read/Detail |
   | PUT /api/iam/users/{id} | IAM.User.Update | User.Edit | User/Read/Visibility 和 User/Edit/Save |

2. **生成、发布和授权**。一般模块按[注册约定](registration.md)提交完整 JSON，或由宿主向 [PermissionManifest.Discover](../../../aspnet-core/framework/src/Nexus.HttpApi/Authorization/PermissionManifest.cs) 提供最终端点、前缀、版本、功能名称和实体映射。核对可信上游、发布身份和执行器配置，由独立发布者用当前基线和新模块版本调用 [ManifestPublisher.PublishAsync](../../../aspnet-core/framework/src/Nexus.HttpClients/Authorization/ManifestPublisher.cs) 或等价协议。检查已有覆盖和角色影响，确认启用并分别配置应用准入、角色功能、行范围和字段许可。特性声明不会自动发布或授权。上述 IAM 迁移批次只能走专用离线流程。
3. **防止绕过入口**。[GatewayAuthorizationMiddleware.InvokeAsync](../../../aspnet-core/framework/src/Nexus.Bff/Middleware/GatewayAuthorizationMiddleware.cs) 用 `OperationRoutes.MatchAsync` 按实际请求匹配目录并检查准入。IAM HTTP 入口由 [AdminFilter](../../../aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Filters/AdminFilter.cs) 复核，应用服务通过 [AdminAccess](../../../aspnet-core/modules/iam/src/Nexus.Iam.Application/Authorization/AdminAccess.cs) 的 `RequireOperationAsync` 或 `RequireRowsAsync` 校验实际操作，直接调用也要鉴权。
4. **实施数据限制**。参照 [UserAppService](../../../aspnet-core/modules/iam/src/Nexus.Iam.Application/Users/UserAppService.cs) 的 `ListAsync`，将范围下推到分页和计数之前，再逐行投影字段。按用途独立检查筛选、排序、统计、派生值和导出。参照 `UpdateAsync` 用 `SubmittedFields()` 区分省略与显式清空，用 `RequireChange` 校验前后范围与写入字段。批量逐项检查，越界整批拒绝。
5. **连接页面**。[用户路由](../../../apps/iam-admin/src/router/routes/modules/users.ts) 的 `meta.authority` 使用 `IAM.User.List`，结合[菜单与操作判断](../../../apps/iam-admin/src/utils/iam-operations.ts)中的 `menuPermissions` 和 `canOperate`。受控模式下，[用户页](../../../apps/iam-admin/src/views/users/index.vue) 的 `canEdit` 检查 `allowedActions` 中的详情和更新操作及 `writableFields`。按详情许可提交变更，避免回写 `maskedFields` 中的占位值。服务端仍须独立校验。
6. **验证并自检**。参照 [GatewayAuthorizationTests](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GatewayAuthorizationTests.cs) 断言网关拒绝时目标请求数为零并测试直调，按 [UserFieldTests](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UserFieldTests.cs) 和[页面测试](../../../apps/iam-admin/tests/users.test.mjs) 核对脱敏、不可编辑及越权提交无写入。提交或 PR 列出入口、清单与配置变化、授权影响及验证结果，覆盖正常访问、撤权后下一次请求、决策不可用及拒绝审计。

## 接入流程

1. 业务模块从 .NET 特性、Java 注解、Python 装饰器、Go 显式配置或直接编写 JSON 生成相同清单。没有专用 SDK 也可按协议实现。接入方验证真实路由、资源及 ORM 映射，IAM 无需编译模块代码。
2. 由独立发布者调用 `publishPermissionManifest`。网关通过 `getPermissionRoutes` 取得当前应用的 HTTP 目录，绑定到本地可信上游。服务使用相容的本地定义。管理页面调用已登记的选项提供者及[授权解释接口](effective-permissions.md)。解释结果只用于分析。
3. 每个执行边界调用 `evaluatePermission`。请求身份由协议调用凭据及必要的主体凭据证明。服务端将 stage、mode、application、api 和 operation 与实际路由、调用凭据、目标受众和允许的用途交叉验证。外部普通客户端传来的证明头在入口剥离，只有可信调用方可附加。禁止仅凭原始用户 ID 建立身份。
4. 只接受预期阶段与当前请求匹配的成功响应。网关 plans 为空，禁止返回 previews，服务或任务须包含每个受控用途的唯一完整计划。缺项、冲突、额外未声明用途、未经协商的能力和协议版本错误都要停止执行。409 时刷新目录，重新匹配后再鉴权。仍不相容则拒绝，不能重放已执行的业务写入。
5. 适配器将计划翻译为本地强类型条件。EF Core 可生成表达式树，其他语言可生成 ORM 条件或检索过滤器。只允许登记过的字段和关系，参数通过类型绑定。权限解释失败不能退化到全量查询。

## 身份模式

| 模式 | 所需证据与限制 |
| --- | --- |
| public | 可信执行器和显式公开操作，匿名主体无附带用户资格 |
| user | 执行器调用身份及受众匹配的当前用户证明，检查应用准入、客户端和会话 |
| machine | 独立机器身份和获准的目标能力。可通过受限机器客户端申请令牌。使用执行器代理时另附实际机器证明 |
| delegated | 受验证的原用户、直接调用方、上游链和目标能力证明。每跳检查目标、用途、来源和当前资格，服务自己的额外业务权限不能补足用户权限 |
| onBehalfTask | 受信任执行身份和持久任务的受限发起关系，重新读取发起人的有效授权。禁止用发起人 ID 冒充登录，普通用户任务不得回退到系统身份 |

[机器身份独立调用](machine-identities.md)使用 AuthServer 的客户端凭据授权，专用机密客户端凭一个目标应用编码请求令牌。网关和业务目标分别使用绑定应用与阶段的执行器凭据，`X-Nexus-Subject-Proof` 仅传递真实机器访问令牌。[后台任务](task-identity.md)使用任务专用执行器和受保护的发起关系，系统任务使用独立机器证明。凭据不得进入 URL、日志、消息正文或普通权限清单。服务从可信来源取得证明并验证，HTTP 头名仅表示传输约定。

[本人附件与受控目录统计](assistant-scopes.md)使用[专用 IAM 契约](assistant-scopes.yaml)。两组独立授权，Assistant 站点与 File 分别复核。任务回查只适用于本人附件。两组均限隔离环境，不复用指定文件问答或索引授权。

[指定版本在线问答](file-qa-online.md)通过专用签发执行器和 File 目标执行器复核原会话及双方当前分配。用户以 Assistant 会话发起，不需要 File 站点准入。File 还须分别命中[用户和在线服务的版本许可](../../file/authorization/file-qa-online.md)。独立管理操作 File.VersionGrant.GrantService 与 File.VersionGrant.RevokeService 只授予全局管理员，分别登记执行器允许的操作及 File 本地管理范围。

例如，质量服务[代表用户读取报告附件](delegated-calls.md)。源应用必须有报告读取权，质量服务有向 File 委派的资格，File 接口明确接受该能力，目标资源仍须可读。用户不因下载附件获得 `File.Access` 或文件管理后台入口。普通进入 File 仍需准入。智能索引服务独立执行时仅能读取自身授权范围，用户检索时再次按用户权限限定候选。正式设备上报由工厂网关认证并绑定工厂，可信来源可用于审计，设备自填编号不授予身份。工厂现场应急与重放沿用[独立议题](../../file/upload/design.md)。

## 隔离检索示例

[检索契约测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/RetrievalScopeTests.cs)将商品说明作为合成文档。只在 .NET 测试宿主中启用下列入口和观察结果。

- 索引服务持独立的 AuthServer 机器令牌，经 IAM 决策获准执行 `Index.Start`。索引只保留按相似度降序排列的合成标识 B、A、D。该操作没有资源计划，不读取业务库。服务令牌不能调用用户检索操作。
- 用户从 WebGateway 请求 `GET /api/iam/products/retrieval`。实际操作 `IAM.Product.Retrieve` 绑定 `Product/Read/Retrieval`。先由数据库按当前组织、项目关系和可选的 `ids` 限定行，再按本次字段许可生成片段。未获成本读取权时，派生说明也不带成本。
- 只从可见集合中选取相似度最高的两条。重排替身反转片段顺序，模型替身拼接实际输入，引用沿用相同来源。测试响应展示各阶段输入用于核对，生产接口不得照搬。
- 片段缓存按租户、用户、用途、文档和成本可见性隔离。每次命中前重新验证行与字段，复用时还需当前投影值一致。撤销项目成员关系后即使索引未更新也不能引用旧片段，无法确认成员关系时停止执行。

真实 Python 接入验收为 `BLOCKED`，当前工作树缺少 `fast-api/knowledgebase/` 工程。此示例未连接真实向量库或模型。

## IAM 用户服务决策

IAM 用户模式下，网关和目标服务分别以独立调用凭据向 `POST /authorization/v1/decisions` 发起决策。网关的 `stage=gateway` 请求不声明行执行能力，成功时 `plans` 为空。目标服务独立核对同一已发布清单和当前路由版本。仅启用一个明确登记的只读操作时，在 IAM API 受控配置的 `Authorization:MachineExecutors:<执行器名>` 节点设置下列值。

| 配置 | 值 |
| --- | --- |
| Application、Stage、UserHttp | 分别为 `IAM`、`service`、`true` |
| ReadApi | 已登记的单一 API 编码，当前要求与业务操作编码相同 |
| Sha256 | 该执行器独立随机凭据的 SHA-256 十六进制摘要。调用时以 Bearer 提交原凭据，用户证明通过 `X-Nexus-Subject-Proof` 独立传递 |

当前实现支持单个受控 Read 用途、单一贡献功能与一份组织任职下的共享条件组。清单声明 `organizationField=organizationId` 和变量 `assignment`。规则可用非空 and、or 嵌套组合 `owner eq currentUser` 和 `projectMember`，相应字段为 id，变量和关系均须登记。分配组织及下级组织解析为 `in` 参数。本地执行器用已认证主体确认非空项目的当前成员关系。租户隔离、软删除等业务约束仍由接入服务执行。

请求中的 `capabilities` 逐项声明组合、比较、具名关系和掩码能力。例如隔离商品使用 `["and","or","comparison","relation:projectMember","mask:Phone"]`。服务端返回当前授权分支的有效读取级别和脱敏方式，不授予写入或其他字段操作。多来源、额外用途、附加资格限制无法完整编码时拒绝。已配置的强制执行器依赖本地代码，当前不能转换成 1.0 表达式，因此拒绝公开服务计划，本地执行继续严格应用该约束。未配置执行器时不开放服务阶段决策。

只读服务计划要求清单中该用途的每个字段 `permissions` 均为空。即使某个角色没有取得查询能力，只要清单声明了筛选、排序或统计上限，1.0 服务阶段也会返回 403 且不签出计划。隔离商品的[协议一致性用例](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/PolicyConformanceTests.cs)分别验证两种发布方式。显式发布只读清单时，对比同一清单下的协议结果和网关列表。启用[成本查询](field-permission.md#查询与派生字段)时，本地执行器仍可在当前授权范围内读取，未取得统计许可时直接请求汇总也会被拒绝。

调用方或主体证明无效返回 401，能力不足、调用越界或授权不成立返回 403，目录过期返回 409。失败响应没有计划。隔离商品路由只存在于测试宿主。下方 Sales 示例描述通用协议和固定输入，不能直接作为已注册的 IAM 生产入口调用。

## 服务端示例

假定 [Sales 清单](registration.md) 已生效，张三持有一厂角色，仅可读取一厂内本人或本人项目的订单。网关对相同入口发起 stage 为 gateway 的决策。以下为服务复核的 DecisionRequest，省略实际 HTTP 凭据。

```json
{
  "schemaVersion":"1.0","application":"Sales","stage":"service","api":"Order.GetList",
  "operation":"Order.List","revision":"r17","mode":"user",
  "capabilities":["comparison","and","or","relation:projectMember","mask:Phone"]
}
```

Decision 样例如下。分支内保留角色绑定的工厂边界。mandatory 还可表示主体选择、强制约束和委派限制的交集。

```json
{
  "schemaVersion":"1.0","decisionId":"D51","revision":"r17","snapshot":"S105",
  "stage":"service","api":"Order.GetList","operation":"Order.List",
  "plans":[{
    "resource":"Order","action":"Read","purpose":"List",
    "mandatory":{"type":"all"},
    "bindings":{"me":{"type":"id","values":["U1"]},"plant":{"type":"id","values":["F1"]}},
    "branches":[{
      "id":"A1",
      "condition":{"type":"and","children":[
        {"type":"comparison","field":"factory","operator":"eq","binding":"plant"},
        {"type":"or","children":[
          {"type":"comparison","field":"owner","operator":"eq","binding":"me"},
          {"type":"relation","name":"projectMember"}
        ]}
      ]},
      "fields":{"phone":{"read":"masked","mask":"Phone","permissions":[]}}
    }]
  }]
}
```

## 表达协议 1.0

执行组件按下列规则做跨语言一致性测试。OpenAPI 负责结构，以下约束还需语义校验。运行端只接受已协商版本。新增不兼容节点升级协议，未知规则不可忽略。

| 元素 | 语义 |
| --- | --- |
| all、none、and、or | 真、假、非空子项全真、非空子项任真。先验证整棵树再求值，不能短路跳过未知节点 |
| comparison | field 对应逻辑字段，binding 引用具名参数。eq、ne 和有序比较需恰好一个值，in 接受同类型集合，空集合恒假。isNull、isNotNull 无参数 |
| 类型 | ID 与字符串区分大小写、按原值精确比较，不自动裁剪、折叠或跨类型转换。无序类型只接受相等、集合与空值测试 |
| 数值与时间 | 线上的 values 使用字符串。integer 为十进制整数，decimal 为十进制精确值，禁止浮点近似比较。boolean 仅 true 或 false。instant 使用带偏移的 RFC 3339 时刻并转 UTC，date 使用 YYYY-MM-DD。业务日期按明确业务时区计算 |
| 空值 | 除显式空值测试外，遇到 null 一律不匹配，包括 ne。字段不存在、参数缺失和类型不符属于无效规则，不能当成 null |
| 变量与关系 | IAM 按单次分配解析动态变量为 bindings。relation 按登记名称调用本地适配器，用已验证身份和当前资源判断。无法确认关系即停止执行。当前 IAM 通过独立资格维护强制条件。清单中的 mandatory 和 mandatoryBindings 仍保留在协议中，发布时拒绝内嵌值 |
| 字段 | masked 必须指定可执行的掩码。按用途取 fieldCeiling、系统约束和行分支许可的交集。普通字段在分支未单列时继承用途内的资源许可，受控或敏感字段缺省关闭。只允许清单规定的操作，实际输出按[字段规则](field-permission.md)合并 |

## 跨语言验收向量

下载[固定输入与预期结果](policy-vectors.json)。`manifest`、`request`、`decision` 分别按 OpenAPI 的 Manifest、DecisionRequest 和 Decision 读取。Sales 和示例版本号用于离线适配器验证。绑定名 `me`、`plant` 对应清单变量 `currentUser`、`assignment` 在本次分配解析出的值。实际执行须使用经过认证的主体和实时关系。

1. 对 `rows` 按记录编号执行完整计划。项目成员查询读取测试上下文的 `projects`，结果与 `expected` 比对，包括键是否出现。掩码 Phone 保留合法 11 位数字的前三位和后四位，中间替换为四个星号。无效格式输出四个星号。
2. 对 `comparisons` 中每一项独立增加类型为 `fieldType` 的受控字段 `sample`，填入 `value`。合入该项可选的 `bindings`，用 `condition` 替换计划的 `mandatory`，检查 V1 是否匹配 `matches`。另将 decimal 参数类型改为 string，应拒绝执行。
3. 对 `rejections` 每项从原样例重新开始。按 `path` 的属性名和零起始数组下标定位，替换为 `value`。即使记录集为空也必须拒绝整份计划。结构校验无法代替字段映射、变量类型、关系登记和执行能力检查。

每个执行组件必须对相同输入得到相同结果。由服务端验证的 U1 参与 P1，未参与 P2。四条记录都带同一手机号，结果按示例执行。

| 样例 | 输入 | 预期 |
| --- | --- | --- |
| V1 | F1、U1、P2 | 命中本人，手机号脱敏，factory 隐藏 |
| V2 | F1、U2、P1 | 命中关系，手机号脱敏 |
| V3 | F2、U1、P1 | 被工厂边界排除 |
| V4 | F1、U2、P2 | 两个 OR 分支均不命中，四条记录中的可见总数为 2 |
| V5 | owner 为 null，条件 owner ne U1 | 不匹配，改为 isNull 命中 |
| V6 | ID 为 u1，参数为 U1，或 in 空集 | 均不匹配 |
| V7 | decimal 的 1.00 与 1.0，两个值均声明为 decimal | 相等，若一方为 string 则拒绝规则 |
| V8 | 2026-12-25T08:00:00+08:00 与 2026-12-25T00:00:00Z | 作为 instant 相等 |
| V9 | 未知运算符、空 AND、缺掩码、未登记关系、缺字段映射 | 整个计划拒绝执行 |

Python 侧遵守[项目约定](../../../fast-api/AGENTS.md)，文件与 IAM 均通过公开契约访问。向量检索还须限制候选、重排、引用和缓存范围。其他语言 SDK 和真实服务互操作尚未实施。

## File 整个文件授权与许可调查

[整件许可与管理范围](../../file/authorization/whole-grants.md)沿用 VersionGrants 的站点资格。四个新管理操作通过网关按实际方法和路径预判，服务另以 FileQaProfile=site 的专用执行器调用 [POST /authorization/v1/file-qa-decisions](file-qa.draft.yaml)。仅允许独立登记的 Operations。FileGrants 的 GrantAll 按 Create 用途配置写字段，Remaining 可为隐藏的 userId 仅授权 filter。仅对该模块和操作开放这些字段选项，不继承 01 创建或查看权限。授权来源、组织范围与字段必须在本次分配上完整命中。对已有管理委派限制的操作者不提供跨组织调查。调查结果仅表示站点资格，不是读取凭据。
