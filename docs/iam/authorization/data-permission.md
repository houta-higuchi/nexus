# 行级数据权限与写入校验

[总体设计](design.md) · [策略合并](policy-engine.md) · [字段权限](field-permission.md)

## 一次声明与执行边界

资源独立于物理表。订单可以映射订单头、明细、附件及操作记录，销售报表可映射订单与客户的投影。反向也允许同一实体支撑不同逻辑资源，但执行时必须能从已注册的操作明确选出用途。数据库字段、别名和关联键保留在本模块。

| 分类 | 访问规则 |
| --- | --- |
| 业务受控 | 每个操作声明资源及用途，由 IAM 返回相应范围。没有范围即拒绝 |
| 公共基础 | 仅按显式声明共享，如计量单位只读。写入另行授权 |
| 内部系统 | 仅指定内部用途及身份使用，如迁移或清理 |
| 继承 | 明确主资源和关联路径，直接从子对象查询仍受主资源限制 |
| 未分类 | 静态或启动检查失败。运行时禁止按受保护业务数据访问 |

开发者只声明资源、字段、操作、归属和关系，使用受支持的数据访问接口。框架从应用契约建立作用域，普通方法继承上下文。内层调用需声明的用途只能收窄。进入独立服务重新决策。后台入口绑定执行身份。退出、异常和取消都要释放上下文，池化连接与下一请求不得继承前次身份。

例如“创建订单”可新增订单及继承的明细、读取客户摘要、产品单价和可用库存。每项用途单独绑定资源、动作、允许字段与范围。内部价格计算无需开放客户完整资料。操作尝试访问其他受控资源时拒绝。系统不得通过方法名、HTTP 动词或表名猜测授权用途。

## 查询与关系

- 个人、当前授权组织、子树、指定组织、工厂、项目、业务属性、全部及组合条件由管理员配置。动态变量覆盖当前用户、主组织、授权组织、组织子树、对应公司或工厂、业务日期及登记扩展。缺失必需变量或映射时不得省略条件。
- 对每个数据源先限定可访问记录，再关联、投影、去重、分组、统计、排序、分页和导出。`total` 与 `items` 共享同一范围。按 ID、缓存、已跟踪实体、延迟加载和直接查询子实体都要执行。缓存命中不授予资格。
- 订单明细按显式父键检查主订单，孤立记录默认不放行，循环继承在发布时拒绝。独立客户与产品按各自用途过滤。左连接隐藏的关联不得被投影、计数或用作推断条件。业务依赖必需关联时，缺少授权必须停止相关操作。
- 项目成员、负责客户、目录关系等由模块提供受控关系表达式或适配器。大集合使用本地关系查询或受限服务查询，不将海量 ID 装入令牌。服务只持有自身模块的投影或经授权获取的公开数据。关系不可确认时停止访问。
- 关系可按操作定义“任一”或“全部”，并显式声明空集语义。示例为 File 多目录浏览和整体删除。不能先移除不可见关联再判断全部。未归档需独立规则，遵守 [File 既有评审边界](../../file/authorization/design.md)。

## 写入与原子性

| 操作 | 强制检查 |
| --- | --- |
| 新增 | 服务端填充创建人，验证拟写入的组织、关联父项及可写字段，禁止伪造系统字段 |
| 更新 | 从可信存储取得旧记录，检查旧行的 Edit 范围。按实际提交字段合成新状态，再校验目标范围、归属、父项和字段权限 |
| 转移 | 单独的转移操作，校验来源、目的地和可变字段。普通编辑无权跨越边界 |
| 删除、恢复 | 针对原记录检查相应动作。软删除状态及恢复范围按用途处理，不能因关闭普通列表条件而放开所有记录 |
| 批量 | 按条件执行时仅选择已授权记录。显式 ID 逐项检查，默认在同一事务全成或全败。允许部分成功的任务逐项提交、统计失败并支持重新鉴权的重试 |

写入时保留原版本或相应并发条件，在数据库事务内确保实际命中的旧记录仍满足条件。发生冲突时不得套用过期的记录状态。未提交字段保留，显式 null 表示写入。新增、修改、关系变更和批量路径均须检查最终值。此处校验的是业务数据，授权时点按[执行快照](policy-engine.md)处理。

