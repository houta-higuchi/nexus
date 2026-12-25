# Nexus.File.Application

[应用模块](NexusFileApplicationModule.cs)装配领域规则、公开契约和模块级 Mapperly 映射。API 与 Worker 共用此层。

应用服务通过[准入检查](Permissions/FileAuthorization.cs)验证当前用户与已复核的 File 声明。进程内调用同样需要可信会话。匿名测试上传和预览回源的适用范围见[应用准入复核](../../../../../docs/file/explorer/design.md#应用准入复核)。
