# 0028 IAM 命名空间与资源兼容

## 背景与变更内容

[工单 02](../../../../.scratch/dotnet-structure/issues/02-namespaces.md) 已确认允许调整公开 .NET 类型全名。基线 `78796ae` 按职责拆分了源码，跨层业务类型仍多在模块根，部分宿主与测试类型还在全局命名空间。先迁移内部类型，再按业务与项目调整公开类型和引用，验证程序集清单、资源、API 描述、服务解析和模型。

## 范围与影响分析

涉及 Nexus.slnx 中 IAM、宿主、网关、BFF 与测试。公开全名变化要求 .NET 调用方同步更新引用并重新编译。保留原程序集、项目依赖和嵌入资源标识。EF 迁移和快照中的历史全名须保持可用。DbMigrator 用显式入口承载现有顶级调用，以便 Bootstrap 使用项目命名空间。

## 不涉及范围

不改 HTTP、JSON、已发布事件、权限字符串、数据库结构和历史迁移，不改变启动参数和事务行为，不调整技术项目路径。

## 实施结果

- 内部类型、IAM 公开类型、宿主与 BFF、测试分批调整。迁移前静态检查分别发现 30、89、11、39 个命名空间不符的文件，迁移后 179 个手写文件全部符合规则。API 描述测试先确认旧版缺少 `Nexus.Iam.Users.IUserAppService`，迁移后通过。
- 业务类型按 `Nexus.Iam.<业务>` 组织，分页和错误码分别归 Pagination、Errors。EF Core 和 HttpApi 在项目名后加业务名。技术组件、宿主和测试以项目名开头。同步所有调用方，DbMigrator 通过私有 Main 调用原 RunAsync。
- 用临时 Roslyn 与 PE 元数据工具逐项目比对基线和成果。139 个公开顶级类型调整全名。按业务及项目规则还原对应关系后，155 个公开类型（含嵌套类型和迁移）、761 个公开成员、394 条程序集引用和 1 项嵌入资源无额外差异。资源基础名称保持 `Nexus.Iam.Domain.Shared.Localization.AdminMessages`。历史迁移和快照没有修改，原迁移命名空间仍能解析父命名空间中的 IamDbContext。
- 集成验证覆盖 DI 与模块依赖、公开和本地服务隔离、用户分页 JSON 往返、角色冲突中文提示、网关、隔离数据库重复初始化。EF 模型无待迁移差异。空库初始化期间 ABP 权限初始化日志出现 `42P01`（尚无 AbpPermissionGroups 表），迁移和重复初始化断言均通过。本次未改动初始化顺序。

## 验证

在 aspnet-core 执行以下命令。16 个项目构建通过，0 警告、0 错误。专项 31 项通过（领域 10、应用 9、持久化 2、集成 10），0 失败、0 跳过。未选择的用例及浏览器全量回归留给工单 10。

```sh
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore
dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~List_requires_current_permission|FullyQualifiedName~Maintain_independent_grants|FullyQualifiedName~BootstrapTests|FullyQualifiedName~GatewayTests|FullyQualifiedName~Domain.Tests|FullyQualifiedName~Application.Tests|FullyQualifiedName~EntityFrameworkCore.Tests' --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false
```
