# File 私有附件与受控统计的隔离部署

按[联合批准](../../ai/assistant/remaining-review.md)和[内部 OpenAPI](assistant-scopes.yaml)分别部署。两组仅限独立的 Testing 宿主、单租户数据库、合成 TXT 与合成 CSV。不要接入共享环境。独立 Issuer、IAM、数据库、密钥环、服务和客户端限定租户。不得仅更换 TenantId 复用数据库。先在 File 库应用 AssistantFiles 迁移和既有 FileCutover 切换，保留磁盘根目录的切换标志。所有内部入口禁止在网关或外网暴露。

## 配置与发布

独立发布者按[接入流程](../../iam/authorization/integration.md)核对 [FileAttachment](file-attachment.json) 与 [FileStatistics](file-statistics.json) 全量模块版本、已有覆盖、角色影响与准入。分别按 [IAM 配置](../../iam/authorization/assistant-scopes.md)启用，模板默认关闭。API、业务操作、功能同名。IAM 按声明的字段完整授权，包括上传写入、筛选、排序和统计聚合。不能用普通上传、问答、管理、索引或下载权限代替。

使用 HTTPS 根地址 File:Authorization:Authority。以下键对应 File:Authorization:Attachment 或 File:Authorization:Statistics，按组独立配置。凭据仅由受保护配置注入，不进仓库。

| 键 | 取值 |
| --- | --- |
| TenantId、Revision | 隔离租户 UUID、File 发布后的当前应用修订。两组同应用时都用最终修订 |
| OnlineClientId、OnlineRoleId、Target | 该组在线机器的客户端标识、独占角色 UUID 与 IAM 目标执行器凭据 |
| WorkerClientId、WorkerRoleId、WorkerTarget | 仅 A 代用户任务。与在线机器独立，仅 Check、Content 的 qa。需要任务的附件必须在创建前配置 |
| Grants | File 保护的数组。每项 RoleId 为角色 UUID，Scope 为 global 或精确组织 UUID，Purposes 为允许用途数组。机器仅 global。用户与服务分开配置 |
| ScopeId、SourceRevision、DirectoryIds、PageSize | 仅 B。与调用完全一致的来源 ID、规则修订、两个有序且不同的受控目录 UUID。页大小为 1 至 1000 |
| ExpireEnabled、ExpireClientId、ExpireSecret、ExpireExecutor | 仅清理 Worker。每组单独开启并配置独立 File 客户端、密钥和任务执行器。客户端仅获 File.Access 及所属组的 Expire，不复用机器身份。通过 Issuer 的 client_credentials 即时取票 |

A 的 Grants 只接受 upload、reuse、qa、history、result、cancel、replay、preview、download。先为两方配置 upload 和必要的后续用途。每次访问取创建时许可与当前许可的交集，再核对本人、双 ID 和期限。上传内容作为私有行的独立字节保存，无共享引用、暂存文件、普通文件或来源通知。到期不可读取。重试只用原 requestId 和相同文件名与内容，每次均需新证明。

B 的每项 Grants 另需 FileId、VersionId 两个 UUID，Purposes 仅 statistics。将两方均获许可的实际当前 text/csv 版本按目录去重冻结。只接受 synthetic-temperature-v1。可重复读事务的首条查询建立快照并取得数据库截止时间，隔离测试的受控时钟在快照建立后取值。按文件 ID 升序从零连续翻页。每次在同一事务中由数据库复核整份清单的版本、目录关系和双方资格，仅投影请求页，版本发布不会替换已固定版本。不得移除页面权限后沿用旧清单推断总数。CSV 的表头为「设备,温度(℃)」。按现有表格处理器上限，输入不超过 16 MiB。格式错误时不向处理器返回额外列。新统计使用新 requestId。

## 回退和清理

先停 Assistant 入口与相关调度，撤销在线委派及任务绑定。保留两组独立到期补扫、审计与防重。补扫只处理受保护的已到期记录，失败在下一轮重试。仅保留防重所需凭据，不再保留附件原件、名称、创建时授权副本或统计清单及分页状态。如需披露计量回收，File:Source:Tenant 和 File:Authorization:Retirement:Tenant 必须同时与附件 TenantId 的小写 UUID 一致。永久删除与披露计量另遵守[永久删除确认](file-qa-online.md#永久删除确认)，不能凭超期或读不到对象自行清除计量。
