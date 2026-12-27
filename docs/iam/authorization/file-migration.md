# File 存量入口切换与相容回退

[工单 43](changes/0143-file-migration.md) 仅在 Testing 隔离环境演练。沿用 [File 资源规则暂缓决定](../../file/authorization/changes/0002-defer.md)。[工单 44](changes/0144-retire-legacy.md) 将接管批次保存在 IAM 清单中。未迁移部署保留原有行为，已接管后删除授权配置会关闭受影响的入口。

## 发布前核对

1. 复制脱敏的 IAM、File 隔离基线，保留审计、已有授权和旧入口版本。准备独立磁盘目录和 Redis。使用 [File 批量任务](task-identity.md#file-批量任务)的站点登录、网关、服务与执行器凭据，先处理没有发起证明的旧任务和旧上传合并任务。
2. 使用[比对报告](grant-comparison.md#逐项核对切换条件)，按外部评审清单核对主体、有效角色、所属应用、模块和修订。保持 `File.Access`，只将原工作台映射到工作台功能。未知差异和扩大一律停止。对业务操作核对单独的范围评审。上传只接纳无目录、无标签的新文件和本人上传会话。读取要有明确的不可变文件 ID。无法核对的入口保持关闭。
3. 分别核对目录版本与已部署的目标路由。模块修订号供离线比对，运行时使用整个应用的路由目录版本。部署网关与 File API 时同时固定 `File__Authorization__Revision`。按任务约定同步 Worker 的版本。禁止在请求中传入评审结论、目标版本或放行结果。

## 分批启动

以下步骤只适用于使用共享磁盘的 Testing 隔离副本。在前述比对、资源范围和管理员核对全部通过后执行。保留每个批次的审批依据和发布版本。

1. 停止转发，暂停直接调用与 Worker，确认无遗留的不带发起证明的待执行任务。备份 File 数据库和存储。确认 API、Worker 的 `File__DiskRoot` 是同一个已挂载的绝对路径，目录由部署方控制。执行 `mkdir "${File__DiskRoot:?}/.nexus-file-cutover"` 一次。这个目录随原有存储保留，供没有站点会话的直接调用和 Worker 识别退役状态。禁止删除、切换或丢弃磁盘根目录。已配置的根目录消失或标记不可读取时，按存储不可用拒绝执行，不能视为尚未退役。仅在启动时确认未退役、当前站点会话也确认未接管且主体一致时，原宿主可在磁盘暂时离线期间从数据库读取缩略图任务状态。直调和 Worker 无此例外。仅使用 S3 的部署没有这个前提，暂不接管。
2. 使用仅能向应用 File、模块 FileCutover 发布的[发布者](registration.md)，向 `PUT /authorization/v1/applications/File/modules/FileCutover/manifest` 发布以下空清单。它不定义功能或新许可。示例中现有业务清单的目录版本为 r1，工作台接管后为 r2。按实际目录替换基线。
3. 移除已停用的 `File__Authorization__Migration`，携带该设置的网关和 File API 拒绝启动。把返回的新目录版本固定到三端 `File__Authorization__Revision`，核对执行器后重启。先验证受保护的目标，再恢复相容的网关。升级工单 43 的隔离副本时，须在停止转发期间完成整个步骤，禁止只移除旧设置。

```json
{
  "schemaVersion": "1.0",
  "moduleVersion": "1.0.0",
  "baseRevision": "r1",
  "resources": [],
  "features": [],
  "apis": []
}
```

IAM 根据当前 FileCutover 发布记录从站点会话中移除旧工作台授权，返回 `File.Cutover.<批次>.<目录版本>`。缺少标记时，网关在转发前拒绝文件问答列表、版本详情、助手启动、指定版及整件许可、委派许可、来源、余权和资格核验。标记只约束执行，不能授予工作台或业务权限。网关和 File API 每次重新读取受信会话，旧票据同样适用。版本缺失、未知批次或目标未就绪时拒绝。工作台展示资格取自当次决策。批次升级继续向同一模块发布，使用当前目录为基线。

| 批次 | 功能要求 |
| --- | --- |
| Workbench · `1.0.0` 或相容回退 `1.0.1` | `GET /bff/user/workbench` 固定检查 `File.Workbench`，`/bff/user` 同步反映该结果。保留工单 41 已接管的批量提交。其他登录业务请求关闭。 |
| Transfer · `2.0.0` | 继续校验工作台和批量提交。再按下表逐项接入已登记的传输、浏览、下载与批量任务状态。未接入的业务请求保持关闭。 |

每个 HTTP 操作用下表的稳定操作作为 code 和 operation，声明 mode 为 feature、subjects 仅 user、uses 为空。通过 linkedFeatures 声明分别批准的功能。每个请求仍须有效的 File 站点会话。服务按实际控制器、方法和版本路由独立复核，伪造转发头或只携带旧准入不能取得权限。

| 操作 | 约束 |
| --- | --- |
| File.Upload.Upload、Create、Correct、Find、Get、UploadPart、Cancel、Complete | 后七项同样带 File.Upload. 前缀。每次重新鉴权，按现有归属查会话，禁止追加版本和目录或标签目标。隔离演练使用同步完成。 |
| File.File.List、File.File.Get | 必须提供获准的 ID 范围，列表计数、分页和详情均受限。目录与标签筛选未接入。 |
| File.Version.Download、File.Version.DownloadVersion | 区分最新和指定版本，先检查文件 ID 再读取版本或打开流。 |
| File.FileTask.Get | 查询批量任务状态时复核当前功能。只返回当前发起人具备发起证明的批量任务，其他任务与缺失结果一致。 |
| Batch.Delete、Batch.Move 等已评审的操作 | 仍按选择器区分动作，执行器按任务 ID 和发起证明重新检查。仅凭提交资格不能取得文件范围。 |

File API 只接受一个 [IFileReadGrants](../../../aspnet-core/modules/file/src/Nexus.File.Application.Contracts/Permissions/IFileReadGrants.cs) 实现。它按真实用户和本次操作提供明确的文件集合。空集合代表无可见数据，缺少实现、多个实现或返回 null 都会拒绝。仅在[隔离测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMigrationTests.cs)注入有限许可。目录或标签继承、跨目录写入与其他管理路径仍待评审。上传联调沿用[宿主说明](../../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md#磁盘普通上传联调)，匿名不适用于浏览、下载和删除。内部预览源继续单独校验票据。

## 撤权与回退

停止受影响入口转发，保留最新授权、审计、任务和发起证明。对回退版本重新发布和比对，不回滚数据。原许可仍在而当前用户已撤权时，不得恢复原许可。Transfer 可向同一模块发布 `1.0.1` 并同步三端目录版本，退到保留当前工作台决策和批量授权的 Workbench。传输和读取入口关闭。始终保留共享根目录下的退役标记。目录不一致时停止访问，修复版本并核对当前权限后再恢复。不得切回只检查旧准入的二进制或使用旧报告证明当前授权。

在 aspnet-core 执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~FileMigrationTests|FullyQualifiedName~GrantComparisonTests|FullyQualifiedName~FileBatchAuthorizationTests'`，另用 File 集成工程的 DiskUploadTests 复核匿名边界。使用本机 Docker 临时实例，不需要生产连接串。
