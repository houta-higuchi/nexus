# 跨语言权限接入与一致性样例

[OpenAPI 3.0.3 评审稿](openapi.yaml) · [清单样例](registration.md) · [执行规则](policy-engine.md)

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

例如，质量服务[代表用户读取报告附件](delegated-calls.md)。源应用必须有报告读取权，质量服务有向 File 委派的资格，File 接口明确接受该能力，目标资源仍须可读。用户不因下载附件获得 `File.Access` 或文件管理后台入口。普通进入 File 仍需准入。智能索引服务独立执行时仅能读取自身授权范围，用户检索时再次按用户权限限定候选。正式设备上报由工厂网关认证并绑定工厂，可信来源可用于审计，设备自填编号不授予身份。工厂现场应急与重放沿用[独立议题](../../file/upload/design.md)。

## 隔离检索示例

[检索契约测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/RetrievalScopeTests.cs)将商品说明作为合成文档。只在 .NET 测试宿主中启用下列入口和观察结果。

- 索引服务持独立的 AuthServer 机器令牌，经 IAM 决策获准执行 `Index.Start`。索引只保留按相似度降序排列的合成标识 B、A、D。该操作没有资源计划，不读取业务库。服务令牌不能调用用户检索操作。
- 用户从 WebGateway 请求 `GET /api/iam/products/retrieval`。实际操作 `IAM.Product.Retrieve` 绑定 `Product/Read/Retrieval`。先由数据库按当前组织、项目关系和可选的 `ids` 限定行，再按本次字段许可生成片段。未获成本读取权时，派生说明也不带成本。
- 只从可见集合中选取相似度最高的两条。重排替身反转片段顺序，模型替身拼接实际输入，引用沿用相同来源。测试响应展示各阶段输入用于核对，生产接口不得照搬。
- 片段缓存按租户、用户、用途、文档和成本可见性隔离。每次命中前重新验证行与字段，复用时还需当前投影值一致。撤销项目成员关系后即使索引未更新也不能引用旧片段，无法确认成员关系时停止执行。

真实 Python 接入验收为 `BLOCKED`，当前工作树缺少 `fast-api/knowledgebase/` 工程。此示例未连接真实向量库或模型。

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

下列是跨语言一致性建议，供各适配器契约测试。OpenAPI 负责结构，以下约束还需语义校验。运行端只接受已协商版本。新增不兼容节点升级协议，未知规则不可忽略。

| 元素 | 语义 |
| --- | --- |
| all、none、and、or | 真、假、非空子项全真、非空子项任真。先验证整棵树再求值，不能短路跳过未知节点 |
| comparison | field 对应逻辑字段，binding 引用具名参数。eq、ne 和有序比较需恰好一个值，in 接受同类型集合，空集合恒假。isNull、isNotNull 无参数 |
| 类型 | ID 与字符串区分大小写、按原值精确比较，不自动裁剪、折叠或跨类型转换。无序类型只接受相等、集合与空值测试 |
| 数值与时间 | 线上的 values 使用字符串。integer 为十进制整数，decimal 为十进制精确值，禁止浮点近似比较。boolean 仅 true 或 false。instant 使用带偏移的 RFC 3339 时刻并转 UTC，date 使用 YYYY-MM-DD。业务日期按明确业务时区计算 |
| 空值 | 除显式空值测试外，遇到 null 一律不匹配，包括 ne。字段不存在、参数缺失和类型不符属于无效规则，不能当成 null |
| 变量与关系 | IAM 按单次分配解析动态变量为 bindings。relation 按登记名称调用本地适配器，用已验证身份和当前资源判断。无法确认关系即停止执行。清单中的强制条件常量来自 mandatoryBindings |
| 字段 | masked 必须指定可执行的掩码。按用途取 fieldCeiling、系统约束和行分支许可的交集。普通字段在分支未单列时继承用途内的资源许可，受控或敏感字段缺省关闭。只允许清单规定的操作，实际输出按[字段规则](field-permission.md)合并 |

## 跨语言验收向量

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

Python 侧遵守[项目约定](../../../fast-api/AGENTS.md)，文件与 IAM 均通过公开契约访问。向量检索还须限制候选、重排、引用和缓存范围。本轮只给出协议与验收输入，其他语言 SDK 和真实服务互操作尚未实施。