## 框架落点与受限例外

| 访问方式 | 必须具备的执行能力 |
| --- | --- |
| LINQ、Repository、Include、Join | 基于用途注入可翻译的过滤表达式，保留已有软删除等约束，禁止取出全量数据后再做分页过滤 |
| 跟踪保存、附加实体、批量更新和删除 | 保存前检查可信原值和新值。绕过变更跟踪的命令须有受控谓词、更新列检查和结果约束，无法证明则禁用 |
| 原生 SQL、存储过程、独立连接 | 只开放已登记、参数化、有契约测试的执行接口。封闭不支持的路径，禁止通过任意 SQL 拼接或全局关闭过滤器来适配 |
| 对象存储、检索、业务缓存 | 按逻辑资源授权后才能打开内容。检索在候选生成阶段应用范围，受限片段不得进入重排、模型上下文、引用或共享缓存 |

**完整性校验**　客户编码的唯一性必须覆盖声明的完整业务键域。框架只为经登记的用途提供受限判断，数据库唯一约束最终处理并发。删除引用检查、库存和核算按用途返回必要结论。不能把内部接口作为随意探查其他客户的查询服务，错误信息不得披露隐藏记录。业务代码无关闭权限的开关。迁移、维护与系统任务使用显式身份、限定用途和审计。

通过架构测试限制直接依赖驱动、忽略查询过滤、非受控命令和绕行仓储。普通方法只保留业务状态、数值及领域规则。受控数据源尚无可靠适配时禁止开放该路径。

## 角色范围设置

在 IAM Admin 角色页选择应用，打开「业务功能」。每个可贡献范围的功能按业务操作、资源、动作和用途分别设置。空白表示该功能在这个用途下没有行权限。取消勾选功能并保存会同时移除对应的范围。没有分配授权组织时，「授权组织」和「授权组织及子树」均不匹配。选择「全部」也要受该次分配的组织边界限制。

角色功能接口 `GET /api/iam/roles/{id}/features/{application}` 返回 `contributions` 与 `scopes`。前者把可配置项映射到功能编码，后者保存已配置项。键依次由功能、操作、资源、动作和用途组成，各段用 URI 编码后以斜线连接。客户端应保留服务端返回的原键。示例键为 `Product.View/Product.List/Product/Read/List`。

