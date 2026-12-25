# 权限清单注册与发布

[协议](openapi.yaml) · [使用清单完成一次决策](integration.md) · [网关匹配](api-permission.md)

## 接入者要提交什么

接入前由 IAM 登记应用、发布身份及其允许管理的模块，运维独立配置可信目标。每个模块提交完整清单，按模块比对增量。应用与模块来自 URL，租户来自可信身份。下面是 `PUT /authorization/v1/applications/Sales/modules/Order/manifest` 的 Manifest 样例，使用首发基线 `0`。

```json
{
  "schemaVersion":"1.0",
  "moduleVersion":"1.0.0",
  "baseRevision":"0",
  "features":[{"code":"Order.View","name":"查看订单"}],
  "resources":[{
    "code":"Order","name":"订单","classification":"controlled",
    "organizationField":"factory",
    "relations":["projectMember"],
    "fields":[
      {"code":"department","type":"id","classification":"ordinary"},
      {"code":"owner","type":"id","classification":"ordinary"},
      {"code":"factory","type":"id","classification":"controlled","provider":"Factories"},
      {"code":"phone","type":"string","classification":"sensitive","mask":"Phone"}
    ]
  }],
  "apis":[{
    "code":"Order.GetList","name":"订单列表","operation":"Order.List",
    "mode":"feature","subjects":["user"],"enabled":true,
    "routes":[{"method":"GET","path":"/api/orders"}],
    "linkedFeatures":"Order.View",
    "uses":[{
      "resource":"Order","action":"Read","purpose":"List","contributingFeatures":["Order.View"],
      "fieldCeiling":{
        "department":{"read":"plain","permissions":[]},
        "owner":{"read":"plain","permissions":[]},
        "phone":{"read":"masked","mask":"Phone","permissions":[]}
      }
    }]
  }],
  "providers":["Factories"],
  "variables":["currentUser","assignment"]
}
```

每个用途的 `fieldCeiling` 由模块按允许列生成，普通字段可以按公开 DTO 约定生成，无需逐字段手写。缺少上限拒绝发布，空对象表示该用途不披露也不接收写入字段。字段上限只限定该用途，不能为角色增加授权。框架为判断范围读取的内部归属键不自动成为可返回、可筛选字段。例如这里 factory 用于组织边界，调用者不能读取其原值。

示例发布响应（Revision）如下。

```json
{"revision":"r17","moduleVersion":"1.0.0"}
```

`schemaVersion` 约束语言无关的数据结构，`moduleVersion` 标识模块发布物，`revision` 标识整个应用当前可用的目录版本。计算结果另有授权依赖指纹。注册成功不自动给任何角色新增授权。

## 发布顺序与冲突处理

1. 开发环境可启动扫描，生产推荐 CI/CD 发布，两者调用同一个幂等接口。先验证身份和所有权，禁止跨应用、跨模块覆盖。运行身份默认无发布权。普通副本启动不得抢占发布基线。
2. 对同一模块版本比较规范化清单内容。相同内容重发不再修改状态，先识别重放再检查基线。历史版本重发不能回退激活状态。同版不同内容、过期基线或清单冲突返回 409。回滚使用当前基线发布经过评审的新版本。
3. 校验协议主版本、稳定编码、资源分类、继承环、字段类型、可用能力、显式用途、强制条件与功能引用。作用域内编码唯一。删除仍被引用的字段或功能时列出受影响配置，禁止默默移除约束。关系、变量、掩码与执行器只可引用已登记能力。
4. HTTP 入口至少有一条路由。非 HTTP 的 task 和 internal 入口用空路由，只能由对应执行器调用。按部署可达范围分析冲突，忽略占位符名称差异，保留类型、方法和枚举判别条件。等价模板、无确定优先级的交叠、JSON 判别缺少上限或枚举交集均拒绝。网关和目标服务需对同一组边界样例匹配一致。
5. 比较上次模块默认、当前管理员覆盖与新默认。保留兼容覆盖，冲突项需显式解决。新增 API 即使关联既有功能也须先确认启用对已有角色的影响，禁止静默扩大授权。移除项停用并保留引用及历史，禁止将旧编码复用于新语义。
6. 在事务中激活一致版本、记录差异及通知。读者只能取得完整版本。失败保留上份清单，未发布的新接口继续关闭。滚动部署期间仅允许清单和实例均支持的操作，遇到版本缺口返回冲突或不可用，不能放宽为路径前缀授权。

## 管理员可调整的内容

模块拥有 API 语义、路由、允许的主体与方式、必需功能、资源用途和字段上限。管理员可在上限内启停、收紧允许主体、调整普通功能关联、配置角色及数据范围。按当前关联重新生成可贡献范围的功能集合，任何关联都需明确用途。目录可按应用、模块、分组、主体、变更版本搜索，可批量预览关联和生效角色。参数说明来自已登记的接口契约，禁止将说明引用解释为任意代理地址。

