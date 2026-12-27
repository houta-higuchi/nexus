# Nexus.File.Application

[应用模块](NexusFileApplicationModule.cs)装配领域规则、公开契约和模块级 Mapperly 映射。API 与 Worker 共用此层。

应用服务通过[准入检查](Permissions/FileAuthorization.cs)验证当前用户与已复核的 File 声明。进程内调用同样需要可信会话。[已接管的部署](../../../../../docs/iam/authorization/file-migration.md#分批启动)还检查本次操作、用户与资源范围，仅凭旧准入不能直调。匿名测试上传和预览回源的适用范围见[应用准入复核](../../../../../docs/file/explorer/design.md#应用准入复核)。

[批量任务授权](../../../../../docs/iam/authorization/task-identity.md#file-批量任务)使用独立的用户 HTTP 准入及任务执行器。宿主通过 [IFileBatchGrants](Tasks/IFileBatchGrants.cs) 提供每次执行的明确文件许可。适配器必须按真实用户、操作、目标和请求参数确定实际允许写入的文件 ID，未批准的参数组合返回 null。空集合表示本次没有可操作的文件，不能借用查看授权。

[标签识别定义管理](Recognition/TagProfileAppService.cs)要求受信 File 会话及[独立的本次许可](Recognition/Authorization/ITagProfileAuthorization.cs)。默认无许可，禁止远程调用。未开放部分字段编辑或范围迁移。当前角色、目标标签、操作和整份字段许可均确认后才能返回或保存定义。允许路径仅在隔离测试中装配。
