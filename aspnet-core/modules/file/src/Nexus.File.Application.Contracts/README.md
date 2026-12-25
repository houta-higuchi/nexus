# Nexus.File.Application.Contracts

[契约模块](NexusFileApplicationContractsModule.cs)向调用方提供应用服务接口和 DTO，业务定义仅依赖 File.Domain.Shared。

归档规则、目录和存储各自提供独立的创建与更新输入。上传、版本、筛选、批量操作和嵌套标签在契约内校验基础参数。兼容约定见[管理契约](../../../../../docs/file/organization/openapi.yaml)与[传输契约](../../../../../docs/file/upload/openapi.yaml)。
