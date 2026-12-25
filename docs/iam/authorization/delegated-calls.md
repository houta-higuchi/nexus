# 代表用户读取单条记录

[调用身份](integration.md) · [机器身份](machine-identities.md) · [决策协议](openapi.yaml) · [工单 33](changes/0133-delegated-calls.md)

质量服务可以代表用户读取指定报告的附件。示例使用隔离 IAM 站点中的 Quality 模块作为源系统，受控附件服务作为目标。源与目标均为内部入口，无公网路由。该例不启用 File 多目录授权，也不向用户授予 `File.Access`。

## 登记与授权

在两个应用中分别发布内部操作，设置 `entryKind=internal`、`routes=[]`。完整清单及管理接口调用见[隔离用例](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Machines/DelegatedCallTests.cs)。

| 位置 | 必需授权 |
| --- | --- |
| 源系统 | 用户通过源应用认证并获准进入，拥有源操作要求的功能。源操作使用 feature 模式，仅用于检查发起资格，uses 为空 |
| 调用方 | 在源应用登记 service 身份，绑定专用 OAuth 客户端和明确允许 service 的目标角色。机器须具有目标准入、目标功能及该用途的 all 范围，客户端凭据授权申请目标应用令牌 |
| 目标服务 | 操作声明 delegated 模式，subjects 仅有 user 和 service。linkedFeatures 为单个功能，单一 Read 用途以此功能为唯一贡献者。用户另需有目标功能和该用途的 self 或 all 范围 |
| 目标资源 | controlled 资源有 id、owner 两个标识，fieldCeiling 只允许单个普通字段明文读取。实际记录 ID 必须等于委派 ID，self 另要求真实归属用户与原用户一致 |

此适配器只处理全局分配下的上述范围。组织限定、其他强制规则、复杂目标功能组合、继承、写入和多字段等未适配场景不能借用此入口。生产服务须保留租户、归档等本地强制隔离，并在查询和输出中落实已核准的记录与字段。

## 服务端配置

