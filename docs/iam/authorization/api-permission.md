# API 准入与网关拦截

[总体设计](design.md) · [清单发布](registration.md) · [数据用途](data-permission.md) · [调用身份](integration.md)

## 识别操作

授权目录按可信租户和目标应用区分，API 编码在其中唯一且不随 URL 改名。网关从部署配置解析站点和上游，按 HTTP 方法、规范化路径、参数类型及声明的操作选择器定位唯一入口。目录版本和实际路由必须兼容。禁止只以 URL 前缀匹配权限。客户端不能指定目标地址、权威应用、角色、功能或授权结果。

以下是基于现有 [File 控制器](../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Controllers/Files/FileController.cs) 和 [任务契约](../../file/organization/openapi.yaml) 的拟议映射。示例不激活 File 授权。

| 入口 | 如何区分 |
| --- | --- |
| `GET /api/file/files` 与 `POST /api/file/files` | 列表和上传用不同操作，不能共享只读授权 |
| `GET /api/file/files/operations` 与 `GET /api/file/files/{fileId:guid}` | 固定段与 UUID 约束共同决定结果，清单保留类型 |
| `POST /api/file/tasks/{id:guid}/{operation}` | 路径枚举 pause、resume、cancel、retry 各有操作标识 |
| `POST /api/file/tasks/batch` | 兼容已声明的小型 JSON，顶层 operation 枚举 Link、Unlink、Move、AddTags、RemoveTags、Delete、Restore 分别授权 |

新接口优先独立路由。兼容旧接口时只读取登记的路径参数、单值查询参数或有字节上限的 JSON 枚举。不接受缺失、重复、未知或无法唯一解析的判别值。大小写、解码和路径约束按同一版本规则执行，拒绝歧义路径和不可验证的重写。大型上传及流式内容不在网关扫描，按路由确定权限，操作无法独立识别时先改造契约。后端按真实路由和绑定值再次验证，不能将请求体里的操作名直接当作授权。

### 兼容入口的选择器

[工单 08](changes/0108-operation-selector.md) 的[隔离示例](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/OperationSelectorTests.cs)使用机器站点、独立执行器凭据和角色功能。示例把 Move 与 Delete 登记为两个 API，各自关联独立的功能。Reader 在两项批量操作中仅获 Move。另有 Transfer 功能用于测试 UUID 详情、重试和上传。生产 File 站点及业务路由保持原配置。

