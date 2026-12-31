# Nexus.File.Application.Contracts

[契约模块](NexusFileApplicationContractsModule.cs)向调用方提供应用服务接口和 DTO，业务定义仅依赖 File.Domain.Shared。

归档规则、目录和存储各自提供独立的创建与更新输入。上传、版本、筛选、批量操作和嵌套标签在契约内校验基础参数。兼容约定见[管理契约](../../../../../docs/file/organization/openapi.yaml)与[传输契约](../../../../../docs/file/upload/openapi.yaml)。

[标签识别定义](Recognition/ITagProfileAppService.cs)仅供 File 进程内调用。[整份保存](Recognition/Inputs/SaveTagProfileInput.cs)必须携带读取时的非负修订号和[定义输入](Recognition/Inputs/SaveTagDefinitionInput.cs)。返回的[定义](Recognition/Outputs/TagDefinitionDto.cs)仅用于读取。定义范围、格式与授权边界见[隔离实现](../../../../../docs/file/recognition/recognition-schemes.md#一级标签定义的隔离实现)。

[方案草稿](Recognition/ISchemeDraftAppService.cs)仅用于隔离宿主。首次保存传 0，后续携带当前修订，简单编辑省略 Advanced，高级编辑传完整条件。预览传已保存修订和获准的合成文件名，不接受真实文件 ID、路径或内容。没有 HTTP 映射。

[试运行和版本选择](Recognition/ISchemeVersionAppService.cs)限隔离宿主。试运行沿用预览输入。发布传草稿修订、选择修订和试运行 ID，停用和回退核对独立的选择修订。只读取指定不可变版本，不接收客户端生成的定义快照、风险等级或候选。服务与实现均禁远程。
