# 0135 异步导出结果交付

## 变更背景

按[工单 35](../../../../.scratch/iam-authorization/issues/35-export-download.md)及[已批准的 P7 范围](0002-implementation.md)实施。基线 `b6ba3731`。导出排队、生成和下载期间可能撤权，持有结果标识不能证明用户仍有权取得内容。

## 变更内容与范围

沿用 [TaskAuthorization 和任务身份约定](../task-identity.md)在受信任的用户任务执行入口复核发起关系，使用固定商品导出操作和本次快照完成生成。在 Nexus.Application 内用可复用的范围比较规则绑定主体、用途和实际输出行、字段。通过隔离商品导出接口下载时，按新授权判断全部旧内容能否交付。

## 不涉及范围

不打断已获准的任务，不改前端、生产队列、文件存储、共享数据库、部署或授权协议。商品及其作业只在隔离测试宿主运行。

## 影响分析

沿用现有任务和业务执行接口，授权不可确认时停止交付。下载需复核结果范围，有额外的受限查询成本。禁止把证明、受限内容或放行结论暴露给未获准的调用方。不引入模块间实现依赖。

## 已确认测试边界

按[规格 Testing Decisions](../../../../.scratch/iam-authorization/spec.md#testing-decisions)执行逐项红绿。T17 通过任务入口、真实 IAM 决策与 WebGateway 商品接口，使用隔离数据库和确定的暂停点，检查生成、撤权时点、组织或字段收窄、其他用户、权威状态不可确认和完整交付。按同一规格对公开权限规则输入输出的约定，补充 T12 单元测试，检查已生成结果与当前行字段范围的包含关系，不替代网关及任务验收。T21 构建受影响工程并运行相关回归和架构检查。

## 最终实施结果

T17、T21 专项通过。按[异步导出接入说明](../task-identity.md#异步导出)复用任务准入与商品执行快照。通过 [ExportScope](../../../../aspnet-core/framework/src/Nexus.Application/Authorization/ExportScope.cs) 逐行逐列比较下载时的当前资格。采用整份拒绝策略，未执行自动重新生成。使用商品键和行版本标识生成时的实际记录，任何不能确认原版本的情况均需重新导出。请求中指定的结果 ID 只用于定位服务端记录。任务、结果及其范围均保存在进程内隔离夹具，没有生产队列、对象存储或数据库迁移。

### 红绿过程

1. T17 从任务外部入口编写入队后撤权用例，再加执行中撤权和限定组织的用例。等待共享测试资源时，先用 .NET 10 Roslyn 单独检查测试调用与公开签名。缺少 `ProductExportQueue`（CS0103），接入任务提交后通过签名检查。传入组织和执行暂停点时出现 CS1503，补齐签名后通过，独立编译有可空注解的 CS8632 提示。这两次只验证接口形状，真实授权行为由下面的集成专项验证。
2. T17 首次在隔离库运行 `Losing_export` 和 `Revocation_after_start|An_export_is_refused` 时，三个场景均在发布商品清单时返回 400。经核对，带资源清单要求每个 API 都声明资源用途，而任务准入仅接受空用途。改用独立的 Jobs 清单登记任务，以工单 34 的执行器检查发起关系。保留 Goods 的同步导出及用途要求。任务仍有准入而实际导出权已失效时，由商品执行入口拒绝生成。
3. T12 [范围比较](../../../../aspnet-core/framework/test/Nexus.Application.Tests/Authorization/ExportScopeTests.cs)先用 Roslyn 独立编译和运行 xUnit 断言。初次缺少 `ExportScope<>`（CS0246），增加主体、租户、操作、资源、用途及行键、列名的包含关系检查后通过。第二轮降级场景的 `Assert.False` 实际为 true，补齐每个单元格的脱敏掩码约束后通过。独立检查有 xUnit 引用版本统一的 CS1701 提示。正式 Framework 工程执行 `ExportScopeTests|FieldReadTests` 通过 11/11。
4. T12 第三轮正式单测编译提示 `RowAuthorization.Project` 缺少 `exportMasks` 参数（CS1739）。补充导出投影的掩码记录，只有实际投影的键才进入字典，包括可见空值。复测上述两类通过 12/12。下载端使用同一投影路径和当前快照取得原列的逐行许可。T17 补充同列在不同组织权限不同、明文降级、授权扩大、其他用户及关系不可用场景，在同一批网关用例中复测。

### 构建与回归

在 `aspnet-core/` 设置 `DOTNET_PROCESSOR_COUNT=2` 并清除 `Audit__RetentionDays`。使用 `dotnet restore Nexus.slnx --disable-parallel -m:1 -p:NuGetAudit=false` 完成依赖还原。正式单测运行 `dotnet test framework/test/Nexus.Application.Tests -m:1 --no-restore --filter 'FullyQualifiedName~ExportScopeTests|FullyQualifiedName~FieldReadTests'`。隔离宿主与依赖构建使用 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1`，增量检查使用 `-p:BuildProjectReferences=false`。保留已有的 PositionApiTests.cs:67 CS8604 提示。

- 同步工单 37 至 `e0892468`，再同步工单 22 至 `b047e7f1`。保留工单 22 对标量、来源和别名的检查，在其统一输出流程中记录原列掩码。重跑上述 Framework 单测，通过 20/20。
- `b047e7f1` 上 IAM 集成工程及依赖完整构建通过，使用 `dotnet vstest modules/iam/test/Nexus.Iam.IntegrationTests/bin/Debug/net10.0/Nexus.Iam.IntegrationTests.dll --TestCaseFilter:'FullyQualifiedName~ExportDownloadTests|FullyQualifiedName~ProductExportTests|FullyQualifiedName~TaskIdentityTests|FullyQualifiedName~IntegrationTests.Architecture'` 通过 14/14，无跳过。复核 5 个异步生成与交付场景、同步导出、原任务身份与 IAM 装配和公开契约。
- [异步交付场景](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Tasks/ExportDownloadTests.cs)中，执行前撤权，恢复资格后仍无文件。通过鉴权后撤权，任务正常结束，下载返回 403。恢复两厂权限后，按任务指定的一厂仍只返回 A、D 两行。原两厂结果少一厂、一厂电话降为脱敏或取消电话导出，旧链接均返回 403。脱敏结果在恢复明文授权后仍保持脱敏。可自行导出全部数据的另一用户使用发起人的链接，或发起人当前项目关系来源停止，均被拒绝，响应不含旧文件内容。
- 同步工单 38 至 `e71f916e`，在 `aspnet-core/` 运行 `dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 通过 176/176，无跳过。未增加项目引用，商品和队列限于 IAM 集成测试，跨宿主调用复用 IAM 决策协议。
- `e71f916e` 上运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~ExportDownloadTests`，重新构建后 5/5 通过，无跳过。检查变更文档目录、相对链接、章节锚点与 Git 空白。未涉及前端，未重复解决方案全量回归。
