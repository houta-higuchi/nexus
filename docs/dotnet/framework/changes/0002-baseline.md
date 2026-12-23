# 0002 冻结 IAM 与宿主兼容基线

## 变更背景

[工单 01](../../../../.scratch/dotnet-framework/issues/01-baseline.md) 要求在提取共享组件前，确认工程结构重构已收口，建立可复验的 IAM 行为对照。

## 变更内容与范围

从本地 main 的合并提交核对解决方案、公开契约、宿主、外部依赖和迁移。补充 IAM 集成测试，通过强制下线响应和公开审计列表核对拒绝与成功各自的唯一事件。更新测试入口和框架文档。

## 影响分析

只变更工单、文档与测试，不增加项目、包、项目引用或 ABP 模块依赖。使用隔离数据库和 Redis，构建并发布四个现有宿主供比对。

## 不涉及范围

不调整生产行为、目录布局、授权与协议、数据模型、迁移或部署。可信内部调用的关联传播由后续工单实施并单独验证。

## 最终实施结果

### 前置核对

- 结构工单 06 至 10 均已验收。核对[输出映射](../../../iam/login/changes/0032-structure-mapperly.md)、[权限](../../../iam/login/changes/0033-structure-permissions.md)、[应用服务](../../../iam/login/changes/0034-structure-services.md)、[项目路径](../../../iam/login/changes/0035-structure-paths.md)、[架构检查](../../../iam/login/changes/0036-structure-checks.md)和[审查修复](../../../iam/login/changes/0037-structure-review.md)。结构集成最终提交 `b067117` 对应的完整回归有 157 项通过，含 15 项浏览器场景，0 失败、0 跳过。
- [main 合并记录](../../../iam/login/changes/0038-structure-main.md)覆盖合并专项 118 项。通过 `git log -1 --format='%H %P' ac45f34` 和 `git diff --stat b067117 ac45f34 -- aspnet-core` 确认结构分支已合入，唯一后端差异为 RecoveryBrowserTests。上述两轮数据来自历史记录。
- 从干净的本地 main `ac45f34` 新建 nexus-framework-integration，移入规格提交 `51ea866` 后得到 `38066fd`。工单使用同一提交的干净工作树 nexus-framework-01。工作树按本次指定的 nexus-framework 名称创建。

### 本次实施与验证

[兼容基线与重跑命令](../../../../aspnet-core/docs/framework/baseline.md)列出 16 个项目、25 条直接引用、23 个管理操作、12 个业务错误码、5 次迁移及四个宿主的部署依赖。修正框架入口的 Bff 项目路径。

- [AdminDevicesTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Sessions/AdminDevicesTests.cs) 已按动作检查事件唯一性。本次保留动作、操作者与目标断言，按响应核对头值唯一且非空、对应事件唯一、requestId 与结果正确。负对照临时用强制下线成功的响应匹配拒绝事件，执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~AdminDevicesTests`，关联 ID 比对按预期失败 1 项。正式专项使用各自的响应。
- .NET SDK 10.0.107 还原和构建解决方案，0 警告、0 错误。逐个发布四个宿主并核对入口 DLL、runtimeconfig.json 目标框架及 deps.json 对应程序集。产物位于工单工作树的 `aspnet-core/obj/baseline/publish/<程序集名>/`。
- 使用 `DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning`，按基线命令执行专项。工单工作树 `aspnet-core/obj/baseline/tests` 的四份 TRX 共 26 项通过，0 失败、0 跳过。应用 3 项、领域 8 项、持久化 2 项、集成工程 13 项。覆盖架构与远程契约、直接授权、强制下线的拒绝与成功审计、授权码与回调、双站点网关、模型快照和空库重复初始化。
- 宿主集成测试通过项目引用启动，使用隔离 PostgreSQL 和 Redis。未运行全量与浏览器回归或直接启动发布目录中的 DLL，按计划由最终验收执行。