IAM API 宿主沿用[机器执行器凭据](machine-identities.md#配置网关和目标)和[密钥环部署要求](task-identity.md#密钥与实例)。配置两个独立的 `Authorization__MachineExecutors__<标识>__`，分别供源端和目标端使用。二者设置 `Stage=service`、`Application=File`、`Delegation=reports`，各自配置独立的 Sha256。不要混用任务、网关或独立调用的凭据。

在 `Authorization__Delegations__reports__` 下登记以下设置。标识及语义必须来自受信配置，不能由请求调用方选取。

| 键 | 示例 |
| --- | --- |
| Source、Target | quality、attachments，分别对应两个执行器标识 |
| ClientId | quality-service |
| SourceApplication、SourceRevision | IAM、r1 |
| SourceApi、SourceOperation | Quality.Download、Quality.Read |
| Api、Operation | Attachment.Download、Attachment.Read |
| Resource、Purpose | Attachment、Report |

## 各跳执行

源端和目标端分别用各自的执行器凭据构建 [DelegatedRead](../../../aspnet-core/framework/src/Nexus.Application/Authorization/DelegatedRead.cs)。使用受信 HTTPS 专用 HttpClient，关闭重定向、Cookie 和敏感头日志，设置超时。示例中的版本 r1 是目标当前相容的目录版本。

```csharp
var read = new DelegatedRead(iam, credential, "File", "Attachment.Download",
    "Attachment.Read", "r1", "Attachment", "Report", "content");
```

1. 源端从已验证会话取得用户令牌，从业务报告解析实际附件 ID，调用 `read.IssueAsync(id, userToken, machineToken, ct)`。IAM 验证两个凭据和当前权限后签发有效期一分钟的受保护上游证明。
2. 源端通过受信内部通道携带目标机器 Bearer 和上游证明请求目标。原用户令牌仅随源端决策发给 IAM。不要把任何凭据、证明或决策写入业务日志、URL、消息队列或前端。外部请求自报的证明头和用户标识不得用于建立调用链。
3. 目标从实际请求绑定记录 ID，调用 `read.AuthorizeAsync(id, proof, machineToken, ct)`。IAM 核验上游证明并重新验证原会话、客户端、服务身份和两端当前权限。目标须调用 `grant.Allows(row.Id, row.Owner)`，仅输出命中的已登记字段。没有匹配记录时按不可见处理。
4. 每次独立调用都要重新鉴权。任何非成功响应、证明不符、目录不兼容或计划不完整均停止执行。不得重试为机器独立调用，不得复用之前的授权结果。

两跳调用 `POST /authorization/v1/decisions`，固定 `mode=delegated`、`stage=service`、`capabilities=["comparison"]`。Authorization Bearer 为当前执行器，X-Nexus-Subject-Proof 为机器令牌，X-Nexus-Record-Id 为记录 ID，X-Nexus-Upstream-Proof 分别承载用户令牌与受保护证明。只在源端成功时响应 X-Nexus-Delegation-Proof。应用与用途的限制来自受信配置、清单及唯一的资源计划。

## 决策审计

持有 IAM 审计访问权的管理员可通过 `GET /api/iam/audit` 查看已验证主体的委派决策。DelegatedCallAllowed 和 DelegatedCallDenied 与管理员授权委派事件分开记录。actor 为原用户，target 为目标 API。after 的 JSON 记录 machine、clientId、executor、两端应用和操作、目录版本、决策标识、结果及成功时的快照指纹。source 是源应用，application 是目标应用。chainId 取自源决策标识，随受保护证明传往目标。每次目标复核都有新 decisionId。审计查询标识不能用于认证，不记录凭据、附件内容或实际记录 ID。

缺少有效身份或上游证明时在进入资源判定前拒绝，不根据外部声明构造用户或调用链。授权通过表示取得执行计划，具体记录仍须由目标匹配。

## 检索委派链

打开 [IAM Admin 安全审计](../../../apps/iam-admin/README.MD#安全审计)。每次读取要求当前会话、IAM.Access 和 IAM.Audit，管理操作接管后还要通过 IAM.Audit.List。页面和管理接口使用同一入口 `GET /api/iam/audit`，以下条件互斥，页码 page 从 1 开始，每页最多 20 行。

| 查询按钮 | 参数 | 返回顺序 |
| --- | --- | --- |
| 查询或回车 | requestId 为关联请求 ID，留空列出全部可见事件 | 从新到旧 |
| 按决策标识查委派链 | decisionId 为任一跳的 32 位十六进制决策标识，也可用源端 chainId | 从早到晚 |
| 按关联请求查委派链 | chainRequestId 为任一跳在 IAM 审计中记录的关联请求 ID | 从早到晚 |

链查询只返回匹配链内仍在保留期的委派事件。每次目标复核单独一行。按 chainId 归组，decisionId 与 chainId 相等的是源端，其他为目标复核。关联请求 ID 仅用于定位事件，不能把另一请求并入已验证的上游证明。撤权不覆盖过去的允许结果。

持有管理委派的审计员必须在有效期内，人员范围包含原始用户，应用范围同时包含源和目标。范围不足时，普通列表、单请求和委派链查询均不返回相应的委派事件。范围内可核对两端操作、版本、判定及原因，隐藏机器标识、客户端、执行器、源接口、资源用途和执行快照。未设置管理委派的审计员可见上述委派详情。两种权限都不返回该类事件的 IP 和浏览器信息。

新事件的 after 包含 authorizationVersion。它是本次已核对的目录、全局授权与角色版本、机器和强制策略版本的摘要，拒绝时也记录。提前拒绝只计入已核对部分。历史事件未记录该值时不追补。snapshot 仅在成功时表示单次计划指纹。result 为 Allowed 或拒绝原因，例如 SourceFeature 表示缺少源功能，ServiceGrant 表示服务授权不足，UserScope 表示用户没有可用的目标范围。版本、标识和摘要均无鉴权效力。