同一路径 PUT 时提交 `revision`、`features`、`scopes` 和[字段读取配置](field-permission.md#角色字段读取配置) `reads` 完整替换。范围值为 `self`、`organization`、`subtree`、`all` 或 `policy:策略名称`。省略范围视为空配置。清单外、未勾选或仅限准入的功能不得配置范围。角色功能版本或清单已变化时重新读取后再保存。

## 共享行策略

角色功能读取结果的 `policies` 列出同一应用的具名条件组。在用途范围选择 `policy:工厂规则` 即可引用「工厂规则」。创建或编辑时随角色变更提交一个 `policy`，同时在勾选功能的至少一个用途引用它。名称在应用内唯一，最多 64 个字符。新建版本为 0，编辑带回读到的版本。冲突返回 409，需重新读取再核对后保存。单纯复用只提交范围引用。共享条件依赖用户分配，机器角色不得引用。

下例中，每次分配只允许授权组织本级的数据。主组织可看该组织内所有记录，其他组织只看本人记录。角色的授权组织边界、选中组织与租户隔离始终保留。

```json
{
  "name": "工厂规则",
  "version": 0,
  "condition": {
    "type": "and",
    "children": [
      { "type": "comparison", "field": "organization", "operator": "eq", "binding": "assignment" },
      { "type": "or", "children": [
        { "type": "comparison", "field": "owner", "operator": "eq", "binding": "currentUser" },
        { "type": "comparison", "field": "organization", "operator": "eq", "binding": "primary" }
      ] }
    ]
  }
}
```

此处是管理端输入。组 `and` 要求全部命中，`or` 要求至少一项命中。根必须为组，最多 6 层、共 64 个节点。空组、多余属性、未知变量、类型不匹配均返回 400。变量按单次分配解析，缺失时对应比较为假。组织仅使用启用节点。

| 比较字段 | 运算符 | 参数 |
| --- | --- | --- |
| owner | eq | binding 为 currentUser，取可信用户 |
| organization | eq、in | binding 为 assignment、primary 或 factory，分别取授权组织、主组织、沿授权组织向上含自身最近的「工厂」。eq 只匹配本级，in 包括启用的后代 |
| projectId、organizationId | eq | value 为受信提供者返回的项目或工厂 UUID，按标识精确比较 |
| businessDate | eq、le、ge | value 为 YYYY-MM-DD，按 Asia/Shanghai 在决策时取当天，分别表示当天、不晚于、不早于 |

[条件组](../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Roles/ValueObjects/RowCondition.cs)只构造受限表达式。每次新决策读取权威策略，已建立的执行快照不重绑。修改影响同应用所有引用角色，取消一处引用不会删除共享策略。变更历史以 DataPolicyChanged 记录策略标识及版本。

## 业务选项与项目成员

角色详情的 `businessOptions` 按用途范围键列出可用能力。项目与工厂选择器仅适用于已登记且存在唯一受信提供者的受控读取或导出用途。通过 `POST /api/iam/roles/{id}/features/{application}/options` 发送以下内容。首次省略 `cursor`，翻页时带回上次的 `nextCursor`。单页 1 至 100 项，返回 `items`，每项只含 `code` 与 `name`。每次搜索都重新核验角色管理权、应用、角色和当前委派，先过滤后分页。

```json
{"scope":"Browse/IAM.Product.List/Product/Read/List","field":"projectId","search":"生产","limit":20}
```

共享策略可要求商品属于指定工厂且本人负责或参与项目。示例中的工厂标识需替换为当前选项返回的标识。

```json
{
  "type":"and",
  "children":[
    {"type":"comparison","field":"organizationId","operator":"eq","value":"3d098c95-c4bd-43c6-a7ed-87d64a65a713"},
    {"type":"or","children":[
      {"type":"comparison","field":"owner","operator":"eq","binding":"currentUser"},
      {"type":"relation","name":"projectMember"}
    ]}
  ]
}
```

- IAM 保存条件中的标识或关系名。保存及复用已有策略时，按每个引用用途匹配当前资源、字段和提供者，按本次委派重新检查标识。停用、越界、类型错误、未登记的标识会使整次变更失败。已有策略仍受共享策略受益人与管理边界检查。
- 清单在 `resources[].relations` 登记 `projectMember`。受控仓储给 `RowAuthorization.Filter` 提供项目和当前成员判断两个表达式。成员判断只读取业务模块自身按主体、租户限定的关系查询。项目为空或没有成员关系时该分支不命中。缺少适配器、无法确认关系或引用失效时停止访问。
- 每次请求都按当前关系判断。成员 ID 不写入令牌或 IAM 策略。投影字段时使用同一行的项目和成员判断。现有仅支持组织、负责人的查询、写入及操作提示不能借用项目范围。

## 隔离商品服务的查询执行

仅在[测试宿主](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/ProductFixture.cs)装配商品控制器。同站点的网关预判和服务复核均使用实际契约与当前有效清单。受保护入口用 `IamEndpoint` 绑定 IAM 站点认证，契约声明入口、可贡献的功能和资源用途。可选单值查询参数 `organizationId` 必须是当前有效任职的组织标识。选中后只保留该组织的行，客户端请求头不能切换租户。

- 每次分配分别求值。本人按主体标识匹配，有组织时同时限制归属。授权组织匹配当前分配的组织。子树包含该组织及启用的后代。全部对全局分配不增加行条件，对组织分配仍受该组织子树限制。没有组织时不自动使用主组织。
- 普通查询从仓储获取已过滤的数据源。执行上下文绑定实际用户、宿主租户和操作，仓储映射归属和所有者属性，保留宿主的全局过滤器。未能唯一确定用途或执行身份变化时拒绝查询。列表、数量、求和、排序、分页和按名称查找均在该数据源上执行。
- 编辑前加载使用编辑范围。目标未命中时通过专用可见性用途仅判断是否存在可见行，用于区分 403 和 404。输出不包含可见性用途取得的字段。导出独立声明下载用途。页面参数不能改写用途。

[组合规则](policy-engine.md#从入口到记录)应用于每个用途。范围按请求从当前授权来源解析，不缓存到下一次请求。IAM 会话和内置权限仍按原版本机制验证。测试宿主不启动通知发布，两个实例独立读取权威状态。

## 隔离商品明细与客户摘要

[商品契约](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/IProductAppService.cs)为关联明细和直接查询分别声明操作。两个操作都需要配置 `Product/Read/Contents` 和 `ProductPart/Read/Contents`，任一用途没有命中时均无明细。分配给子项的「全部」无法越过主项范围。

- `GET /api/iam/products/contents/by-product/{name}` 读取指定商品下的明细，按明细 ID 排序，最多返回 100 条。
- `GET /api/iam/products/parts/{id}` 直接按明细 ID 获取记录。主项不存在、主项或明细不可见均为 404。

[明细声明](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductPart.cs)以 ProductName 对应商品的 Name。关联键不进入发布清单。父项提供可信组织和所有者，两侧都保留租户过滤。查询只输出该用途允许的 label。当前适配器支持单级、单键继承查询。父项本身仍需继承或缺少对应的执行映射时拒绝访问。普通写入接口不允许绕过父项检查修改继承资源。

下单与客户详情共用 [ProductFields](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductFields.cs) 表示字段。客户是独立资源，订单中的客户外键只维护引用完整性。

- `GET /api/iam/products/customers/{id}` 需要 `Browse` 功能下的 `IAM.Product.Customer` 操作，`OrderingCustomer/Read/Detail` 允许返回名称和普通地址。
- `POST /api/iam/products/orders/{number}/{customerId}` 需要 `Create` 功能下的 `IAM.Product.Order` 操作。订单按 `ProductOrder/Create/Target` 校验目标归属和允许写入的订单编号、客户 ID。必需的客户按 `OrderingCustomer/Read/Summary` 独立过滤，隐藏与不存在均为 404。即使拥有客户详情范围，该操作也只能返回名称。地址、组织及所有者键均不输出。
- 下单时请求体传 `{}`。收到任何客户字段（包括显式 null）均按客户修改检查。下单操作未声明客户编辑用途，返回 403，整单不保存。即使请求携带其他用途参数也不能获得编辑或详情权限。

## 隔离客户完整性校验

[隔离商品数据库](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductDatabase.cs)在写入时检查完整业务键和引用。仅有对应操作和用途写权限的请求能走到约束检查。业务代码没有判断任意编码是否存在、按编码读客户或列出引用的接口。

- `POST /api/iam/products/customers` 使用 `Create` 功能下的 `IAM.Product.CustomerCreate` 和 `OrderingCustomer/Create/Target`。请求体示例为 `{"code":"C3","name":"录入客户"}`。编码不能为空白，最多 64 个字符。名称和编码以外的字段拒绝写入。编码按原值在租户内唯一，组织和所有者不参与该键。PostgreSQL 唯一索引将空租户视为同一键域。并发写入同码仅一次成功，冲突返回 409 和 `Nexus.Iam:DuplicateRecord`。响应不携带客户 ID 和资料。
- `DELETE /api/iam/products/customers/{id}` 使用 `Delete` 功能下的 `IAM.Product.CustomerDelete` 和 `OrderingCustomer/Delete/Original`。目标缺失或不在删除范围内时返回 404。订单外键限制删除已被引用的客户，引用方不受当前组织可见范围限制。仍有订单时返回 409 和 `Nexus.Iam:RecordInUse`，不携带订单编号、数量或任何引用方资料。未被引用且在授权范围内的客户可正常删除。

## 隔离商品服务的写入执行

商品写入沿用查询的测试宿主和任职范围。请求字段保留原始键，按操作契约与已发布清单的字段上限取交集。请求体不能指定创建人、所有者或租户，未列入白名单的字段会使整个请求被拒。

- `POST /api/iam/products` 使用独立功能 `Create` 与用途 `Product/Create/Target`。请求体仅包含 `name`、`quantity`。可信用户作为所有者。查询参数 `organizationId` 必须对应有效任职，缺省时使用主组织。目标组织必须启用且满足新增范围。缺少合法默认值时拒绝，不自动选择其他组织。
- `PUT /api/iam/products/{name}` 使用功能 `Update`，按 `Product/Edit/Save` 加载原记录，仅可提交 `quantity`。即使对两厂都有编辑权，普通编辑也不能更改归属。
- `POST /api/iam/products/{name}/transfer` 使用独立功能 `Transfer`。原记录必须满足 `Product/Transfer/Source`。请求体只允许 `organizationId`，目的组织必须启用，转移后的记录必须满足 `Product/Transfer/Target`。所有者保持不变。跨厂转移时不要用查询参数限定单一组织。
- `DELETE /api/iam/products/{name}` 使用独立功能 `Delete`，按 `Product/Delete/Original` 检查原记录。

已有记录未命中操作范围时，仅通过该操作的 `Product/Read/Visibility` 判断是否可见。可见返回 403，不可见与不存在均返回 404。入口资格不足时网关直接拒绝。

商品仓储按调用者实际提交的字段和 EF Core 跟踪到的变更字段共同检查。更新与删除均带原 PostgreSQL 行版本条件。在查询后、保存前发生并发变更时，旧请求返回 409，客户端应重新读取。数据库的行版本和授权版本相互独立。

## 隔离商品服务的同步批量操作

批量请求沿用商品主键 `name` 作为 ID。批量操作和单条操作分别配置范围。

- 批量编辑走 `POST /api/iam/products/batch/update`，使用功能 `Update` 和操作 `IAM.Product.BatchUpdate`，按 `Product/Edit/Save` 检查原记录及结果。`changes` 只接受 `quantity`，不能附带组织、所有者等字段。
- 批量删除走 `POST /api/iam/products/batch/delete`，使用功能 `Delete` 和操作 `IAM.Product.BatchDelete`，按 `Product/Delete/Original` 检查原记录。请求仅提交选择条件或 ID，不接受修改内容。

两类操作使用相同的选择与提交规则。

- 条件选择使用普通字段数量下限。例如 `{"minQuantity":2,"changes":{"quantity":10}}` 只在编辑范围内选择数量至少为 2 的商品。
- 明确 ID 使用 `{"ids":["A","D"],"changes":{"quantity":10}}`。相同 ID 按一次处理。任何 ID 未获授权，整批都不提交。对未获授权的目标只按该批量操作的 `Product/Read/Visibility` 判断可见性。若有不存在或不可见的目标，统一返回 404。其余越权返回 403。
- 两种选择方式必须且只能使用一种。同步请求最多提交 1000 个 ID 或命中 1000 条可操作记录，超限返回 400，不截断提交。成功时返回实际改动的记录数，写入相同数量不计入。全部修改使用一次 EF Core 保存，任一写入出现行版本冲突时整批回滚并返回 409。

## 隔离商品的缓存与特殊查询

[商品仓储](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductRepository.cs)从本次操作已过滤的数据源按 ID 投影。即使 EF 已经跟踪同名商品，也不从本地对象或历史响应直接返回详情。商品不可见与不存在都返回 404。

`GET /api/iam/products/cards/{name}` 先确认授权行和当前字段能力。仅当成本可读时，才允许访问该业务缓存。键按可信租户、主体、操作、资源用途、商品和 PostgreSQL 行版本区分。缓存仅保存已授权的成本值，包括允许披露的空值。未命中时再次按相同范围及行版本读取，避免把另一个版本的值写入缓存。手机号和操作提示按本次执行投影。隐藏成本、失去行权限或缺少当前授权时不能使用旧值。示例采用进程内有界缓存，过期只用于释放空间。

`GET /api/iam/products` 的 `term` 按字面量匹配商品名称片段，未指定时返回全部可见商品。普通查询与显式指定 `command=search` 的特殊仓储查询都在 `IAM.Product.List` 的 `Product/Read/List` 范围内执行。特殊查询使用参数化的 EF Core LIKE 表达式，转义 `%`、`_` 和转义符 `!`。两条路径共享总数、数量合计、稳定排序和分页。未知或重复命令拒绝执行，不接受原生 SQL、存储过程或自定义查询文本。

[架构检查](../../../aspnet-core/test/Nexus.Architecture.Tests/README.md)覆盖模块业务层和隔离商品样例中的未封装命令、独立驱动和过滤器开关。现有项目引用检查继续约束生产模块边界。商品与宿主共用测试程序集，额外检查直接引用 IAM 与 File 内部数据和绕过仓储访问本地跟踪对象的写法。
