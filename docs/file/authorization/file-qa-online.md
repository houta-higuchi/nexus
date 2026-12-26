# 在线问答的版本许可与交付

[工单 04](../../../.scratch/ai-file-qa/issues/04-online-delegation.md)在隔离环境接入[在线委派](../../iam/authorization/file-qa-online.md)。申请委派时，IAM 校验双方当前权限。实际读取时，File 重建调用参数，请 IAM 复核并消费证明，再查租户内同一文件和版本的当前状态与许可。

## 配置与发布

依照[联合约定](../../ai/assistant/file-qa-review.md)配置 File:Authorization:Authority、Revision 和 FileQaSite。OnlineTarget 保存目标执行器凭据，OnlineClientId 与 OnlineRoleId 固定受信在线服务客户端及角色。生产及共享环境保持关闭。

全局授权管理员在 File:Authorization:ServiceGrantAdministrators 中逐项配置 RoleId、Scope=global、FileId、Principal=online、VersionScope=fixed、VersionId 与 Purposes 数组。整件需另配 VersionScope=wholeFile 并省略 VersionId。仅在获准范围内分开授予 qa、preview 或 download。独立授予来源查看、服务授予与撤销功能、行范围及字段。发布者必须核对已有角色和操作覆盖，新增操作默认关闭。

| 实际操作 | 业务入口 | 功能 |
| --- | --- | --- |
| POST /api/file/files/{fileId}/delegate-grants | File.VersionGrant.GrantService | GrantCaller |
| DELETE /api/file/files/{fileId}/delegate-grants/{grantId} | File.VersionGrant.RevokeService | RevokeCaller |
| GET /internal/file/files/{fileId}/qa/current | FileRead.Current | QaCurrent |
| POST /internal/file/files/{fileId}/versions/{versionId}/qa/check | FileRead.Check | QaCheck |
| GET /internal/file/files/{fileId}/versions/{versionId}/qa/metadata | FileRead.Metadata | QaMetadata |
| GET /internal/file/files/{fileId}/versions/{versionId}/qa/content | FileRead.Content | QaContent |

服务管理经用户站点和目标双重核验。读取使用独立 HTTPS 内网通道，不向站点代理开放。上述问答读取仅接受 File 受众机器令牌、X-Nexus-Upstream-Proof、X-Nexus-Call-Id。带 versionId 的三个 qa 读取必须显式给出 requireCurrent=true 或 false，分别表示要求当前版和固定版。无会话委派、实参被替换或证明已用时拒绝。按[契约](file-qa.draft.yaml)分别返回空响应、指定版元数据或无下载头的原始流。多份分配只在命中同一用途的许可后合并各自能读的字段。缺失用户或服务许可均不交付。依赖故障和未知约束拒绝，不回退到站点下载。


## 另询最新版本

仅在线绑定可另行启用 FileRead.Current。该 GET 不接收版本或查询参数。File 在目标复核前按实际文件解析当前指针，向 IAM 提交 resolvedVersionId 并核对响应。随后在同一个可重复读事务中重新解析当前指针，匹配本次决策并核对用户与服务的 qa 许可和全部元数据字段。指针改变、缺项或无法确认均停止。Current 只返回获准的元数据，不提供正文。