[OperationRoutes.MatchAsync](../../../aspnet-core/framework/src/Nexus.HttpClients/Authorization/OperationRoutes.cs) 接受实际 HTTP 请求、可信目录的 apis 数组及取消信号。网关移除外部操作头并用匹配结果请求预判。服务端使用与本地部署相容的目录重新匹配。若存在 X-Nexus-Operation，须唯一且与本地 operation 完全一致。匹配返回 200 仅确定操作，服务仍须用实际凭据、API、操作和相容版本[独立鉴权](machine-identities.md#配置网关和目标)。业务分派使用已复核的操作。自行绑定的操作也须与之相同。

- HTTP 方法与枚举值精确匹配，固定路径段忽略大小写。路径参数支持 segment、uuid 和 integer。路径枚举使用框架解码后的单个段，拒绝残余百分号及反斜杠。
- query 仅接受同名的单值参数。json 只支持未压缩 UTF-8 JSON 对象，判别字段必须是顶层字符串。查询键和 JSON 字段忽略大小写检查重复。
- JSON 路由必须声明正整数 maxBytes。候选入口上限不同时，先以其中最大值限制正文读取，再按实际枚举核对该操作的上限。超限、重复、未知、缺失或解析失败返回 400。无对应路由返回 404。未声明 JSON 判别的路由不读取正文。

## 访问类型

| 类型 | 必要条件 |
| --- | --- |
| 公开 | 模块明确声明允许匿名、部署环境允许且入口启用。仅限该公开操作与明确的公开内容 |
| 身份认证 | 有效身份及适用的账号、会话、客户端状态，个人资料仍限制本人 |
| 应用级 | 上述条件及目标应用准入 |
| 功能级 | 应用准入、强制要求、关联功能表达式全部通过 |
| 服务专用 | 已认证且允许调用目标的服务、具体能力授权、资源约束 |
| 委派调用 | 用户与服务链验证通过，目标明确开放委派，授权按交集收窄 |

类型与允许主体上限由模块声明，IAM 可禁用、收紧、调整普通功能关联。管理员不能自行转为公开或绕过强制条件。已有 `/bff/*` 登录回调、令牌端点、内网预览票据等专用入口继续走各自的可信验证，不由普通 API 清单对外发布。[匿名上传联调](../../file/upload/design.md) 仍需开发或测试环境显式启用，不产生生产豁免。

## 从功能到可访问数据

API 准入需要入口启用、调用方式符合声明、强制要求成立且普通授权条件成立。功能级入口没有关联时拒绝。普通关联默认 OR，可声明有限嵌套的 AND 和 OR，拒绝空组合。角色通过功能获得权限，ERP 同步也注册独立功能，无需 UI 菜单。强制功能不可被管理员的 OR 分支替代。例如分配角色保留 `IAM.Users AND IAM.Roles` 或其经审核的等效细分要求。

**共享入口**　详情入口可供查看、编辑和审批功能使用。各关联显式声明可贡献的详情读取范围。求值时先保留满足的完整功能组合，未满足的 AND 分支不能贡献读取权。仅合并明确授予当前读取用途的分支。强制功能自身不增加行范围。多个贡献者按[组合规则](policy-engine.md)处理。没有明确读取用途则不返回数据。

| 实际调用 | 绑定用途 | 权限结果 |
| --- | --- | --- |
| 共享 GET 详情 | Read | 只合并已授权详情读取范围，前端“编辑页面”标识无效 |
| PUT 更新内部加载 | Edit | 只读取编辑范围，不能沿用 GET 的宽范围 |
| POST 审批 | Approve | 仅审批范围，用户可查看不代表可以审批 |
| POST 导出 | Export | 独立范围及字段导出权，复用列表查询也不能借用列表授权 |

需要不同用途或字段上限时拆成独立操作。调用方提供的参数只能选择已登记的具体操作。后端判定记录、归属与字段，业务模块判定是否已完成、能否撤单等状态。

## 转发与拒绝

外部业务请求在转发前完成准入。网关拿到拒绝或无法证明资格时不上送业务服务。后端在 HTTP 与应用服务边界复核声明，使用同一次服务执行的上下文。直接调用应用服务必须有合法的独立入口或继承的已验证上下文。内部服务直连仍要独立验证。操作停用、关联变化或版本不一致按[权威版本规则](policy-engine.md)处理。

| 场景 | 外部结果 |
| --- | --- |
| 凭据缺失、过期或会话无效 | 401 |
| 缺应用、API、功能、字段写权限或可见记录无操作权 | 403 |
| 无路由、对象不存在或当前主体不可见 | 404，统一响应形态 |
| 判别值非法或请求格式错误 | 400，禁止执行 |
| 权威状态不可确认或无法取得相容的决策目录 | 503，不使用陈旧结果 |

不可见与不存在的内部原因仅在受限审计中区分，不向调用者披露路径、隐藏标识或匹配条数。处理单条写入时，只有明确证明可见才报告对象级 403。

## IAM 管理入口接入

[分批迁移](iam-migration.md)使用管理契约上的 PermissionApi 作为稳定操作编码，例如用户列表为 IAM.User.List，客户端轮换为 IAM.Client.Rotate。未声明稳定编码的其他管理端点保留部署路由编码。候选批次不接管原操作，生效批次同时核验契约门槛、清单启停和当前功能。

[工单 05](changes/0105-gateway-user-list.md)沿用 IAM 管理应用契约的功能要求。网关仅对配置了 `IAM__Api` 的 IAM 站点启用预判。File 站点可单独启用[批量授权](task-identity.md#file-批量任务)，其他站点维持原流程。网关和 IAM API 宿主分别从受保护配置读取以下值。

| 部署位置 | 配置键 | 内容 |
| --- | --- | --- |
| IAM WebGateway | `IAM__GatewayCredential` | 独立生成的高熵 Bearer 凭据，建议 32 个随机字节编码为 64 位十六进制文本 |
| IAM API | `Authorization__Gateway__Sha256` | 对上项原文的 UTF-8 字节计算 SHA-256 后得到的 64 位十六进制摘要 |

凭据只用于 IAM 网关查询和预判，不能复用发布者或 OIDC 客户端密钥。部署时先配置 IAM 宿主，再接入网关。配置缺失或不一致会阻止代理放行。协议通过既有可信 HTTPS 目标传输，支持[客户端证书和追踪关联](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md#跨服务关联)。业务请求及协议的凭据禁止写入日志。

1. 网关验证站点票据与会话，使用独立调用凭据读取 `GET /authorization/v1/applications/IAM/routes`。目录取自绑定了操作声明的 IAM 管理端点，包含方法、路径及参数类型，版本包含实际部署路由的指纹和 IAM 应用的当前清单版本。该阶段只识别固定段、UUID 和单路径段。
2. 网关将唯一匹配的 API、操作、目录版本、`stage=gateway`、`mode=user` 和空能力列表发送至 `POST /authorization/v1/decisions`。协议头 `X-Nexus-Subject-Proof` 来自本站票据中的用户访问令牌。IAM 验证调用方，独立向认证中心核验主体，按当前管理契约检查操作权限。
3. 仅相容的明确许可可进入业务服务。服务再次验证 Bearer 会话，按实际命中的控制器和应用契约复核。用户列表为 `GET /api/iam/users`，需要 `IAM.Access` 和 `IAM.Users`。[用户资料试点](field-permission.md#用户资料试点)还要检查相应业务功能、用途范围和字段许可。网关写入的 `X-Nexus-Operation` 与服务端实际操作不一致时拒绝。缺失该头的直连仍须通过完整授权。

网关按受信站点和目标复用当前路由目录，每次仍经 IAM 确认版本和许可。缓存未匹配或预判返回 409 时重新取一次目录并匹配，仍冲突则返回 503。目标服务独立验证后绑定本次[服务快照](policy-engine.md#iam-管理请求快照)。操作声明决定可用用途，不能因权限名称相同跨操作复用。

成功决策中的 `decisionId` 每次独立生成，`snapshot` 由主体、目录版本、API 与本次实际校验的有效权限集计算，二者都不能用作调用凭据。网关调用凭据缺失或失效时站点返回 503，用户凭据失效返回 401。协议缺失或无法确认时不回退直通转发。

网关目录只包含部署端声明的路由。清单发布、覆盖和恢复都推进应用版本。旧版本预判返回 409，网关重新取目录并匹配后才能继续。路由表的 enabled 标记表示部署端存在该路由，动态启停与主体限制由 IAM 预判和目标服务按绑定的清单操作分别执行。管理配置不能改写站点、目标地址或新增代理路径。

## 角色功能与共享详情

[工单 06](changes/0106-feature-grants.md)在[角色契约](../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Roles/IRoleAppService.cs)增加下列 IAM 管理入口。

| 请求 | 条件与效果 |
| --- | --- |
| `GET /api/iam/roles/{id}/features/{application}` | 拥有 IAM.Roles 的管理员读取该角色在目标应用内的功能及版本 |
| `PUT /api/iam/roles/{id}/features/{application}` | 同一权限。提交上次读取的 revision 和完整 features 编码数组。空数组撤销该应用的全部清单功能。版本过期返回 409，须重读后核对 |
| `GET /api/iam/roles/{id}` | 共享只读详情。要求 IAM.Access 及 IAM 清单中已启用的 IAM.Role.Get 功能级入口。仅返回 id、name，缺声明时拒绝 |

角色分配、应用访问权和内置功能继续由既有入口管理。清单功能按应用、角色标识单独存储。相同编码的清单功能不会赋予内置管理资格。删除后重建同名角色不会继承旧角色的清单功能。部署须先升级 IAM 的 FeatureGrants 迁移。回退前备份 RoleFeatures，降级会删除该表。

对 `PUT /api/iam/users/{id}/roles`，发布前保留 IAM.Users 与 IAM.Roles 双权限门槛，两者可以来自不同直接角色。发布 IAM.User.AssignRoles 后，调用方还必须满足当前目录的 requiredFeatures 与 linkedFeatures。两项均可使用非空 and、or 表达式。强制条件独立判断。角色页只展示关联和要求，实际请求仍以网关、服务端独立检查为准。

## API 管理

[工单 07](changes/0107-api-catalog.md)沿用 IAM.Applications 和 IAM.Roles 双权限。管理路径以 `/api/iam/applications/{application}/modules/{module}/manifest` 为前缀。按应用及模块读取同一份目录快照，批量提交的编码必须在这个模块内。

向 `/apis` 发送 GET，返回应用目录版本 revision、模块发布版本 moduleVersion、覆盖后的 apis、主体上限 declaredSubjects、可关联的 features 和按 API 编码索引的 roles。IAM Admin 按分组和关键词筛选该模块快照，展示路由、参数类型、说明和契约引用。引用只作为文本。roles 仅列出单个角色已满足当前用户功能级入口的普通及强制功能条件的情况。多角色合并、应用准入、内置权限和主体身份仍由实际调用判定。

向 `/overrides` 发送 PUT，一次替换 1 至 100 个不重复的 API 的指定属性。例如只停用共享角色详情可提交以下内容。

```json
{"revision":"r1","codes":["IAM.Role.Get"],"disabled":true}
```

- `disabled: false` 只解除管理员停用。模块未启用的入口保持关闭。
- `subjects` 必须是每个所选 API 声明上限内的非空子集。只修改启停时省略该字段，原主体限制继续有效。
- `linkedFeatures` 按模块中的功能编码或 and、or 表达式替换普通关联。显式 null 恢复模块默认值。省略时保留现状。强制功能、模式、路由和代理目标均不可写。
- 成功追加一份模块快照，安全审计记录 ManifestBatchChanged。版本过期返回 409，须重新读取并核对其他管理员的修改。未知 API、越界主体、无效关联或版本冲突均不保存任何一项。单项覆盖仍按[原有约定](registration.md#升级预检与覆盖)处理。
