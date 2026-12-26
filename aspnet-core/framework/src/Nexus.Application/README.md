# Nexus.Application

为有单一主键的普通目录提供只读服务和聚合根 CRUD。复用 ABP 的仓储、工作单元、异步执行器和 Mapperly。与 ABP 内置 CRUD 的差异是使用[页码契约](../Nexus.Application.Contracts/README.md)、强类型排序和查询投影，写入要求显式调用领域逻辑。没有额外配置项。事务时机特殊、需要行锁或有独立协议语义的用例可继续继承 ApplicationService。

## 接入一个目录

1. 业务 Application.Contracts 引用 Nexus.Application.Contracts。业务接口同时继承 IApplicationService 和[只读契约](../Nexus.Application.Contracts/Services/INexusReadOnlyAppService.cs)或 [CRUD 契约](../Nexus.Application.Contracts/Services/INexusCrudAppService.cs)。列表输入派生自 PageInput，使用具名输出、创建与更新类型。
2. 业务 Application 引用 Nexus.Application，在模块上声明 `[DependsOn(typeof(NexusApplicationModule))]`。持久化由宿主另行加载[仓储模块](../Nexus.EntityFrameworkCore/README.md)。通过 DI 解析业务接口调用，保留 ABP 的参数校验、工作单元和代理拦截。
3. [只读实现](../../test/Nexus.Application.Tests/Labels/LabelDirectoryAppService.cs)继承 `NexusReadOnlyAppService<TEntity, TDto, TKey, TListInput>`，构造注入 IReadOnlyRepository。只提供 GetAsync 与 GetListAsync。详情未找到或不在数据范围内抛出 EntityNotFoundException。
4. [可写实现](../../test/Nexus.Application.Tests/Labels/LabelAppService.cs)继承 `NexusCrudAppService<TEntity, TDto, TKey, TListInput, TCreateInput, TUpdateInput>`，构造注入 IRepository 和模块的 IObjectMapper。额外提供 CreateAsync、UpdateAsync、DeleteAsync。CreateEntityAsync 构造聚合，UpdateEntityAsync 调用聚合行为。默认键创建时刷新以取得数据库生成的键，其他写入由外层工作单元保存。删除使用仓储语义。复杂删除规则可在派生服务中重写，必须保留授权和数据范围校验。
5. 在业务模块实现受保护的 AuthorizeAsync。每次调用都须检查对应的 [NexusOperation](Services/NexusOperation.cs)，未知或未授权的操作应拒绝。Scope 默认保留仓储查询，按需限制可见资源，详情、列表、更新与删除均经过该范围。新对象归属由创建逻辑从可信上下文确定。HTTP 发布需另行[显式选择](../Nexus.HttpApi/README.md)。此组件不扫描发布服务。

## 查询与映射

[只读基类](Services/NexusReadOnlyAppService.cs)用 Projection 表达式直接查询 DTO。Filter 添加业务筛选条件。Sort 默认按 Id 升序，显式排序在 PageInput.AllowedSortings 和 Sort 中分别声明输入值与对应表达式，示例见 [LabelListInput](../../test/Nexus.Application.Tests/Labels/LabelListInput.cs)。不解析动态表达式。自定义查询也可在同一工作单元内对已筛选的 IQueryable 调用 [ToPageAsync](Queries/NexusQueryableExtensions.cs)。

```csharp
return await query.ToPageAsync(input,
    (rows, sort) => sort == "Name desc" ? rows.OrderByDescending(x => x.Name) : rows.OrderBy(x => x.Name),
    x => x.Id, x => new LabelDto(x.Id, x.Name), repository.AsyncExecuter, cancellationToken);
```

先校验页码、排序，再统计过滤后的总数，空页直接返回空集合。排序最后追加唯一键。分页和投影在异步物化前完成。唯一键由调用方提供，基类提供 Id。筛选、排序和投影须能翻译为数据库查询。取消令牌传递给计数、读取和写入。

写入后的普通输出由 Mapperly 创建。业务应用项目直接引用 Riok.Mapperly（PrivateAssets 为 all），在模块 ConfigureServices 内调用一次 `context.Services.AddMapperlyObjectMapper<TModule>();`。ABP 按约定发现 [ReadOnlyMapper](Mappings/ReadOnlyMapper.cs) 的具体映射，不逐对注册。[示例](../../test/Nexus.Application.Tests/Labels/LabelMapper.cs)用 MapperIgnoreSource 排除内部字段。只允许创建新输出，禁止覆盖已有对象。敏感字段和失败结果显式处理，禁止将输入自动写回聚合。

验证命令见[测试说明](../../test/Nexus.Application.Tests/README.md)。IAM 现有服务接入范围与专用查询保留原因见 [IAM 应用层](../../../modules/iam/src/Nexus.Iam.Application/README.md)。

## 授权和审计

