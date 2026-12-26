# 字段能力、脱敏与输出

[总体设计](design.md) · [行级权限](data-permission.md) · [决策算法](policy-engine.md)

## 分类与合并

| 分类 | 缺省处理 |
| --- | --- |
| 普通 | 继承该用途的资源权限和 DTO 允许列 |
| 受控 | 独立声明字段能力，缺少明确许可时关闭对应能力 |
| 敏感 | 默认隐藏，显式授权可按规定返回脱敏值或原值 |
| 系统保护 | 模块规定不可放宽的上限。创建人受保护，密码不可读，密钥仅在特定创建或轮换契约返回 |

先按[组合规则](policy-engine.md)求出最终分支，再分别合并本行命中的字段许可。模块发布的用途字段上限 `fieldCeiling` 对普通字段同样有效，未列在上限内的字段一律不能披露或写入。读取按隐藏、脱敏、原值从低到高取允许的最高级。写入、筛选、排序、分组统计和导出独立取并集，最后受强制条件、调用链、用途和系统字段上限约束。字段规则不得扩大行范围。跨组织或其他操作的授权不能贡献字段许可。

建议同一字段在同一用途绑定一种可用掩码。遇到多个不可比较的掩码时先阻止冲突配置，运行时无法确认则隐藏，不能将多个掩码同时返回供拼接。内置可配置手机号、邮箱、身份证、银行卡、姓名和固定掩码。模块可登记具名扩展，禁止执行管理员填写的脚本。未知规则拒绝相应执行。

## 一次列表请求

张三可读两家工厂的部分订单。只有一厂主管角色允许读成本。以下为输出示意，所用号码为示例。

```json
{
  "total": 2,
  "items": [
    {"id":"A","costAmount":3000,"customerPhone":"138****5678","allowedActions":["Read","Edit"]},
    {"id":"B","customerPhone":"139****6789","allowedActions":["Read"]}
  ]
}
```

第二行完全移除 `costAmount`。只有可见但确实为空的字段可以返回 null。OpenAPI 将受控输出定义为可选，脱敏后的格式必须匹配字段契约，禁止以字符串掩码替换数值类型。列表用途可通过清单的 `previewOperations` 声明行操作提示。IAM 在同次决策的 `previews` 中返回对应的只读判断计划。服务端只把命中后的操作名及必要的展示能力返回给前端，不下发条件树和内部参数。前端可按需取得批量行操作和字段能力描述，按行显示列、详情、编辑按钮和表单控件。实际提交仍由服务端重新鉴权。

## 输入与输出管道

