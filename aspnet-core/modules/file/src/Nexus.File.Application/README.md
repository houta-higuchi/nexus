# Nexus.File.Application

[应用模块](NexusFileApplicationModule.cs)装配领域规则、公开契约和模块级 Mapperly 映射。API 与 Worker 共用此层。

应用服务通过[准入检查](Permissions/FileAuthorization.cs)验证当前用户与已复核的 File 声明。进程内调用同样需要可信会话。[已接管的部署](../../../../../docs/iam/authorization/file-migration.md#分批启动)还检查本次操作、用户与资源范围，仅凭旧准入不能直调。匿名测试上传和预览回源的适用范围见[应用准入复核](../../../../../docs/file/explorer/design.md#应用准入复核)。

[批量任务授权](../../../../../docs/iam/authorization/task-identity.md#file-批量任务)使用独立的用户 HTTP 准入及任务执行器。宿主通过 [IFileBatchGrants](Tasks/IFileBatchGrants.cs) 提供每次执行的明确文件许可。适配器必须按真实用户、操作、目标和请求参数确定实际允许写入的文件 ID，未批准的参数组合返回 null。空集合表示本次没有可操作的文件，不能借用查看授权。

[标签识别定义管理](Recognition/TagProfileAppService.cs)要求受信 File 会话及[独立的本次许可](Recognition/Authorization/ITagProfileAuthorization.cs)。默认无许可，禁止远程调用。未开放部分字段编辑或范围迁移。当前角色、目标标签、操作和整份字段许可均确认后才能返回或保存定义。允许路径仅在隔离测试中装配。

[历史标签来源](Recognition/LegacyTagSourceAppService.cs) 仅允许本地调用。操作员当前 File 会话还须经唯一的[专用授权适配器](Recognition/Authorization/ILegacyTagSourceGrant.cs)逐次核验文件、版本、标签及子值的来源种类和保护状态。未装配生产适配器。现有文件读取和目录来源查询不会携带标签来源。后台批量移除仅在委派和逐文件范围复核通过时可以撤回，旧任务或未适配的合并不可撤回。见[评审范围](../../../../../docs/file/recognition/changes/0003-legacy-sources.md)。

[文件名方案草稿](Recognition/SchemeDraftAppService.cs)只在本地提供读取、保存和合成样本预览。[独立许可](Recognition/Authorization/ISchemeDraftAuthorization.cs)按本次主体和方案判定可见范围、目标、整份字段及可预览的合成样本，缺省拒绝。实现边界见[方案说明](../../../../../docs/file/recognition/recognition-schemes.md)。

[本地方案版本服务](Recognition/SchemeVersionAppService.cs)仅在隔离宿主验证。按当前主体、方案和具体操作请求[版本许可](Recognition/Authorization/ISchemeVersionAuthorization.cs)。草稿许可不能直接授予试运行或发布。试运行、版本读取、发布、回退和停用均不提供远程入口。参见[授权与范围](../../../../../docs/file/recognition/changes/0007-scheme-versions.md)。
