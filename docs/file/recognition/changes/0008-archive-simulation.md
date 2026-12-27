# 0008 只读归档预演

## 变更背景

[#354](https://github.com/houta-higuchi/nexus/issues/354) 对应 [Q45、Q46、Q73](../requirements.md)。管理员需要在保存规则触发重算之前检查目录与来源变化。原生直接前置 [#311](https://github.com/houta-higuchi/nexus/issues/311) 已在本地集成 0508564d 通过[范围判重、目录分层和冲突规划](0004-scoped-tags.md)的隔离验证，足够支持合成预演。正式范围许可与目录写入仍未验收。

## 变更内容与范围

File 功能变更。基于现有有序标签匹配与范围分层，计算固定合成清单的目录树、复用、新建、规则来源差异、缺值和冲突。复核时重新核对当前范围、输入和修订。限 File 领域策略、集成测试和现行说明。

## 不涉及范围

不启用审批、规则保存或重算，不写正式目录、标签、规则来源、任务、通知、索引或新存储，不发布 API、页面、清单和授权，不接入实际业务资料或知识库。

## 影响分析

没有新增跨模块依赖。仅受控测试装配提供合成 File Admin 主体、预演许可、固定清单、目录与可披露字段，缺少许可时关闭。按[授权设计](../authorization.md)，旧版应用准入与四用途均不能代替治理权限。拟议 POST /api/file/recognition/simulations 不注册，没有网关、直调应用契约或执行器变更。预演不产生正式批准凭据。

## 验证边界

- 公开领域操作验证路径、去重和旧结果失效，不能证明生产许可有效。
- 隔离 PostgreSQL 及 File 测试宿主验证合成场景、持久化前后差异和远程入口保持关闭。没有线上网关或真实下游调用。
- 构建 File 相关测试工程，回归已有归档和范围标签行为，检查文档链接与目录。

## 最终实施结果

同步本地集成基线 c6ca8451 后保留 #312 识别定义的独立授权与迁移。已实现[预演和重验](../../../../aspnet-core/modules/file/src/Nexus.File.Domain/Archives/DomainServices/ArchiveSimulationManager.cs)。[样本读取接口](../../../../aspnet-core/modules/file/src/Nexus.File.Domain/Archives/Repositories/IArchiveSimulationReader.cs)只在[集成测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Archives/ArchiveSimulationTests.cs)实现。领域服务关闭约定注册。调用方不提交可执行计划，返回值不可交给归档执行器。合成样本以清单 ID 固定数据边界，读取器只对清单内文件和选定标签读取明细，普通上传授权与识别定义授权均不复用。

| 验收 | 隔离范围 |
| --- | --- |
| FR46.1 | 复用 ArchiveMatch.Compute 的全标签匹配和多值约束，指定一个需分层的分类时用 ForScope 原位展开。层名重复、未能确定范围或在其他分类出现范围值时返回 ScopeConflict。缺失和多分类多值分开列出。目录键为根下区分大小写的转义路径，值为已有目录 ID 或空值。按文件去重计匹配，按文件与叶节点去重计来源 |
| FR46.2 | 对比本规则来源，列出新增路径及不再命中的目录 ID。只读检查覆盖新建、复用、原有规则来源、手动来源、任务和操作历史。样本不含知识库，无法推断受影响知识库数量 |
| FR46.3 | 每次操作重读固定清单及当前许可，拒绝空许可或无可用样本。重验比较主体和许可修订、根目录、规则和有序标签、范围映射、文件版本和标签修订、匹配输入、目录及已有规则来源。旧预览不具有批准效力 |
| FR46.4 | 本地构建与 41 项测试通过。GitHub 证据回填另计 |

首次测试数据准备时，手动来源没有提供文件 ID，写入操作记录失败。已按 File 仓储的实际调用补齐文件 ID。隔离测试另启用仅限本库的来源通知订阅，验证准备阶段的两次建关联已产生通知，再比较预演前后 `public` 模式内所有表的完整内容，包括 source_subscription、source_notice、FileTasks 与 FileOperationLogs。另监听本地和分布式事件。

### 本地验证

从 `aspnet-core/` 运行，使用既有 Testcontainers PostgreSQL 16 夹具，未连接共享数据库。

```sh
export DOTNET_PROCESSOR_COUNT=1
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
file=modules/file/test/Nexus.File.IntegrationTests
dotnet restore "$file" -m:1
dotnet build "$file" --no-restore -m:1
dotnet test "$file" --no-build -m:1 --filter 'FullyQualifiedName~ArchiveSimulationTests|FullyQualifiedName~Only_separate_scope_layers_can_plan_a_path'
dotnet test modules/file/test/Nexus.File.Domain.Tests -m:1
```

- Build Verification · File 集成工程及引用构建 0 警告、0 错误。
- Unit Test · File 领域 36 项通过，含有序标签、路径转义、分层冲突与身份判重。
- Integration Test · 新增 4 项和原范围归档回归 1 项通过，均无跳过。清单内 3 个文件匹配 4 条来源，复用 1 个目录，拟建 4 个目录，清单外文件不影响统计。缺值、范围同名和多分类多值均未留下部分路径。已有来源场景仅拟增 1 条和拟移除 1 条，库中内容及通知未变，两个事件监听器未收到事件。
- Integration Test · 同一清单复核通过。层名、规则修订、文件版本、标签或许可修订改变后拒绝复用。读取器超时中止，撤权后不能预演或重验，File 宿主未注册预演服务和读取器，草案路由直调返回 404。
- Static Analysis · 4 份变更文档的 58 个本地链接、目录与 Git 空白检查通过。新代码限 File 领域和测试工程，没有变动生产服务、外部契约、清单、项目引用或迁移。

未验证真实用户与范围许可、完整业务清单、线上审计、网关或知识库。隔离样本只对授予整份样本与影响字段的测试主体开放，未引入生产读取器。现有索引或其他应用资格不授予预演权限。正式审批与写入仍关闭。