1. 请求绑定阶段记录字段存在性，检查筛选、排序、聚合与显式写入字段。受限字段默认禁止原值查询。确需开放须有独立用途和可证明的范围。按行有差异时，不能先对未获授权的全集筛选、排序或统计再隐藏列。无法安全下推时拒绝该查询。
2. 读取仅投影需要的列。业务计算所需原值可在明确内部用途下读取，不能顺带披露。在输出边界按字段标识处理嵌套对象、集合、别名、计算投影与返回的实体。未知受控映射拒绝返回。
3. 更新显式提交受限字段，整次请求返回 403，即使该值恰好等于原值。禁止把脱敏值回填为真实值。缺失和 null 必须可区分。旧的全量提交表单随接口契约一起迁移，不能依赖绑定器用默认值覆盖隐藏字段。
4. 导出须有独立操作范围和字段导出权，并遵守读取及脱敏上限。[异步结果](task-identity.md#异步导出)绑定发起人、来源和生成范围。重新下载需按当前许可覆盖整个已生成内容，范围收窄时拒绝或按新授权重新生成。
5. 派生字段声明来源。利润和销售额可反推出成本，默认继承输入中更严格的保护。单独披露的指标必须经评审重新定义输出用途。报表、事件、日志、缓存和 AI 答案均须按输出目的保护，不能自动推断任意业务公式是否安全。

## 真实接入约束

[IAM 用户更新输入](../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Users/Inputs/UpdateUserInput.cs) 同时接收登录名、姓名、邮箱和手机号。[用户资料试点](#用户资料试点)按实际提交的字段检查写入权限，未提交项保留原值。[File 存储契约](../../file/upload/openapi.yaml) 中的只写凭据继续成对处理，普通字段配置不能令其回显。

## 角色字段读取配置

在[角色用途范围](data-permission.md#角色范围设置)下选择受控或敏感字段的读取级别。角色功能 GET 的 `readOptions` 为每个可配置字段提供可选值，`reads` 返回已选值。键为原用途键追加斜线及 URI 编码的字段标识，例如 `Browse/IAM.Product.Cards/Product/Read/List/customerPhone`。同一路径 PUT 将 `reads` 与 `features`、`scopes`、`revision` 一起提交。以清单和角色版本校验整份配置。省略 `reads` 等同移除全部显式读取许可，取消功能或范围时须同时移除相应字段设置。

- `hidden` 为缺省值。只有用途与字段均允许时才可选 `masked` 或 `plain`。管理员只能选择级别，无法指定掩码代码。普通字段继承用途上限，系统保护字段不在选项中。
- 只在字符串字段声明掩码。Phone 保留 11 位号码的前 3 后 4 位。Email 保留首个英文字母或数字及域名。IdCard 保留 18 位证件号前 3 后 4 位。BankCard 保留 12 至 19 位数字的末 4 位。Name 保留首个字符，其余替换为星号。Fixed 和格式不符或过短的输入统一返回 `****`。可见空值保持 null，数值字段不能使用字符串掩码。
- [隔离商品接口](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/IProductAppService.cs)的 `GET /api/iam/products/cards`、`GET /api/iam/products/cards/{name}` 分别使用列表和详情用途。行提示仅包含同一快照下允许的操作标识。详情和编辑加载均发出独立请求。商品接口只装配在隔离测试宿主。

## 查询与派生字段

「角色管理 → 业务功能 → 原值查询」按用途分别选择筛选、排序和分组统计。隔离商品的列表用途为 `Browse/IAM.Product.Cards/Product/Read/List`。给主管选择「授权组织」、成本明文并勾选成本筛选后，可按最低成本过滤。还需单独勾选排序、分组统计才能使用相应查询。第二份授权可以补足同一记录的能力。若主管兼任二厂员工，且员工角色未授予成本查询，则跨厂列表仍显示一厂成本，但关闭全表成本查询。

- 清单发布方在 `Read` 用途的 `ResourceUse` 上分别声明 `FilterFields`、`SortFields` 和 `AggregateFields`。三组字段均须包含在 `ReadFields` 中，分别对应 `fieldCeiling.permissions` 的 `filter`、`sort` 和 `aggregate`。分组与统计使用同一能力。服务端按声明和生效清单取交集。
- 角色功能 GET 的 `queryOptions` 为可配置的受控或敏感字段选项，`queries` 为已选值。键为角色用途键追加字段标识与能力，例如 `Browse/IAM.Product.Cards/Product/Read/List/costAmount/filter`。PUT 随版本、功能、用途和读取级别提交 `queries`，省略即清空。拒绝重复、越界和无范围的选项。普通字段继承已声明的用途许可，系统保护字段不开放。
- [隔离商品列表](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/IProductAppService.cs)在同一可重复读事务内，先按当前用途过滤行，再仅用决定授权的归属、项目和安全级别核对各行能力。逐行合并后，只有所有可见记录都允许明文读取与相应查询时，才会在 `costQueries` 提示该能力。空范围不提供查询能力。不能只检查当前页或符合用户筛选条件的行。
- `GET /api/iam/products/cards?minCost=1000&sort=costAmount&aggregate=costAmount&group=costAmount` 依次表示最低成本、成本升序、成本合计和按成本分组计数。四个参数可分开使用。响应中的 `costTotal`、`costGroupCount` 仅在请求相应统计时返回，取筛选后、分页前的结果，空成本单列一组。未知列、重复参数和能力不足返回 403。前端据本次能力显示查询项，拒绝后清除已提交的条件和统计结果。重读列表以重新取得能力。

[投影入口](../../../aspnet-core/framework/src/Nexus.Application/Authorization/RowAuthorization.cs)只接收按逻辑字段标识组织的标量。模块在 `derived` 中声明计算结果依赖的全部原始字段，例如 `["profit"] = ["sales", "cost"]`。结果本身也须符合用途读取限制。任一来源非明文、未知、仍为派生列或依赖为空时省略计算结果。按计算结果查询时，向 `CanQuery` 传入同一份 `derived`，结果和每个来源都必须具备对应查询能力。模块负责完整登记来源，框架不推断公式。导出另受[导出许可](#独立导出)限制。

别名与嵌套对象用 `aliases` 从已保护的结果生成。传入时只保留显式列出的输出路径，例如 `["price"] = "cost"` 和 `["details.amount"] = "cost"` 同时引用成本。隐藏时两处都没有该值。缺少输入映射、路径冲突或试图将对象、集合直接放入标量字段时拒绝输出。集合逐行投影。两份映射均由业务模块提供，客户端不能指定。

## 独立导出

在「角色管理 → 业务功能」分别选择查看和导出。以隔离商品为例，查看使用 `Browse`，导出使用 `Export`。给一厂主管和二厂员工都授予列表的「授权组织」范围，只给主管授予导出及其「授权组织」范围。此时列表可见两厂，文件只含一厂记录。

1. 在 `Export/IAM.Product.Export/Product/Export/Download` 下按字段选择读取级别。再在「允许导出」中勾选相应的受控或敏感字段。例如 `customerPhone` 选择脱敏并勾选导出，`costAmount` 只选明文而不勾选导出，文件可以包含脱敏电话，不能包含成本。普通商品名称继承用途许可。
2. 角色功能 GET 的 `exportOptions` 和 `exports` 分别返回允许选择和已选的字段键。PUT 时同步提交 `exports`，省略等同清除显式导出许可。键由用途键和 URI 编码的字段标识组成。重复、跨用途、未选范围及超出清单上限的配置不能保存。管理员不能为自己直接或间接持有的角色增加导出许可。
3. [商品接口](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/IProductAppService.cs)只在隔离宿主发布。`GET /api/iam/products/export?options=true` 返回本次至少一行可导出的字段 `fields`，`items` 为空，`total` 为 0。实际请求 `GET /api/iam/products/export?field=name&field=customerPhone` 独立鉴权，返回所选 `fields`、实际行数 `total` 与 `items`，未传列时只选名称。无导出功能、重复列、未知列或没有任何行准许的列返回 403。逐行省略隐藏字段，保留可见空值，未命中任何所选列的行不写入文件。测试页将响应保存为 `products.json`。

模块在 `ResourceUse` 的 `Export` 用途中同时声明读取列和 `ExportFields`，后者须是前者的子集。发布清单的 `fieldCeiling` 还须允许 `export`。以实际项目关系、组织和强制条件过滤后，`RowAuthorization.Project` 对导出用途分别合并命中当前记录的读取和导出许可。导出派生列时，受信任的投影用 `derived` 声明全部原始来源，任一来源不能明文导出、依赖为空或仍含派生列时省略该结果。来源映射由模块负责，不能通过前端传入。

## 用户资料试点

只在隔离环境使用[试点清单](user-profiles.json)。在空目录中通过受限发布者向 `PUT /authorization/v1/applications/IAM/modules/UserProfiles/manifest` 发布完整示例。已有应用目录先按[清单升级说明](registration.md)核对版本及冲突。离线比对清单使用独立编码，避免提前启用。试点前，原列表和更新仍按内置权限执行，新增详情关闭。一旦登记任一试点 API 编码，另外两个缺失时拒绝，退役和撤销授权不恢复旧路径。

管理员在「角色管理 → 业务功能」选择 IAM。系统管理员角色不可编辑，另设办理角色，保留 IAM.Access、IAM.Users 和管理委派约束。对目标用户按主组织与用户 ID 判断用途范围，先过滤再统计分页。没有有效主组织的记录不可编辑。试点仅控制用户资料，创建、状态、密码和角色分配仍有各自原操作约束。

| 操作 | 功能和范围 | 结果 |
| --- | --- | --- |
| GET /api/iam/users | User.View 的 User/Read/List | 姓名继承普通字段上限，用户名、联系人和管理状态逐行鉴权 |
| GET /api/iam/users/{id} | User.View 的 User/Read/Detail | 重新鉴权，独立配置详情读取。不可见为 404 |
| PUT /api/iam/users/{id} | User.Edit 的 User/Read/Visibility 和 User/Edit/Save | 分别指定可见与可编辑范围。姓名继承编辑范围，不能改登录名。邮箱和手机号需单独授予写入 |

列表和详情独立授权。用户名为受控字段，启用、锁定、创建时间、修改时间、最后登录时间和角色集合为敏感字段。未选明文时省略相应管理字段。委派管理员不返回角色集合。按用户名搜索时，先按行约束和该用途的明文及筛选能力收窄查询，再计算结果和总数。只授予读取不允许搜索，需在角色的原值查询勾选 `User.View/IAM.User.List/User/Read/List/userName/filter`。已有试点应重新核对清单与角色字段许可。

角色功能 GET 的 `writeOptions` 和 `writes` 分别列出可选与已选的受控、敏感编辑字段。PUT 与 `reads` 一起提交 `writes` 数组，省略即移除显式编辑许可。键与读取一样按用途追加字段名，例如 `User.Edit/IAM.User.Update/User/Edit/Save/phoneNumber`。字段须在用途的发布上限内且已给该角色选择范围。姓名可编辑、电话仅脱敏的客服在列表和详情对 phoneNumber 选择「脱敏」，不勾选该字段写入。

试点响应逐行返回 `allowedActions`、`writableFields` 与 `maskedFields`。隐藏的联系方式省略，可见空值为 null。表单不以掩码填充写入输入。原有全量编辑客户端应改为按需提交，例如 `{"name":"李四"}`。越权提交原值、空值或同时修改其他字段都返回 403，整次不落库。安全审计可查 UserFieldWriteDenied，记录目标 ID，不记录提交的号码。