工厂、项目和客户选项通过 `listPermissionOptions` 调用所属模块的可信提供者。请求带字段、资源、搜索条件、游标和管理委派凭据，结果为可管理的标识与名称。保存前复核选项资格，停用、缺失和越界引用不得放大许可。IAM 只保存引用及必要展示信息，不复制业务关系全量明细。

当前同宿主按[业务选项与项目成员](data-permission.md#业务选项与项目成员)接入。资源清单的 `projectId`、`organizationId` 使用 `id` 类型，字段的 `provider` 必须列入模块的 `providers`。宿主通过[公开提供者契约](../../../aspnet-core/framework/src/Nexus.Application.Contracts/Authorization/IPermissionOptionProvider.cs)注册本地适配器，按应用、模块、资源、字段与提供者编码匹配。主体、租户和委派组织由 IAM 传入，不接受浏览器指定提供者、凭证或回调。隔离商品宿主使用本地适配器，跨宿主的 HTTP 提供者协议保留在 [OpenAPI](openapi.yaml)。

以下 [PermissionChanged 变更通知](openapi.yaml) 仅携带更新索引。

```json
{"eventId":"E17","tenant":"default","kind":"ApiPermissionChanged","objectId":"Sales","version":17,"occurredAt":"2026-12-25T04:00:00Z"}
```

消息只用于刷新，不能作为请求授权。对象的单调版本与应用目录的不透明 revision 分别使用。

## 首发部署与目录查询

P1 工单 01 的发布端由 IAM API 宿主承载，部署前通过 DbMigrator 应用 PermissionManifests 迁移。运维人员先在 IAM 注册并启用业务应用，再通过 HTTPS 直连 IAM 协议端点。后续版本仍由限定发布身份通过同一协议提交。

发布身份使用独立的随机 Bearer 凭据。每个发布者使用至少 32 个随机字节的十六进制字符串，原值仅交给获准的发布程序。IAM 配置下列项，`release` 是审计可见的身份名。

| 配置项 | 示例或含义 |
| --- | --- |
| `Authorization__Publishers__release__Application` | Sales |
| `Authorization__Publishers__release__Module` | Order |
| `Authorization__Publishers__release__TokenHash` | Bearer 原值的 UTF-8 字节计算 SHA-256 后的十六进制摘要 |

每个凭据仅用于单一应用及模块。未配置、身份不唯一或使用普通用户令牌时拒绝发布。撤销时移除对应配置并确保所有副本加载新配置。此用途不签发业务令牌。

具有 `IAM.Applications` 的 IAM 管理员可访问 `GET /api/iam/applications/Sales/modules/Order/manifest?code=Order.GetList`。可选的 code 精确匹配功能、资源或 API 编码，未指定 code 或命中时返回 application、module、revision 和完整 manifest。模块或指定编码不存在时返回 404。

同一权限也可访问 `GET /api/iam/applications/Shop/modules/Goods/manifest/history/r2`，读取该模块在指定版本写入的历史快照。历史接口使用该模块的确切写入版本，未写入该版本时返回 404。当前查询始终返回应用最新目录版本，供下一次发布填写 baseRevision。旧清单完整重发时，响应中的 revision 仍为当前应用版本，moduleVersion 为重放的模块版本，当前清单保持不变。

审计中的 actor 为配置中的身份名，application 和 target 分别标识目标应用与模块。ManifestPublished 表示激活，ManifestReplayed 表示幂等重放，ManifestDenied 表示发布凭据或归属不符，ManifestInvalid 和 ManifestConflict 分别记录声明校验失败与版本冲突。管理员按响应中的关联标识查询安全历史。不要将凭据写入清单或审计字段。

发布请求上限为 1 MiB。当前按对象属性无序、数组有序的 JSON 值比较重放内容，租户沿用单租户宿主。首次创建应用目录时使用基线 `0`，已有目录中添加新模块时使用当前应用 revision。内置[字符串掩码](field-permission.md#角色字段读取配置)包括 Phone、Email、IdCard、BankCard、Name、Fixed，模块可在 executors 登记[独立强制策略](policy-engine.md#资源强制策略)的执行器名称。清单内嵌 mandatory 与 mandatoryBindings 仍未开放，提交未支持的属性会拒绝整份清单。

## 升级、预检与覆盖

部署前执行 [ManifestOverrides 迁移](../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md)。同一应用内沿用目录版本并追加历史。发布与覆盖按应用串行处理，管理员变更也会推进 revision。GET 返回模块发布的 manifest 和按 API 编码分组的 overrides。采用覆盖后的入口定义执行，省略的属性继承模块声明。

以 `/api/iam/applications/Shop/modules/Goods/manifest` 为例，以下操作均需 IAM.Applications。

- 向 `/preview` 子路径 POST 完整候选清单。响应与当前目录相同，附带 conflict。空值表示本次检查通过，replay 表示重复提交，其他值是冲突或无效声明的错误码。预检不占用基线，发布程序提交时会重新检查。
- 向 `/overrides/Product.GetList` 子路径 PUT `{"revision":"r1","disabled":true,"subjects":["user"]}`，还须具备 IAM.Roles。本次写入同时替换该入口的停用和主体限制。subjects 必须是声明主体的非空子集，省略时恢复模块声明。disabled 必填，设为 false 时取消管理员停用，不改变模块停用状态。过期 revision 返回 409，需要先重读目录再决定是否提交。安全历史中的 ManifestOverrideChanged 记录目标和版本。
- 对功能级入口还可在同一请求中写入 `linkedFeatures`，例如 `{"revision":"r2","disabled":false,"linkedFeatures":{"operator":"or","children":["Team.View","Directory.View"]}}`。省略关联时保留既有覆盖，显式 null 时恢复模块普通关联。只能引用当前模块已声明的功能，关联变更后原有数据用途的贡献功能仍须有效。不能写入 requiredFeatures 或取消契约必需权限。参见[角色功能与共享详情](api-permission.md#角色功能与共享详情)。
- 通过同一应用的当前目录和历史快照核对发布声明与覆盖。已移除的功能、API 和资源只在历史中保留，旧编码禁止复用。撤销升级需从当前基线提交兼容的新版本。

本阶段采用保守的升级检查。允许同编码改名、替换路由、收紧主体或停用。已有操作、模式、关联表达式、强制条件和用途须保持一致，不能扩大主体、重启模块已停用的 API 或改变已登记字段的约束。新 API 如关联既有功能须先声明停用。只有完全依赖新功能的功能入口可在升级时直接登记为启用。管理员覆盖与新默认不兼容时，须先审查并处理冲突。清单发布不会授予角色任何新权限。

同一应用内按方法及逐段约束比对路由。参数名不区分入口，固定段与不相交的 UUID 可以并存。路径参数用 parameterTypes 标记 uuid、integer 或 segment。query 和 json 判别要求相同来源、同名且枚举值互斥，json 必须声明正数 maxBytes。路径判别值须能匹配对应参数。未登记执行能力的入口继续关闭。

## .NET 模块发现与发布

工单 04 提供[清单发现](../../../aspnet-core/framework/src/Nexus.HttpApi/README.md#权限清单发现)与[发布客户端](../../../aspnet-core/framework/src/Nexus.HttpClients/README.md#权限清单发布)。原隔离商品示例仍单独运行。接入方在模块的应用契约上声明操作，在实体上声明逻辑资源和字段。宿主提供独占的路由前缀和本模块完整的持久化映射。以商品列表为例，API 编码、业务操作和用途均来自契约，实际路径及方法来自 ASP.NET Core 的最终路由表。

```csharp
[OperationPermission("Product.View")]
[PermissionApi("Product.GetList", "商品列表", "Product.List")]
[ResourceUse("Product", "Read", "List", new[] { "name" }, "Product.View")]
Task<string[]> ListAsync();
```

`PermissionManifest.Discover` 返回可直接按协议提交的 JSON 值。开发启动时在全部路由映射后、接收业务请求前显式调用发布客户端。生产部署可离线生成同一发布物并通过受限发布程序提交。普通运行副本不配置发布凭据，不参与发布。两条路径使用相同模块版本和基线。冲突时保留现有目录，核对发布物再处理。

```csharp
var receipt = await ManifestPublisher.PublishAsync(client, "Shop", "Goods", publisherToken, manifest, ct);
```

外部接入者可直接将[独立商品 JSON](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/TestData/product-manifest.json) 作为 PUT 请求体。请用本模块的凭据和归属地址。提交后通过管理员目录接口查询完整清单，核对功能、API、资源、用途和字段上限。

### 当前发现范围

- .NET 发现面向启用的用户功能入口。每个端点声明独立的稳定编码和操作。多个 OperationPermission 功能按 AND 处理，只有 ResourceUse 明确列出的贡献功能参与范围。受控前缀内缺声明、缺用途或引入未知字段时整份生成失败。
- 参数仅支持单路径段。Guid 必须有 guid 约束，int 和 long 需要对应约束，string 使用无约束段。可选段、混合段、通配路径或绑定类型与路由不一致时停止发布。
- [实体及字段分类](../../../aspnet-core/framework/src/Nexus.Domain.Shared/README.md#逻辑资源声明)来自模块元数据。ResourceUse 的必填读取列表决定可读原值的字段，WriteFields 单独声明可写字段。只写字段的 read 为 hidden。两个列表都为空时上限为空对象。其他用途能力、主体模式或选择器使用已支持的显式协议声明，不从命名猜测。实际数据访问和输出保护需配套执行组件。
