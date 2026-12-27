# 0003 存量标签的受保护历史来源

## 变更背景

[工单 #310](https://github.com/houta-higuchi/nexus/issues/310) 落实[决策 Q29、Q64 和 Q65](../requirements.md)。旧关联没有可证实的贡献者或识别证据，升级后须保留原标签及其人工维护能力。

## 变更内容与范围

File 功能变更。按已确认的 Q64 存储范围在原 File PostgreSQL 内按文件标签关联去重回填受保护历史来源，保存迁移事实、保留撤回历史并阻止自动覆盖。按授权复核意见，旧任务身份或空许可不能撤回保护。没有执行授权的合并在提交前拒绝，受控批量移除须经当前任务委派和逐文件许可复核。提供仅限本地的应用查询边界，缺少独立来源授权时拒绝。仅在隔离库演练，更新 File 迁移、相关标签维护逻辑、测试和当前设计。

## 不涉及范围

不推测历史操作者、工厂、版本或证据，不批量重识别，不启用方案，不接入 AI。未评审的前端来源展示、识别写入、授权清单及对外契约保持关闭。不执行共享库迁移或部署。

## 影响分析

沿用 File 独立迁移宿主、既有事务和授权。旧用户仍经 File 的详情、搜索、目录来源、全量编辑、人工批量维护及普通标签合并入口操作。迁移无新增跨模块依赖，预计有一次扫描与写入成本。须停写并备份，禁止降级丢弃保护记录。新增来源不得经旧准入、任务身份、历史或详情披露。

## 公开验证边界

- Integration Test 通过隔离 PostgreSQL 迁移和约束检查存量普通、分类、停用值、幂等、保护和审计，不能证明生产规模。
- Integration Test 通过宿主 HTTP 和现有任务检查检索、归档、修订、旧响应与拒绝行为，核对批量移除与普通合并的主体、撤回和审计。通过领域服务和队列验证持有任务身份不能任意替换受保护集合，不证明未发布的操作员来源展示或生产授权。
- Integration Test 通过本地应用服务验证来源专用许可、逐值可见、撤权和异常，隔离测试许可不代表 IAM 已接入。
- Static Analysis 核对依赖、本地契约禁远程及文档。Build Verification 构建 .NET 解决方案。

## 最终实施结果

[迁移](../../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations/20261227110000_LegacyTagSources.cs)以原关联 ID 为主键，一次 File 迁移事务内完成建表、回填和保护。排序在同批次范围与识别定义迁移之后。夹具按迁移序列取紧邻前序，避免在缺少新列的结构运行当前宿主。正常重跑由 EF 迁移历史判重，不扫描迁移后创建的关联。来源只保存迁移时的关联和修订事实，人工撤回保留时间和主体。文件物理删除时级联清理。

[本地应用服务](../../../../aspnet-core/modules/file/src/Nexus.File.Application/Recognition/LegacyTagSourceAppService.cs)只返回来源种类和保护状态。授权依赖不可用时拒绝访问，授权通过后仍核对当前文件、版本、修订与确切标签值。服务和契约均关闭远程发布。隔离测试使用模拟授权，未提供生产适配器。

[集成测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/LegacyTagSourceTests.cs)复现了仅凭合并任务类型即可替换无关标签的问题。复验又发现旧兼容路径无需当前授权即可移除和提交合并。现仅允许人工全量保存和已核验当前委派、操作、参数与文件范围的批量移除在事务内标记人工编辑。没有逐文件授权的批量移除保留历史值并登记单项失败。重试再次核验。合并没有执行授权适配器，涉及有效历史源标签时在预约标签、改写规则和任务登记之前拒绝。通用任务队列只传递原操作者。

### 验证

2026-12-27，以 `c6ca8451` 加本单实现为基线，在 `aspnet-core/` 设置 `DOTNET_PROCESSOR_COUNT=2`，使用 `-m:1` 与隔离 Testcontainers PostgreSQL 16。以下共 248 项自动化检查通过，无跳过。

| 验收 | 验证结果 |
| --- | --- |
| FR02.1 | 普通标签、区分大小写的分类值和停用值逐关联回填，旧分类保持无范围。详情、标签修订、搜索与手动及规则目录来源一致，操作历史和任务无新增 |
| FR02.2 | 正常重复迁移无额外回填。仍有源关联的在途合并导致迁移拒绝，文件、任务和历史保持不变，排空后重试成功。旧客户端支持原样保存和按修订修改，旧修订冲突不撤回，新关联不继承旧保护 |
| FR02.3 | 未授权、撤权、依赖不可用、版本与修订过期、回收站、恢复及永久删除均按预期。后台无许可撤回、无关任务替换和原地改写受阻。隔离委派撤权无业务变更，复权重试只撤回所选关联，主体与操作历史一致。实际来源展示、生产授权和新增受控网关路由仍未开放 |
| FR02.4 | `dotnet build Nexus.slnx --no-restore -m:1` 零警告、零错误。File Domain、Application 和 EntityFrameworkCore 测试分别 36、8 和 1 项通过，架构测试 183 项通过 |

File IntegrationTests 使用 `dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1`，按 `FullyQualifiedName` 筛选 `Recognition.`、`ScopedTagMigrationTests`、`Accepted_batch_operations_execute_against_the_selected_file` 和 `Merge_replaces_references_preserving_concurrent_file_edits_and_rejecting_stale_plans`，19 项通过，含本单 9 项。IAM IntegrationTests 的 [FileMigrationTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMigrationTests.cs) 中 `Transfer_requires_a_current_operation_on_each_request_and_never_grants_an_unknown_target` 通过，覆盖既有网关与直调撤权。来源查询无 HTTP 路由，未新增真实 IAM 授权或操作员页面。仅运行受影响专项，未执行全仓回归。

验证后同步 `554992bd` 的独立归档预演，合并测试说明并检查相对链接与补丁格式。该同步未改动迁移，本单未在同步后重跑全解。

## 授权自检与恢复边界

| 入口 | 主体、操作与资源用途 |
| --- | --- |
| File DbMigrator 的 file 命令 | 隔离迁移身份按原关联初始化历史。无用户 API、标签写入及任务登记 |
| GET /api/file/files、GET /api/file/files/{fileId}、GET /api/file/files/{fileId}/sources | 既有 File 用户查询、文件详情、目录来源，均不返回新增的历史标签来源 |
| PUT /api/file/files/{fileId}/tags | 沿用 File 用户全量编辑和修订校验，实际移除的历史关联同事务撤回 |
| POST /api/file/tasks/batch、POST /api/file/tags/{id}/merge/{targetId} | 只在现有用户委派和逐文件授权明确生效时允许批量移除受保护来源。合并没有对应执行授权，存在生效的历史源标签时拒绝。非历史操作沿用原路径 |
| DELETE /api/file/files/{fileId}、POST /api/file/recycle-bin/{fileId}/restore、DELETE /api/file/recycle-bin/{fileId} | 沿用删除、恢复与永久删除权限。清理任务仍按原文件保留策略回收 |
| File 本地应用服务 ILegacyTagSourceAppService.GetAsync | 仅允许经复核的 File 用户，按当前文件、版本和单个标签值独立核验受保护历史来源可见性。不能沿用文件详情许可。无对外路由，无生产授权适配器 |

先停止新写入，排空仍有源关联的合并任务，再停旧节点和 Worker 并备份。迁移检查已被合并占用且仍有文件关联的源标签。存在此类标签时拒绝整个迁移，避免将待转移的关联保护后锁死旧任务。在原版本完成合并，重新停写并备份后再试。已完成或已转空的合并不阻挡迁移。

清单、运行配置、角色和四项现有用途均不变。新用途、发布、网关与前端仍需[独立评审](../authorization.md)。回退前停止写入，保留来源及审计。向下迁移会丢失保护，已阻止。必要时使用同一停写点的数据库和文件备份恢复，不能混用新旧写入节点。
