# 整个文件授权与剩余资格

[工单 03](../../../.scratch/ai-file-qa/issues/03-whole-file-grants.md)的运行边界是隔离单租户 File Transfer 站点。[联合约定](../../ai/assistant/file-qa-review.md)与 [File 契约](file-qa.draft.yaml)定义操作。授权与核验均按业务文件 UUID，不按共享的物理内容判断。既有[指定版本许可](version-grants.md)继续使用原清单、原地址和独立凭据。

## 发布与管理范围

1. 暂停写入，备份 File 库和存储。按 [File 迁移说明](../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/README.md)升级，完成整个集群升级后才允许新旧许可同时使用。回退先关闭相关入口，保留所有审计和许可，旧节点不得接触新数据。
2. 先按原流程配置 VersionGrants。由仅允许应用 File、模块 FileGrants 的独立发布者按应用当前 baseRevision 发布[完整清单](file-grants.json)。模板操作默认关闭，隔离验证用的操作在首次发布前逐项确认，遵守[升级限制](../../iam/authorization/registration.md)。同步网关、File 与 IAM 的目录修订。配置、清单和角色变更分别审核。
3. 在 IAM 的 Authorization:MachineExecutors 为 File 增加独立服务执行器，Application=File、Stage=service、FileQaProfile=site，Sha256 保存凭据摘要，Operations 数组列出允许的完整操作编码。File API 的 File:Authorization:FileQaSite 使用对应凭据。不得与原资格、通用决策、网关、委派、机器或发布者共用。
4. 角色需获 File.Access 和所需功能。行范围限全局或授权组织本级，所有字段按[获批矩阵](../../ai/assistant/file-qa-review.md)逐用途设置。GrantWhole 显式授权五个写入字段。GrantSources 要求来源可读。GrantInspect 要求可读字段及 userId、purpose 的独立筛选能力，userId 不可读。无筛选权、写权限不足或缺少可读字段时，拒绝执行。角色不能自授，目标角色须匹配原站点相应用途资格。
5. File:Authorization:WholeGrantAdministrators 逐文件列举 RoleId、FileId、Scope、适用的 OrganizationId 与 Purposes 数组。与指定版管理配置分开，不得配置 VersionId。一次提交必须显式指定 wholeFile，覆盖该文件历史、当前及未来版本。指定版本继续逐版配置 GrantAdministrators。普通管理员只能查看可管范围内的来源。来源列表中的固定版撤回必须再核对原 List 同一 grantId 的提示。
6. 余权分析逐人逐用途申请。IAM 在 Authorization:FileQa:Inspectors 数组中列出 RoleId 和可分析的 UserIds。跨组织分析须为全局角色，不允许有管理委派范围的操作者。File:Authorization:GrantInspectors 逐项设置 RoleId、Scope=global、FileId、VersionId、Purposes 和 AllOrganizations=true。只读分析不产生写权限。资格以被调查人的当前 File 站点功能和角色分配为准，不证明任何委派权限。缺少明确覆盖或无法复核时不显示结论。
