# 指定版本的独立索引机器

仅限隔离单租户。依据[批准范围](../../ai/assistant/changes/0073-file-qa-approval.md)与[联合契约](../../ai/assistant/file-qa-review.md)，Knowledge 索引客户端按 fileId、versionId 点读，不能传入用户、委派、任务关系、用途或自选服务地址。没有授权的企业资料、用户提问和共享检索保持关闭。[来源通知](source-events.md)须独立配置和验收。

| File / FileRead 操作 | 方法与实际路径 | 功能 / 用途 | 允许返回 |
| --- | --- | --- | --- |
| FileRead.IndexMetadata | GET /api/file/files/{fileId}/versions/{versionId}/index/metadata | IndexMetadata / index | fileId、versionId、fileName、version、type |
| FileRead.IndexContent | GET /api/file/files/{fileId}/versions/{versionId}/index/content | IndexContent / index | content，application/octet-stream，无附件头和地址 |

## 隔离装配

1. 沿用[指定版许可](version-grants.md)的 Transfer 站点、版本管理授权和独立索引机。通过[注册流程](../../iam/authorization/registration.md)核对 File 目录当前基线、操作冲突、既有覆盖、角色影响与升级限制。为 FileRead 配置单独发布凭据，首发前逐项确认并仅启用需要的操作，向 PUT /authorization/v1/applications/File/modules/FileRead/manifest 提交[完整清单](file-read.json)。所有模板操作默认关闭。先同步目录修订与服务端，再切流。
2. 配置[机器客户端](../../iam/authorization/machine-identities.md)，归属 Assistant。专用全局角色只能分配给这台机器。分配给其他机器、用户或岗位，或仍存在未撤销的组织角色分配时，IAM 拒绝授权和读取。授予 File.Access、machineSubjects=[service]、VersionIndex 及相应的读取功能。各项范围均为 all，所选读取功能的全部字段分别授予 plain。按 01 由独立管理员明确授予这个角色相应版本的 index 许可。只有问答、预览或下载许可时，索引机不能用。
3. 在 IAM 的 Authorization:MachineExecutors 下保留机器站点 gateway 凭据和 01 资格凭据。另配 Application=File、Stage=service、FileQaProfile=machine、ClientId 为同一索引机、Sha256 为独立凭据摘要。Operations 数组只列获准的 FileRead.IndexMetadata 与 FileRead.IndexContent。File:Authorization:IndexMachine 配置原值，IndexClientId 配置同一客户端。执行器不得与客户端、其他阶段、版本资格、发布、任务或委派凭据混用。
4. 受信宿主向 AuthServer POST /connect/token，仅请求 target_application=File。用该令牌访问独立机器网关。网关按真实路由向 POST /authorization/v1/decisions 预判。File 复验受众和客户端，独立向 POST /authorization/v1/file-qa-decisions 取得当次分配，按本地记录核验实际版本、索引用途和角色。直调同样复核。两次读取之间撤回最后许可或 IAM 故障，后一次请求停止。

回退先暂停调用并关闭入口，再撤销执行器与客户端授权，保留历史许可与审计。目录按相容修订更新。重新启用前重新核对当前角色、范围与字段。
