# 0143 File 存量入口迁移与相容回退

## 变更背景

[工单 43](../../../../.scratch/iam-authorization/issues/43-file-migration.md) 按[批准范围](0002-implementation.md)执行 P9 功能变更。原 File.Access 无法说明具体文件范围，[比对报告](../grant-comparison.md)保留未决项，[批量任务](../task-identity.md#file-批量任务)已独立校验。

## 变更内容与范围

在隔离环境核对存量角色与工作台、上传、读取、批量任务操作。分批在 WebGateway、File 服务切换到已评审的清单和明确的资源范围，验证版本不兼容、撤权和相容回退。更新当前文档及工单。

## 不涉及范围

不操作生产或共享库，不变更 IAM 管理操作，不删除历史或退役相容路径。不确定[暂缓](../../../file/authorization/changes/0002-defer.md)的目录、标签、跨目录写入权限，不开放生产匿名上传，不部署现场网关。

## 影响分析

复用现有 IAM 公开决策、站点会话、任务和清单协议，不引入跨模块实现依赖。File.Access 保留应用准入含义。迁移后无有效版本、资格或可信范围时关闭对应入口。回退保留当前授权和审计。

## 验证边界

沿用[规格的测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与 T19、T20、T21。以真实 WebGateway 请求、目标到达及 File 服务直调检查准入、角色撤销与读写结果，补测隔离比对、批量执行、匿名上传边界和 IAM 审计查询。不覆盖生产切换或未批准的资源继承。运行受影响项目构建、自动化测试和架构检查。

## 最终实施结果

进行中。

### 测试先行记录

- 比对报告。先在独立编译中重现缺少 CanSwitch。补充逐项核对后，工作台等效通过，文件范围未决拒绝。扩展已有隔离比对，验证撤销、扩大、版本、映射和范围评审。
- 网关。先写工作台回放，用独立请求重现已撤权而工作台仍返回 200，接入当前用户决策后得到 403。部署修订号与路由版本不符仍继续决策的问题，在固定目录版本后得到 503。
- 传输及读取。按网关请求回放上传、批量与直接请求。读取适配器契约先在独立编译中报缺失，增加明确 ID 许可后，通过指定主体、操作和未授权操作的示例检查。
- 任务状态。用实际 File API、测试会话和不可用的 IAM 决策地址回放 GET 任务。未接入时返回 403，预期在尝试当前决策后返回 503。状态查询仍须有明确功能和本人的发起证明。

### 分项验证

- 初始基线 `1d4ea1b`。在 aspnet-core 执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 -p:NuGetAudit=false`，成功，保留 PositionApiTests.cs:67 的既有 CS8604。随后执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter FullyQualifiedName~GrantComparisonTests` 通过 4/4，无跳过。覆盖旧权限、撤权、不可用、已确认收紧、未决范围和扩大，包含 File 与 IAM。
