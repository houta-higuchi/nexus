# 存量授权比对

[存量授权迁移](tasks.md#存量授权迁移)的第一步是在隔离环境复核原有权限。使用包含角色成员、旧权限和应用状态的隔离副本，保留切换前的业务数据、版本和审计。比对只评估指定用户当前拥有的资格。请求仍由原入口执行，报告不参与裁决。

## 核对原有入口

代码基线为 `5448426`。IAM、File 分别检查用户是否启用、应用是否启用以及该应用的访问权。同一用户不同直接角色的权限可以共同满足门槛。组织授权不提升为旧版全局授权。

| 原有功能 | 原有操作 | 核对要点 |
| --- | --- | --- |
| IAM.Access | IAM 应用准入 | 没有准入时，单独的管理权限不生效 |
| IAM.Users | 列表、新增、修改、启停、解锁、重置密码、删除、强退 | 启停沿用同一带状态参数的操作 |
| IAM.Users 与 IAM.Roles | 分配用户角色 | 两项缺一不可，分别验证撤销任一角色后的结果 |
| IAM.Roles | 列表、权限选项、新增、修改、删除 | 不包含后续新增的角色详情和清单功能配置 |
| IAM.Applications | 列表、新增、修改 | 不包含新增的清单管理 |
| IAM.Clients | 列表、新增、修改、轮换密钥 | 保留敏感操作差异 |
| IAM.Sessions、IAM.Audit | 各自的查询 | 分别核对 |
| File.Access | File 应用准入、60 条带站点会话校验的业务路由 | 不按工作台功能推断业务数据范围 |
| File.Workbench | GET /bff/user/workbench | 仍要求 File.Access |

File 的版本下载有两个路由。内部预览源使用独立票据，匿名上传仅适用于明确启用的开发或测试联调，两者均不属于普通用户的角色权限。文件归属、标签及跨目录约束继续遵循[暂缓决定](../../file/authorization/changes/0002-defer.md)。新能力不得继承旧应用的全部数据。

## IAM 操作对照

迁移批次通过清单的稳定 `operation` 核对，`code` 为报告中的目标 API。新增操作使用独立标识。不能把新操作沿用旧编码就视为已确认兼容。网关与直调的路由、参数和数据用途还需由迁移批次分别验证。

| 功能 | 操作编码 |
| --- | --- |
| IAM.Users | `IAM.User.List`、`IAM.User.Create`、`IAM.User.Update`、`IAM.User.SetActive`、`IAM.User.Unlock`、`IAM.User.ResetPassword`、`IAM.User.Delete`、`IAM.User.ForceLogout` |
| IAM.Users 与 IAM.Roles | `IAM.User.AssignRoles` |
| IAM.Roles | `IAM.Role.List`、`IAM.Role.GetPermissions`、`IAM.Role.Create`、`IAM.Role.Update`、`IAM.Role.Delete` |
| IAM.Applications | `IAM.Application.List`、`IAM.Application.Create`、`IAM.Application.Update` |
| IAM.Clients | `IAM.Client.List`、`IAM.Client.Create`、`IAM.Client.Rotate`、`IAM.Client.Update` |
| IAM.Sessions、IAM.Audit | `IAM.Session.List`、`IAM.Audit.List` |

## 生成隔离报告

1. 使用脱敏的 IAM 隔离数据库，在该环境通过[发布协议](registration.md)登记候选模块，用[角色功能](api-permission.md#角色功能与共享详情)配置拟迁移角色。保留原有应用准入和功能。测试候选使用独立 API 编码，避免触发原入口的清单要求。
2. 通过 IAM 管理端核对成员 ID、候选所属应用、模块及当前模块快照修订号。每个模块分别回放，覆盖管理员、普通用户、跨角色用户、停用和已撤权用户。存量角色、准入或清单发生变化后重新生成报告。
3. 迁移负责人从 `aspnet-core/` 运行离线命令。只给进程提供指向隔离副本的 `ConnectionStrings__Default`，建议使用只读账号。限制输出目录访问，输出文件名不得重复。用实际用户 UUID 替换下方变量。最后两个参数为模块快照修订号和新建报告文件名。

```sh
DOTNET_ENVIRONMENT=Testing dotnet run --project services/src/Nexus.DbMigrator -- \
  compare-grants "$USER_ID" IAM Trial 1 iam-trial.json
DOTNET_ENVIRONMENT=Testing dotnet run --project services/src/Nexus.DbMigrator -- \
  compare-grants "$USER_ID" File Trial 1 file-trial.json
```

## File 操作对照

[对照表](../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Authorization/Policies/LegacyOperations.cs)使用 `File.<控制器名>.<操作名>`。控制器去掉 `Controller`，操作去掉 `Async`，列表的 `GetList` 写成 `List`。例如浏览文件为 `File.File.List`，普通上传为 `File.Upload.Upload`。下载最新版本和指定版本分别为 `File.Version.Download` 和 `File.Version.DownloadVersion`。工作台单独使用 `File.Workbench`。

| 业务入口 | 原有路由数 |
| --- | ---: |
| 归档规则 ArchiveRule | 5 |
| 虚拟目录 Directory | 5 |
| 文件 File | 12 |
| 预览和缩略图 Preview | 2 |
| 回收站 Recycle | 4 |
| 版本 Version | 3 |
| 存储 Storage | 7 |
| 标签 Tag | 9 |
| 任务 FileTask | 5 |
| 上传 Upload | 8 |

## 读取报告

报告按 `userId`、`application`、`module`、`moduleVersion`、`revision` 定位一次回放，`roles` 保存直接角色 ID。每行通过 `required` 追溯原功能，`operation` 和 `api` 指向目标操作与 API。对比使用应用准入和直接角色的清单功能。旧版应用准入默认保留，已有准入本身不产生新增功能。

| difference | 含义和处理 |
| --- | --- |
| Equivalent | 本次主体的操作资格一致。两边都拒绝也属此类。 |
| Expanded | 原本无资格，候选可进入操作。包括新增能力已意外授予，或旧授权已撤销而候选仍有效。停止切换。 |
| Restricted | 旧版允许、候选拒绝，且没有对应的治理确认。逐条调查。 |
| ConfirmedRestriction | 已核对同一主体、应用、模块、修订号及操作的治理收紧，review 字段给出记录编号。 |
| Unavailable | 请求的候选快照缺失或已被覆盖。保留原资格，候选结果为空。核对版本后重新回放。 |
| Unmapped | 当前模块未声明该操作。核对其他批次，不能用缺失项证明兼容。 |
| UnresolvedScope | 操作资格满足，但缺少可证实的数据归属或资源上下文。继续关闭相关入口。 |

对于有资源用途的操作及 File 业务路由，角色资格无法证明行范围等效。`scopePending` 为 true 时 `candidate` 保持 null。原来无资格但候选取得操作资格时，优先标记 Expanded，并保留范围未决标识。不得把未决结果映射为全部数据。本次报告不执行实际读写，不判断具体会话、目标管理员保护或字段范围，也不能作为自动切换凭据。

## 记录治理收紧

已确认的自我提权限制、敏感字段或管理员治理收紧，可以在输出文件名后追加一个受控的本地 JSON 文件路径。每份文件对应一条已确认的操作差异。例如下列记录只用于指定用户在 IAM 的 Trial 模块修订号 1 上创建角色的收紧。

```json
{
  "userId": "00000000-0000-0000-0000-000000000001",
  "application": "IAM",
  "module": "Trial",
  "revision": 1,
  "operation": "IAM.Role.Create",
  "reference": "GOV-39"
}
```

该文件由获授权的迁移负责人根据评审结论提供，`reference` 指向可追溯的确认记录。工具只核对绑定条件，不验证外部审批系统。只有原允许、候选明确拒绝且记录编号非空时才会显示确认结果。过期记录不能确认新修订，记录也不能覆盖扩大、未决或缺失。数据库读取失败、报告未完整写出或版本无法确认时停止该批次。报告文件与依据一并受控保留。

## 逐项核对切换条件

在隔离副本使用 [GrantReport.CanSwitch](../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Authorization/Results/GrantReport.cs) 检查一个主体的一项旧操作。调用方必须按外部评审清单传入主体、应用、模块、模块修订号、操作和目标 API。逐一回放全部受影响主体及操作，缺少报告、对象不齐或任一检查失败都应暂停该批。清单修订、成员或授权发生变化时重新生成并核对，回退同样处理。

应用准入必须等效。操作允许等效或有依据的治理收紧。对 UnresolvedScope，先由已接入的业务适配器单独验证范围，再提供绑定同一主体、应用、模块、修订号、操作的范围评审记录 `GrantReview`。这份记录必须指向独立的范围验证依据。它不会重写原始报告，也无法覆盖扩大、未知操作、版本不可用或未解释的拒绝。新增操作须另行评审。离线核对不签发运行时许可，也不代替线上每次执行的授权。

File 在[隔离迁移演练](file-migration.md)中分别核对工作台、上传、文件读取和批量任务。
