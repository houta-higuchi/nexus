# IAM 管理操作迁移演练

仅使用含角色、成员、清单、版本、历史和必要业务数据的隔离 IAM 副本。暂停其他配置写入，保留回退版本、操作者和审批依据。演练不改变 File 或生产环境。命令在 `aspnet-core/` 下执行，进程需设置 `DOTNET_ENVIRONMENT=Testing`，通过 `ConnectionStrings__Default` 指向隔离库。命令不会执行种子初始化。

## 迁移批次

| 模块 | 对应原操作 | 独立授权 |
| --- | --- | --- |
| IamManagement | [21 个管理操作](iam-management.json)，含用户新增、启停、解锁、重置密码、删除、强退、分配角色，角色、应用、客户端管理以及会话与审计查询 | 各操作分别配置清单功能。分配角色同时要求 IAM.Users 与 IAM.Roles，两项可来自不同角色。 |
| IamProfiles | [用户列表与更新](user-profiles.json) | 按目标主组织、用途及字段能力收窄。新详情另需 User.Detail 和 User.View，不随列表自动开放。 |

两个批次独立进行，沿用 IAM.Access 和原契约的必需管理权限。不能使用已有的试点清单同时占用同一 API、资源、功能或路由。使用发布前的隔离副本进行迁移。系统管理员角色仍受保护，不给该角色补授清单功能。管理员也需要通过独立的业务角色获得已核对的操作资格。

管理批次切换后，变更直接角色、撤销管理功能、删除角色、停用或删除账号以及调整管理 API 时，在同一管理员事务锁内复核实际资格。至少保留一个具备口令、可登录、直接持有系统管理员角色且永久全局角色合计覆盖管理操作的账号。仅保留内置角色无法满足该条件。交接时先补齐接任账号的直接授权。离线回退时由发布清单关闭的操作不计入必需能力，在线覆盖不能关闭其余必需操作。

## 生成候选和比对

示例从空清单目录开始。命令末尾的目录版本必须与 IAM 当前目录一致。若存在其他清单，按实际版本替换 `0` 或 `r1`。只允许专用离线流程创建这两个批次。

```sh
dotnet run --project services/src/Nexus.DbMigrator -- migrate-iam stage IamManagement 0
dotnet run --project services/src/Nexus.DbMigrator -- compare-grants "$USER_ID" IAM IamManagement 1 before.json
```

1. 候选版本为 `1.0.0`。在角色的「业务功能」中配置候选功能，原入口继续按现有契约判断。新增角色和操作均不自动授予。将候选功能分配给已有业务角色，或用独立角色保留已确认的管理资格。由另一名有资格的管理人员为受益人办理。
2. 按[比对说明](grant-comparison.md)回放全部用户，包括多个角色共同满足门槛、停用和已撤权的用户。保留每份报告里的角色 ID。对照原角色、功能、当前候选及实际权限结果。配置变化后重新比对。
3. 资料批次必须先补齐用户主组织。对每个获准访问的用户和操作，核对有效组织、来源、列表与更新范围、字段权限。按原报告的主体、应用、模块、模块修订号、操作和外部确认编号保存范围评审记录。组织或子树范围必须有对应的来源组织。全量范围需单独确认。未解释的收紧须调查，已确认的收紧可按同一格式登记。命令读取由迁移负责人维护的 JSON 数组，例如以下仅一条记录。

```json
[
  {
    "userId": "00000000-0000-0000-0000-000000000001",
    "application": "IAM",
    "module": "IamProfiles",
    "revision": 3,
    "operation": "IAM.User.List",
    "reference": "ROW-40"
  }
]
```

`revision` 是候选模块当前快照的数字修订号。它和命令中的全应用目录版本可能不同。确认编号应指向受控记录，命令不能核对外部审批系统。确认记录不能覆盖新增放行、管理员锁死、缺失的组织归属或配置缺失。

## 切换和验证

```sh
dotnet run --project services/src/Nexus.DbMigrator -- migrate-iam switch IamManagement r1
dotnet run --project services/src/Nexus.DbMigrator -- migrate-iam stage IamProfiles r2
dotnet run --project services/src/Nexus.DbMigrator -- migrate-iam switch IamProfiles r3 reviews.json
```

切换在管理员事务锁和应用目录锁内，按用户重新计算资格并检查[每项旧操作](grant-comparison.md#逐项核对切换条件)。存在未解释的扩大、未经确认的收紧、缺失范围，或找不到可用的直接永久平台管理员时停止切换。保留当前已生效版本及授权数据。资料范围核对包含当前角色、组织和岗位来源。

通过后发布 `2.0.0`。会话中的 `IAM.Management.Active` 和 `IAM.Profiles.Active` 标识对应批次已接管。IAM Admin 在获取会话后，按具体操作资格生成菜单和按钮，资料页面还使用逐行展示能力。变更后刷新页面读取最新结果。WebGateway 及 IAM 独立查验当次资格，直接调用应用服务也要满足相同契约。无权限、停用、版本不符或决策不可用时，不从旧权限获取额外许可。

检查列表、详情、越权写入、分配角色、最后管理员保护及[离线恢复](../../../aspnet-core/README.md#最后一名系统管理员的离线恢复)。按角色变更、清单历史及安全审计中的 `IamMigration`、`RoleFeaturesChanged` 与 `OfflineAdminRecovery` 复核来源。恢复密码不会增加操作权限。

## 相容回退

```sh
dotnet run --project services/src/Nexus.DbMigrator -- migrate-iam rollback IamManagement r4 rollback-reviews.json
```

回退取初次保存的相容契约，按当前角色、撤权、范围和最新管理员覆盖重新比对。将审核过的收紧和范围确认绑定到回退前的当前模块修订号。发布新的修订 `1.0.1`，不恢复旧库、旧成员或旧角色快照。无法证明一致的操作保持关闭，其他已证明相容的操作继续使用当前授权。未知版本、过期目录或缺失基线时停止操作，不部署缺少授权检查的旧宿主。

演练仅支持每批一次候选、一次接管和一次相容回退。复演使用新的隔离副本。未执行生产切换。

## 退役检查

[工单 44](changes/0144-retire-legacy.md) 移除按权限名称直接请求管理授权的入口。网关、服务复核和应用服务直调均从当前操作契约获取资格，管理操作范围取自内置清单。接管后未找到本批操作即拒绝。会话和角色目录也从当前契约读取必需的权限组合。冻结的旧矩阵只供离线比对、切换和相容回退时核对，不作为在线授权来源。保留原始角色、清单发布记录、审计和管理员恢复命令。