Check、Metadata、Content 指定 requireCurrent=true 时，版本号仍由受信路径确定。File 核对当前指针与该版本一致才继续，失败时不暴露新版本。任务只能核对已绑定版本，不能请求 Current。可见新版的重查提示由[助手](../../ai/assistant/file-answer.md#另询最新版本)在独立委派复核后给出。

## 管理操作

独立发布者按当前基线发布 [FileGrants](file-grants.json)，显式启用 Sources、GrantService、RevokeService，并为站点执行器登记三个完整编码。管理员需另有 File 站点准入、GrantSources、GrantCaller、RevokeCaller，以及相应的全局行范围、读字段和写字段。来源中允许 GrantServiceFixed 或 GrantServiceAll 时，分别按下例提交固定版或整件。整件省略 versionId。不得提交组织、用户标识或其他未约定字段。

```json
{
  "principal": "online",
  "versionScope": "fixed",
  "versionId": "ea1ce98c-04bb-4b89-8ca0-95227ba755d8",
  "roleId": "1e8e09c9-b83a-4bc6-aab4-b395d9eb68ea",
  "purpose": "qa"
}
```

对同一有效许可重复授权返回 204。撤销前从当前版本的 grant-sources 取得 principal=online 且 canRevoke=true 的原 grantId，只向专用撤销地址提交。停用调用机器后仍可撤销。撤销后重新授权生成新的 grantId。端点仅在执行时按最新决定写入，允许提示本身不授予权限。

## 任务委派

[后台任务](../../ai/assistant/file-jobs.md)复用以上三个 qa 读取和两项管理入口。另配 WorkerTarget、WorkerClientId、WorkerRoleId，分别固定任务目标执行器、独立 Worker 客户端和独占机器角色。服务管理范围另列 Principal=worker，仅限 qa。管理请求使用 principal=worker，人员和 online 的记录均不授予 Worker 许可。管理员可按原 grantId 撤回。

Worker 只经受信内网调用，另带 X-Nexus-Task-Id 非零 UUID。File 从实际路径、查询和头构造含 taskId 的 call，使用 onBehalfTask 请求 [IAM 复核](../../iam/authorization/file-qa-jobs.md)。任务号缺失时只能按在线路径核验，不接受任务证明。核验通过后仍逐项检查用户和 worker 的同租户同版许可。任一方失权都不交付。

## 文件问答启动

[指定版本可信启动](../../ai/assistant/file-launch.md)在 FileCutover 2.0.0 下独立发布 [FileSelection](file-selection.json)。每次先核实选择操作和 File.Eligibility.Qa。仅显示有启动提示及有效问答许可的当前或历史版本。一次查询核对全部选择，包含重复提交的当前版条件。按双 ID 去重后须为 1～10 项，允许同文件多版。固定版不跟随新版，提交过时的当前版需重选。仅在 File 服务端使用专用 Assistant 受众凭据。

## 永久删除确认

[FileRead.Retirement](file-read.json) 是独立的 internal 操作。仅允许[清理专机](../../iam/authorization/file-qa-online.md#披露记录清理)持 File 受众令牌直接通过 HTTPS 请求 [POST /internal/file/version-retirements/check](file-qa.draft.yaml)。正文仅含非零 UUID 的 fileId 与 versionId。服务复核应用、当前授权、清理用途和请求双 ID，拒绝 Cookie、额外参数和来源证明。未获准不得读取凭据。

先用 File 迁移宿主安装 RetiredVersions，再设置单租户数据库的 File:Source:Tenant。永久删除事务在移除版本关系前写入原租户和双 ID，提交后才可见，触发器阻止已删除标识再次使用。迁移前的删除、无租户的旧记录不补推凭据。关闭清理或回退时保留删除凭据和触发器。

仅在不可恢复的隔离资料环境配置 File:Authorization:Retirement。ClientId 和 Machine 分别绑定专用机器与独立 IAM 复核执行器，Tenant 必须与数据库租户完全一致，Files 为明确允许清理的文件 UUID 列表。只有恢复流程和备份策略均已排除恢复，才分别设 RestoreExcluded 与 BackupExcluded 为 true。存在可用副本、数据回滚或备份恢复可能时不得设置。

成功响应仅含原双 ID 和 retired。仅当存在同租户同版的永久删除凭据、文件和版本关系均不存在、且上述范围和策略均满足时返回 true。回收站、撤权、共享 Blob、物理清理进度和查询无结果均不能证明永久删除。依赖错误时保留账本，禁止把 404 当作确认。

## 受控行预览

按 [FileRead](file-read.json) 的当前基线单独确认启用 FileRead.Lines，绑定 [IAM 在线委派](../../iam/authorization/file-qa-online.md#在线行预览)。管理员只在明确配置的 Purposes 中加入 preview。用户角色需先有 File.Eligibility.Preview 对应的 VersionPreview，再单独授予版本的 preview 许可。online 角色也需按上文的 delegate-grants 入口独立授予 preview。两方都必须命中相同版本的对应用途和 lines 字段，worker 不得获此用途。问答、预览和下载各自独立。

助手经受信 HTTPS 向 POST /internal/file/files/{fileId}/versions/{versionId}/preview/lines 提交 first、last。禁止查询参数和 Range。按 [契约](file-qa.draft.yaml)复核一次性证明后，仅从该版本读取不超过 1 MiB 的 UTF-8 text/plain 或 text/markdown。去掉开头 BOM，按 CR、LF 或 CRLF 切行，保留空行，从 1 起算且包含两端。仅返回 first 和 lines，最多 100 行，行内容合计不超过 64 KiB。越界、编码异常、缺少局部交付能力或授权不可确认时停止，不交付原件、地址或附件头。

## 同版原件下载

GET /internal/file/files/{fileId}/versions/{versionId}/download 仅限 [在线委派](../../iam/authorization/file-qa-online.md#在线原件下载)。在 [FileRead](file-read.json) 单独核准 FileRead.Download。用户角色需 VersionDownload，再按明确范围使用 download 用途为用户和 online 服务分别授予版本许可。两方的 OriginalDownload 功能均需具备命中本版本的 FileVersion Read / download 和 fileName、content 明文权限。任务和索引机器不接受此用途。

按实际双 ID 核验一次性证明和双方本地许可，拒绝查询参数、正文、Range 或任务头。按 [File 契约](file-qa.draft.yaml)仅对获准的原件写入 application/octet-stream、Content-Length 与安全的 UTF-8 附件名。没有存储地址或重定向。核对 File 授权日志中的用途、版本、命中许可和调用号。拒绝时按操作、调用号及错误码检查拒绝日志。

## 受控单页预览

[在线页面预览](../../iam/authorization/file-qa-online.md#在线页面预览)通过 POST /internal/file/files/{fileId}/versions/{versionId}/preview/page 实施。独立启用 [FileRead.Page](file-read.json) 并按上述流程分别授予用户和 online 的版本 preview 许可。角色需 PreviewPage、同一版本范围和 pageImage 读取权。请求只接受 page，不接受 Cookie、任务、Range、查询参数或额外字段。一次性证明与物理页码、原版双 ID、用途和本次调用绑定。

仅在隔离 File 宿主配置 File:Preview:PageReader 为[解析目录](../../../fast-api/page-reader/README.md#指定版-pdf)的绝对路径。由 File 读取已授权的 application/pdf 版本，以标准输入传入受限的单页渲染进程。页码从 1 到实际页数，最多 128 页，输入不超过 16 MiB。超时、脚本不可用或页码无效时停止。不交付原件或地址。成功仅返回 image/png，无下载头，不缓存。无需安装 OCR 数据。停用操作并移除配置即可回退。
