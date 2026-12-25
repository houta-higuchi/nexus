# 0143 File 存量入口迁移与相容回退

## 变更背景

[工单 43](../../../../.scratch/iam-authorization/issues/43-file-migration.md) 按[批准范围](0002-implementation.md)执行 P9 功能变更。原 File.Access 无法说明具体文件范围，[比对报告](../grant-comparison.md)保留未决项，[批量任务](../task-identity.md#file-批量任务)已独立校验。

## 变更内容与范围

在隔离环境核对存量角色与工作台、上传、读取、批量任务操作。分批在 WebGateway、File 服务切换到已评审的清单和明确的资源范围，验证版本不兼容、撤权和相容回退。更新当前文档及工单。

## 不涉及范围

不操作生产或共享库，不变更 IAM 管理操作，不删除历史或退役相容路径。不代定[暂缓](../../../file/authorization/changes/0002-defer.md)的目录、标签、跨目录写入权限，不开放生产匿名上传，不部署现场网关。

## 影响分析

复用现有 IAM 公开决策、站点会话、任务和清单协议，不引入跨模块实现依赖。File.Access 保留应用准入含义。迁移后无有效版本、资格或可信范围时关闭对应入口。回退保留当前授权和审计。

## 验证边界

沿用[规格的测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与 T19、T20、T21。以真实 WebGateway 请求、目标到达及 File 服务直调检查准入、角色撤销与读写结果，补测隔离比对、批量执行、匿名上传边界和 IAM 审计查询。不覆盖生产切换或未批准的资源继承。运行受影响项目构建、自动化测试和架构检查。

## 最终实施结果

已通过工单范围内验证。沿用[隔离演练与回退步骤](../file-migration.md)，按主体、操作及版本核对旧授权。工作台和传输两批均只在 Testing 环境启用。工作台菜单与入口按当前清单资格返回。File 服务按实际入口复核操作，应用服务阻止仅持旧准入的直接调用，读取按已确认的不可变文件 ID 过滤。沿用工单 41 的批量任务提交和执行证明，任务状态仅向获准的发起人开放。

受暂缓规则约束，传输批次只允许无目录、无标签的新文件与本人上传会话，使用同步完成。尚无批准的资源适配器时，读取保持关闭。隔离测试显式注入有限许可。没有执行实际环境迁移，未修改前端、数据库结构或既有历史记录。

### 测试先行记录

- 比对报告。先在独立编译中重现缺少 CanSwitch。补充逐项核对后，工作台等效通过，文件范围未决拒绝。扩展已有隔离比对，验证撤销、扩大、版本、映射和范围评审。
- 网关。先写工作台回放，用独立请求重现已撤权而工作台仍返回 200，接入当前用户决策后得到 403。部署修订号与路由版本不符仍继续决策的问题，在固定目录版本后得到 503。
- 传输及读取。按网关请求回放上传、批量与直接请求。读取适配器契约先在独立编译中报缺失，增加明确 ID 许可后，通过指定主体、操作和未授权操作的示例检查。
- 任务状态。用实际 File API、测试会话和不可用的 IAM 决策地址回放 GET 任务。未接入时返回 403，预期在尝试当前决策后返回 503。状态查询仍须有明确功能和本人的发起证明。

### 分项验证

- 初始基线 `1d4ea1b`。在 aspnet-core 执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 -p:NuGetAudit=false`，成功，保留 PositionApiTests.cs:67 的既有 CS8604。随后执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter FullyQualifiedName~GrantComparisonTests` 通过 4/4，无跳过。覆盖旧权限、撤权、不可用、已确认收紧、未决范围和扩大，包含 File 与 IAM。
- 首轮工作台回放 `--filter FullyQualifiedName~Reviewed_workbench` 通过 1/1。保留旧 File.Workbench 的用户在清单撤权后收到 403，工作台按钮权限移除。错版本 503，相容版本仍拒绝。IAM 用户查询与原角色变更审计均保留。
- 无数据库的 File 测试宿主接入不可用的决策服务后，任务状态返回 503。直调应用服务仅持已验证的旧准入时拒绝调用。另一次上传回放发现未获准的追加版本请求触发 ABP 默认 ForbidScheme 缺失，返回 500。改用本地化错误码 `Nexus.File:ScopeDenied` 映射 403，复测得到预期状态。
- 合入 `b8e34d9`（工单 21）后，以 `DOTNET_PROCESSOR_COUNT=2`、`-m:1` 构建 IAM 集成工程，含 WebGateway、File API、Worker、IAM API。0 错误，保留既有 CS8604。
- 在该产物上执行 `dotnet vstest modules/iam/test/Nexus.Iam.IntegrationTests/bin/Debug/net10.0/Nexus.Iam.IntegrationTests.dll '--TestCaseFilter:FullyQualifiedName~List_and_both_download_routes|FullyQualifiedName~Transfer_requires_a_current_operation|FullyQualifiedName~IntegrationTests.Architecture'`，7/7 通过，无跳过。传输与读取使用隔离 PostgreSQL、Redis 和磁盘。无明确许可时拒绝，显式许可仅一项时列表总数为 1，两个下载入口都返回目标内容，其他文件和不符的操作头返回 403。回退到 Workbench 后传输关闭，工作台仍可用。再撤销 File.Access 后站点与工作台均拒绝。
- 上传与任务回放先确认 Workbench 未开启传输，再验证 Transfer。普通上传和分片通过，撤权后上传、分片完成、删除任务提交均收到 403，目标到达数不变，直接完成也拒绝。恢复资格后完成分片、提交删除任务和读取任务状态，再去掉状态功能后直连拒绝。Testing 默认匿名拒绝，显式启用后只允许匿名上传与分片，浏览和删除始终 401。
- File 集成工程以 `dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 -p:NuGetAudit=false --filter 'FullyQualifiedName~DiskUploadTests.Anonymous_upload_requires|FullyQualifiedName~DiskUploadTests.Ordinary_upload_publishes'` 构建并通过 3/3，无跳过。生产开启联调选项仍拒绝匿名普通和分片上传。未配置迁移的测试部署可正常上传并保存版本。
- 通用架构初次 158/159。源文件规范检查要求 IFileEntry 接口具备显式访问器，改为三个读取方法，数据来源、范围和检查条件不变。失败项单测复核 1/1。重建 IAM 集成工程及其引用后，`dotnet build test/Nexus.Architecture.Tests --no-dependencies --no-restore -m:1` 成功，`dotnet vstest test/Nexus.Architecture.Tests/bin/Debug/net10.0/Nexus.Architecture.Tests.dll` 通过 159/159，无跳过。另用最终宿主复测旧准入直调被拒、越权追加上传 403。前述 7 项传输与读取专项在访问器改名之前运行。
- 最终 IAM 构建成功，保留同一 CS8604。使用新产物按 `--TestCaseFilter:FullyQualifiedName~FileBatchAuthorizationTests|FullyQualifiedName~Reviewed_workbench` 验证批量任务、失败重试和工作台相容回退，3/3 通过，无跳过。未执行全量或浏览器测试。核对 7 份文档中 115 个相对文件路径。
