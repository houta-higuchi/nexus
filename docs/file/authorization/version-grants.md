# 指定版本许可的隔离部署

用户已批准按评审稿实施并验证，记录见 [File 0004](changes/0004-version-grants-implementation.md) 和 [IAM 0146](../../iam/authorization/changes/0146-file-version-implementation.md)。两份 OpenAPI 均保留提交评审时的文件路径。

本文记录的基线仅限 [01](../../../.scratch/ai-file-qa/issues/01-version-grants.md) 验收，适用 [File 评审范围](version-grants-review.md)。[File 契约](version-grants.draft.yaml)与 [IAM 决策](../../iam/authorization/file-version-decisions.draft.yaml)仅核验当前资格，不提供内容。跨服务委派、机器收录、任务与实际预览下载沿用[联合批准范围](../../ai/assistant/changes/0073-file-qa-approval.md)逐票验证。

[工单 03](whole-grants.md)在站点资格核验时同时匹配指定版和整个文件的有效许可。原列表及撤销接口只处理指定版的用户和索引许可。

[在线委派读取](file-qa-online.md)和[索引专机同版读取](index-machine.md)各自使用独立的受控操作。

## 参数与许可范围

授权契约验证非空标识、组织与作用域、固定版与整件关系、主体与用途组合。HTTP 边界另查精确字段集合。指定版、整件和服务许可按获准的版本、组织、主体和用途组合批量查询。读取时仅由实际匹配角色和组织的分配贡献字段。业务错误码在 File 内部区分游标、来源修订和启动冲突，对外保持统一的 409 及隐藏对象的 404。

## 启用顺序

1. 使用独立的 IAM 和 File 数据库、Redis、磁盘、密钥与测试站点。按 [File 站点演练](../../iam/authorization/file-migration.md)准备 Testing 环境与 Transfer 批次。按 [迁移说明](../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/README.md)备份并升级 File。没有有效目录、执行器和真实站点凭据时关闭新入口。
2. [VersionGrants 完整清单](version-grants.json)默认七项均关闭。独立发布者只允许应用 File 与模块 VersionGrants，在目标环境审核操作、角色和范围影响，按当前应用目录设置 baseRevision。已有 [发布规则](../../iam/authorization/registration.md)禁止把已发布的停用项通过升级重开。首次发布前只对明确批准的操作选择 enabled=true。未准备好时保留未发布状态。管理员覆盖只能解除自己设置的停用。普通用户、网关、服务和索引客户端均无发布权。
3. 将新应用目录版本同时固定在用户网关、机器网关和 File 服务的 File:Authorization:Revision。按[执行器配置](version-grants-review.md#发布配置和回退)配置 HTTPS 可信来源、分离的发布者及执行器凭据。IAM 只保存执行器摘要，File API 分别使用 VersionGrantUser 与 VersionGrantMachine。机器网关与机器服务执行器在 IAM 的 ClientId 必须和 File API 的 File:Authorization:IndexClientId 一致。IAM 在授予索引用途时从唯一有效的机器服务执行器确定该客户端，核对当前机器绑定的 File 角色。入口路由、用途、贡献功能或字段上限不匹配时拒绝。
4. 通过 IAM 角色管理显式设置 File.Access、功能、对应业务操作与用途的行范围。管理角色按需设置 GrantList、GrantCreate、GrantRevoke，查看时五个字段均要求 plain。创建用途的行授权限定四个输入字段。仅组织本级和 all 受支持，组织分配的 all 仍限该组织。目标角色按用途分配 VersionQa、VersionDownload、VersionPreview，索引专用角色选择 VersionIndex 与 service 种类。需要读取时另外授予 [FileRead 索引功能及字段](index-machine.md)。仅功能和行范围不能取得版本资格。
5. File 服务在受保护配置中逐项设置 `File:Authorization:GrantAdministrators:<序号>`。RoleId 为管理角色，Scope 取 organization 或 global。组织分配同时设置 OrganizationId，全局省略此键。FileId、VersionId 固定为可管文件与版本的 UUID。Purposes 是字符串数组，只列可管用途。禁止通配或使用显示名称。配置只限定可管边界，不能替代身份、功能或许可。
6. 在 File Admin 指定版本许可页面输入文件及版本 UUID。为对应目的填写目标角色和组织 UUID，全局授权须显式选择。预览、下载、问答、索引分开提交。刷新只显示当前管理范围内的未撤销许可。撤回后下次独立查询重新判断。对外的资格接口仅返回 204 或拒绝，永远不能携带后续读取凭据。

## 停用和故障

停用新操作后同步目录版本，保留本地许可和审计。旧文件 ID 许可和工作台准入不接管指定版本入口。IAM 故障或协议字段缺失时停止访问，不使用上次决策。审计只记录受限范围内的主体、操作、版本和关联标识，排障不得复制原件或任何凭据。


## 复验

按 [IAM 集成测试说明](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#选择测试范围)设置浏览器开关，使用实际站点 Cookie、前端 CSRF 请求头和回环转发器，验证 File Admin 提交与刷新。测试中的机器令牌仅来自临时注册的 service 客户端。对拒绝用例观察网关到达计数、服务响应、撤销后回读和 IAM 安全日志。测试不触及共享部署或真实资料。
