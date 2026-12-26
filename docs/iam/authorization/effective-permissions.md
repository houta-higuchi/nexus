# 有效权限解释

IAM Admin 在 `#/explanations` 提供查询。操作者需要同时具备 `IAM.Users`、`IAM.Roles` 和 `IAM.Audit`。[迁移接管](iam-migration.md)后还需同时通过 `IAM.User.List`、`IAM.Role.List` 和 `IAM.Audit.List`。输入用户名后点击“搜索用户”，选择匹配人员，也可直接输入用户 UUID。具有组织管理权限时可选择组织，也可以直接填写组织 UUID。选中组织只收窄目标用户的授权。有管理委派时必须选择获准组织。

管理端通过 WebGateway 调用 `POST /api/iam/explanations`。[协议入口](openapi.yaml)为 `POST /authorization/v1/explanations`。两个入口校验操作者的 IAM 会话与权限，使用同一个应用用例。只接受当前有效授权。工单 36 不接受候选修订或指定时间，未知请求字段返回 400。

## 按记录核对

用户资料试点启用后，可填入用户列表、详情或编辑操作。以查看某一用户资料为例，两个 UUID 分别代表要分析的主体和要访问的用户记录。

```json
{
  "subject": "fd0cee3b-86e8-4b0a-9e4e-a96ad8a67ff6",
  "application": "IAM",
  "api": "IAM.User.Get",
  "operation": "IAM.User.Get",
  "resource": "User",
  "record": "2700ef6f-08de-45b7-b4f6-c57e17a80e84"
}
```

保持主体、组织和记录不变，将 API 和操作一起切换为 `IAM.User.Update`。在授权版本一致、业务记录和关系未变时比较两次结果。读操作可能给出 `phoneNumber=masked`，编辑操作只列出 `name`。字段级别或可写字段均不包含实际值。记录不存在和无权查看统一返回 404。缺少管理资格或超出管理委派返回 403。

- `allow` 表示当前授权范围匹配。编辑还需实际请求的字段、并发及业务校验。解释不会签发令牌、执行计划或以目标用户身份执行业务。
- `deny` 表示准入、功能、强制条件、可见性或操作范围未满足。同一条件只在对应角色和授权组织内生效。
- `indeterminate` 表示未能确认。未登记、记录引用缺失或依赖不可用时，不得把结果当作许可。

`revision` 由本次查询的目录、主体授权来源、组织、角色和策略修订生成。只用于比较，未能建立版本时为 `unavailable`。它不替代业务数据版本或并发校验。每次查询从当前权威状态重新判断。审计入口 `GET /api/iam/audit` 需要 `IAM.Audit`，记录 `PermissionExplained`，不回显输入、原始条件和字段值。

## 适配范围

业务方在服务端登记 [IExplanationResource](../../../aspnet-core/framework/src/Nexus.Application.Contracts/Authorization/IExplanationResource.cs)，明确受支持的操作契约和查询记录所需的可见性契约。服务只使用已注册的操作和模块提供的最小行属性。客户端不得传入条件、业务关系结论或回调地址。IAM 对操作者单独检查主体、应用、组织、目标可见性，按获准角色和策略裁剪来源。解析器和目标主体均不能扩大管理权限。

当前生产适配为 IAM 的 `User`，支持 `IAM.User.List`、`IAM.User.Get` 和 `IAM.User.Update`。列表和详情解释需要已登记的资料行权限。商品适配仅注册在隔离测试宿主中。它在同一条记录查询中分别核对管理员和目标用户的项目成员资格。成员资格不可确认时统一返回无法确定，字段描述使用和实际投影相同的关系。

## 保存前模拟角色和共享策略

在 IAM Admin 的「角色管理 → 业务功能」编辑候选配置。具有上述解释资格的管理员点击「模拟影响」后可核对受影响的角色、当前生效的分配组织、成员 UUID 和来源。共享策略改写列出全部引用角色。没有查看权限的成员不会显示详情。委派管理员无权编辑任一引用角色时，服务拒绝整个请求。没有解释资格的角色管理员仍沿用原有按版本保存入口。

模拟的 `change.queries` 与角色功能保存采用[相同的查询许可键](field-permission.md#查询与派生字段)。记录解释中的 `queryFields` 仅列出本行可用能力，例如 `{"costAmount":["filter"]}`。读取级别不变时，单独调整查询能力也会标为字段变化。可见记录的查询能力不一致时，某行允许筛选仍不代表整个列表允许筛选。

记录样本可留空。需要对照记录时填写主体 UUID、API、资源与记录标识，多个标识用逗号分开。操作默认与 API 编码相同。管理委派要求填写授权组织。例如使用 `IAM.User.Get` 和资源 `User` 核对指定用户资料的字段变化。样本不代表未核对的其他记录、未来生效的授权或机器身份。

[公开模拟协议](openapi.yaml)为 `POST /authorization/v1/simulations`，管理端经 WebGateway 调用 `POST /api/iam/simulations`。两者接收相同输入，总请求不超过 64 KiB。

| 输入 | 含义 |
| --- | --- |
| `role`、`application` | 角色 UUID 和应用编码 |
| `change` | 与 `PUT /api/iam/roles/{id}/features/{application}` 相同的候选配置，包含编辑版本。只允许修改一份共享策略。 |
| `samples` | 最多 20 个解释请求，应用与候选一致。空数组仅分析角色与成员。 |

响应的 `records` 与样本一一对应。每条提供当前 `before` 和候选 `after` 的授权解释。变化分为新增 `added`、失去 `removed`、字段变化 `changed`、无变化 `unchanged`、无法确认 `indeterminate`。两次计算使用同一次受信记录解析的结果。未知操作或依赖故障不能推定为允许。受管理边界限制、未抽样的成员或机器角色会提示范围不完整。关联角色和成员按稳定顺序分批计算，响应各最多展示 1000 项。超出时返回 `incomplete=true`，并发基线仍覆盖全部角色版本和成员。模拟只记录 `PermissionSimulated` 审计，候选只参与本次计算，不进入生效配置、执行凭据或决策缓存。

点击「确认提交」后，管理端向 `POST /api/iam/simulations/commit` 发送原模拟输入 `simulation` 与预览返回的 `baseline` 摘要。若修改了配置或样本，页面先重新模拟。服务端在管理员与应用写锁内重新核对委派、提权限制、角色和策略版本、关联角色、当前分配及样本结果。摘要仅用于并发比较，不能代替授权。冲突返回 409，重新读取当前配置后再编辑、模拟和提交。成功返回 204，仍按原角色功能和策略变更记录审计。提交后新的请求重新鉴权。