显式接口可以在契约方法上使用 [OperationPermission](../Nexus.Application.Contracts/README.md#操作权限)。入口和应用实现各自执行校验，应用层继续负责数据范围。标准 CRUD 的 AuthorizeAsync 仍由业务实现，不会自动从方法名推断权限。

[AuthorizationExecution&lt;TSnapshot&gt;](Authorization/AuthorizationExecution.cs) 供受信服务入口在一次执行内传递已验证的只读授权快照。由作用域内的授权服务持有，授权成功后通过 RunAsync 包住用例及工作单元提交。普通异步调用可以读取 Current，嵌套执行返回后恢复外层状态。退出时清除本次引用，包括已继承执行上下文的异步分支。调用方负责核对主体、租户和操作。独立请求不得接收上次快照作为凭据。

[FieldPlan](Authorization/FieldPlan.cs) 按实际组织、所有者求每行字段读取权限。先在仓储按 `RowAuthorization.Filter` 限定查询，分页后用同一快照的 `Project` 输出允许的字段和可预览操作。只序列化投影结果，归属键和原始行留在服务端。字段缺失表示隐藏，可见空值保留。参见[字段配置及掩码](../../../../docs/iam/authorization/field-permission.md)。

在同一数据快照内，先对用途范围的所有记录执行 `RowAuthorization.CanQuery`，确认明文与对应能力后再按用户条件筛选、排序、分组和统计。通过 `Project` 的 `derived` 指定计算来源，用 `aliases` 构造嵌套输出。详见[查询与派生字段](../../../../docs/iam/authorization/field-permission.md#查询与派生字段)。

普通操作复用 ABP 的 Audited、DisableAuditing 和 IAuditingManager。按用例启用审计范围，含凭据的操作或字段应禁用自动审计。安全事件的内容和事务归业务模块，例如 [IAM 管理操作](../../../modules/iam/src/Nexus.Iam.Application/README.md#操作审计与安全事件)。请求日志不作为安全记录的来源。

[RowAuthorization](Authorization/RowAuthorization.cs) 保存一次执行中已解析的操作和资源用途。受控仓储从 `AuthorizationExecution<RowAuthorization>` 读取本次快照并传入可信用户、租户和实体的组织、所有者映射。Filter 在原有 IQueryable 上追加条件。缺少上下文、身份不符或无法唯一选出用途时必须拒绝访问。示例见[隔离商品仓储](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductRepository.cs)。

[MandatoryExecutor](Authorization/MandatoryExecutor.cs) 由业务模块在宿主显式注册，指定应用、模块、资源、名称、允许的动作及附加行条件。宿主只使用同名已发布执行器。附加条件与公司和密级上限相交。配置后须向 Filter 和 Original 提供可信公司和密级表达式，向 Project、Create 和 RequireChange 提供对应值。缺少映射时拒绝该次访问。参见[强制策略](../../../../docs/iam/authorization/policy-engine.md#资源强制策略)。

对继承资源使用 `FilterInherited`。传入子项和父项的原始受控查询、当前身份、子项用途、父项的组织与所有者属性及投影。框架核对清单的父资源与[本地关联键](../Nexus.Domain.Shared/README.md#逻辑资源声明)，使用相同动作和用途的父项范围与子项范围共同限制父项，再通过内连接排除孤立记录。配置主项强制策略时，向 FilterInherited 传入主项公司和密级表达式，投影时向 Project 提供主项对应值。子项直查也要从该入口进入。独立资源按各自用途使用 `Filter`，不能用父项权限替代。参见[隔离商品明细](../../../../docs/iam/authorization/data-permission.md#隔离商品明细与客户摘要)。

写入也使用本次行授权快照。默认组织和有效组织集合由决策端提供，仓储将实际提交字段交给 `RowAuthorization.Create`。框架校验调用身份、用途、写入字段上限与目标行范围，再返回可信组织和所有者。缺少默认组织时禁止新增。参见[隔离商品写入](../../../../docs/iam/authorization/data-permission.md#隔离商品服务的写入执行)。

对已有记录，`Original` 将具体动作的原行范围追加到查询。仓储在跟踪的实体上修改，用 `RequireChange` 传入可信旧归属、拟写归属与实际字段。普通编辑禁止变更归属。转移必须分别获得来源和目的地许可。删除只按原记录检查。持久化适配器须保留数据库并发条件，避免保存过期记录。

[TaskAuthorization](Authorization/TaskAuthorization.cs) 通过受限发起关系或独立机器凭据启动任务，回调中通过 Current 读取本次快照。每次执行独立授权，退出后立即释放。业务执行器仍需取得具体操作用途的资源计划。参见[任务接入](../../../../docs/iam/authorization/task-identity.md)。

## 异步导出

使用 [ExportScope](Authorization/ExportScope.cs) 比较[已生成的导出结果](../../../../docs/iam/authorization/task-identity.md#异步导出)与当前可导出的范围。先调用 `RowAuthorization.Filter`，再调用 `Project`，每行传入独立的空字典 `exportMasks`。从实际导出的键取得掩码名称，明文对应 null。把可信的行键和版本、实际输出列及每列的掩码传给范围构造函数，和结果一起保存。字段省略与可见空值有不同含义。

下载时先取得当前主体和独立授权快照。根据新的过滤与投影创建当前范围，再用 `current.Covers(original)` 判断是否允许完整交付。范围比较无法替代当前授权。调用方负责校验用户及来源、固定业务操作和资源用途、保护文件及元数据、维护行键的不可复用性。升级后同步重新构建调用投影方法的模块。
