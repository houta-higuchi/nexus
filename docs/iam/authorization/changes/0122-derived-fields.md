# 0122 查询统计与派生字段保护

## 变更背景

按[实施批准](0002-implementation.md)和[工单 22](../../../../.scratch/iam-authorization/issues/22-derived-fields.md)，隐藏或脱敏的原值可能通过查询、分组和派生列泄露。

## 变更内容与范围

扩展通用字段能力与投影。IAM 按角色、用途和字段独立配置筛选、排序和统计。隔离商品列表、角色配置及管理端测试页验证授权变化。

## 不涉及范围

不发布商品，不接入真实业务库，不推断任意公式，不独立披露未经评审的指标。

## 影响分析

沿用角色版本、用途上限、命中分支和执行快照。缺少明确能力、投影映射或安全查询范围时关闭对应路径。不新增跨模块引用。

## 已确认测试边界

依据[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与工单，T12 通过公开字段查询和投影验证能力组合与来源保护，不断言内部表达式。T13 经角色管理 HTTP 与真实 WebGateway 隔离商品接口验证手工参数、跨行差异、授权和撤权。浏览器验证角色、查询控件和列，服务端独立验证。T21 进行受影响工程构建、专项、架构检查与前端类型检查。

## 最终实施结果

已按[查询与派生字段](../field-permission.md#查询与派生字段)实施并通过专项验证。沿用清单既有的 aggregate 同时控制统计和分组。隔离商品列表在同一可重复读事务中按全部可见记录核对能力，查询参数不得扩大范围。只处理模块显式声明的标量、别名和计算来源。未开放额外披露用途，未接触共享数据库。同步工单 30 和 37 后补充只读协议兼容验证及角色模拟。

### 红绿记录

1. 基线 `ad82890`。在 aspnet-core 下设置 `DOTNET_PROCESSOR_COUNT=2`、清除 `Audit__RetentionDays`，以 `dotnet test framework/test/Nexus.Application.Tests -m:1 -p:NuGetAudit=false --filter FullyQualifiedName~FieldReadTests` 执行[字段专项](../../../../aspnet-core/framework/test/Nexus.Application.Tests/Authorization/FieldReadTests.cs)。首轮缺少查询构造参数及 CanQuery（CS1739、CS1061）。补充按行合并的查询许可后加 `--no-restore` 复验 11/11。分别验证隐藏、脱敏与明文，跨组织筛选和排序、统计及分组互不借权，交集可收窄权限。
2. T12 原值来源。字段专项加 `-p:BuildProjectReferences=false` 重用已编译依赖。普通投影首次 3 项失败，隐藏或脱敏时可与销售额一起读到利润，明文模式下仍可用空映射绕过。读取与导出共用明文来源校验后重新编译依赖，14/14 通过。
3. T12 别名与嵌套对象。首轮缺少 aliases（CS1739），改为从保护后标量按路径构造结果，缺失输入映射与原始对象均拒绝。重建字段专项，15/15 通过。
4. T13 [商品网关用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductQueryPermissionTests.cs)。等待重型构建时用 .NET 10 Roslyn 单独编译测试中的 RoleAsync 断言和公开角色 DTO。缺少 Queries、QueryOptions（CS1061），接入角色查询配置后编译通过。后续另以隔离宿主核对实际行为。
5. T13 [角色](../../../../apps/iam-admin/tests/role-features.test.mjs)与[商品](../../../../apps/iam-admin/tests/product-fields.test.mjs)浏览器用例。依赖安装排队期间，用本机 pnpm 缓存的 TypeScript 6.0.3 checkJs 分别检查用例里的 HTTP 样本，缺少 queries（TS2353）与 ProductCardPage（TS2694）。补充后不再报告两项缺失。独立抽查无 Node 类型，出现 TS2591，正式离线安装后用相同样本检查，无上述类型错误。
6. T12 防止通过利润排序间接利用成本。首轮未重建依赖时 CanQuery 不存在（CS1061），重建后确认其缺少 derived 参数（CS1739）。查询与输出共用原始来源校验，要求各来源对本行也有相应查询能力，字段专项 16/16 通过。
7. 同步工单 30 至 `b6ba3731`。原有跨语言只读执行器要求用途的所有字段权限列表为空。为保留只读清单的完整回归并新增查询上限场景，在[同一协议用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/PolicyConformanceTests.cs)传入两种发布配置。对集成工程运行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --no-dependencies -m:1 -p:RunAnalyzers=false`，首轮缺少 readOnlyCards 参数（CS1739）。在隔离夹具提供显式只读清单选项后增量编译通过。生产协议与拒绝规则保持不变，见[执行器边界](../integration.md#iam-用户服务决策)。

### 构建和集成验证

- 初始分支在 aspnet-core 下以 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 -p:NuGetAudit=false` 构建。仅保留原有 `Organizations/PositionApiTests.cs:67` 的 CS8604。对集成 DLL 执行 `dotnet vstest` 筛选 `FullyQualifiedName~ProductQueryPermissionTests`，1/1 通过。第一次仅允许筛选时，最低成本 1000 返回一行，越权排序、汇总、分组和重复参数均为 403。授权后三项均可用，一厂总数 2，成本合计 3000，含空成本分为两组。第二份授权加入二厂后，即使只请求第一页的一行也不能查询全表原值。本人追加查询权限与撤销后的旧请求均被拒绝。
- 同步 `b6ba3731` 后重建框架授权字段专项，17/17 通过。运行 `dotnet test test/Nexus.Architecture.Tests -m:1 -p:NuGetAudit=false`，176/176 通过。包括项目依赖、商品业务方法与受控仓储约束。
- 在 apps/iam-admin 以 Node 24.19.0 和 pnpm 10.33.4 执行 `corepack pnpm install --offline --frozen-lockfile`、`corepack pnpm typecheck`，均通过。以 `corepack pnpm exec node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/product-fields.test.mjs "$PWD"/tests/role-features.test.mjs` 验证浏览器，6/6 通过。浏览器拦截 HTTP 返回相应能力与拒绝状态，覆盖角色选择和冲突重试、逐行展示、导出、查询、汇总、403 后清除以及无条件重读。真实授权链路由独立网关测试验证。
- `b6ba3731` 重建 IAM 集成工程通过，仍只有原有 CS8604。对集成 DLL 执行 `dotnet vstest`，筛选 `FullyQualifiedName~ProductQueryPermissionTests|FullyQualifiedName~PolicyConformanceTests|FullyQualifiedName~ProductFieldTests|FullyQualifiedName~ProductExportTests|FullyQualifiedName~MetadataDiscoveryTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Published_profiles_mask_contacts`，34/34 通过，无跳过。只读清单下网关与协议结果一致。带查询上限时，协议返回 403 且无计划，网关仍可读两行，无统计许可时手工汇总被拒绝。管理端 `corepack pnpm build` 通过。

### 同步角色模拟

同步工单 37 至 `e0892468`，保留其角色编辑、候选基线与并发校验。角色直接保存、预览和提交共用同一组查询许可。仅调整查询能力时，样本记录应显示字段变化。单行解释不替代查询请求的全范围验证。详见[模拟说明](../effective-permissions.md#保存前模拟角色和共享策略)。

- T13 以 .NET 10 Roslyn 单独编译[权限模拟用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/PermissionExplanationTests.cs)中样本前后的 QueryFields 断言与公开 DTO，首次缺少该属性（CS1061），增加本行能力说明后编译通过。以 TypeScript 6.0.3 checkJs 检查[模拟页面用例](../../../../apps/iam-admin/tests/role-simulation.test.mjs)中的响应样本，初次缺少 queryFields（TS2353），接入后检查通过。
- 执行 `uv run --offline --with openapi-spec-validator --with openapi-schema-validator --with pyyaml aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py` 通过。以 OAS30Validator 另行校验查询许可数组与记录级查询说明的有效样本，错误的能力标识和非字符串许可被拒绝。
- 在 `e0892468` 上以 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 重建通过，仍只有既有 CS8604。执行 `dotnet test test/Nexus.Architecture.Tests --no-restore -m:1`，176/176 通过。对集成 DLL 执行 `dotnet vstest` 筛选 `FullyQualifiedName~ProductQueryPermissionTests|FullyQualifiedName~PermissionExplanationTests|FullyQualifiedName~IntegrationTests.Architecture`，8/8 通过。主管成本读取级别不变，仅新增筛选时模拟结果为 changed，实际请求在提交前为 403，按模拟基线提交后为 200。
- 在 apps/iam-admin 重新运行 `corepack pnpm typecheck`、`corepack pnpm exec node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/product-fields.test.mjs "$PWD"/tests/role-features.test.mjs "$PWD"/tests/role-simulation.test.mjs "$PWD"/tests/explanations.test.mjs` 和 `corepack pnpm build`。类型检查与生产构建通过，浏览器 9/9 通过，无跳过，含预览能力回填和改变配置后重新模拟。
- 检查工单、当前文档和变更记录的本地链接、章节锚点、目录与 `git diff --check`。未重复执行解决方案和前端全量回归。
