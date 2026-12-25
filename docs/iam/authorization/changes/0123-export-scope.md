# 0123 独立导出权限

## 变更背景

依据[实施批准](0002-implementation.md)与[工单 23](../../../../.scratch/iam-authorization/issues/23-export-scope.md)，列表读取不能替代导出，导出字段受逐行读取级别限制。

## 变更内容与范围

在通用字段能力中按实际命中的授权独立合并导出许可，IAM 角色功能配置绑定用途与字段。通过隔离商品的网关接口、角色配置与测试页面验证选择器和同步导出内容。

## 不涉及范围

不部署商品模块，不改共享数据，不接入队列及历史结果下载，不实现查询统计和通用派生公式。

## 影响分析

沿用既有角色版本、委派和防提权校验，保留强制策略、组织和项目边界。复用既有模块及用途上限，不增加模块引用和数据表。受控和敏感列缺省关闭。

## 已确认测试边界

按[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，T12 通过公开字段投影验证按记录合并和派生来源限制，不测 ORM 表达式。T09、T13 通过真实 WebGateway、隔离商品及角色管理 HTTP 验证范围、选列、撤权和文件内容。浏览器测试验证页面与接口的交互，不替代服务端验证。T21 运行受影响工程构建、专项、架构测试和类型检查。

## 最终实施结果

基于 `401a9af` 实施，同步集成至 `a5653f9`，已通过专项验证。[当前文档](../field-permission.md#独立导出)给出配置和选列示例。为在同一操作下返回选择器和文件，隔离商品无参数请求继续只导出名称，响应由名称数组调整为带选列、数量与行的 DTO，原查询和共享策略用例同步核对原名称集合。没有生产调用者。

### 红绿记录

1. T12 在 aspnet-core 下执行 `dotnet test framework/test/Nexus.Application.Tests -m:1 --filter FullyQualifiedName~FieldReadTests`。首次缺少导出参数和方法（CS1061）。补充按组织、所有人和项目命中分支独立合并导出许可，3/3 通过。第二轮增加派生来源测试，调用公开投影时缺少 derived 参数（CS1739）。补充原始来源逐项明文和导出检查，7/7 通过。
2. T09、T13 在[网关用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductExportTests.cs)的角色 GET 断言中使用公开 DTO。重型工程排队期间，以 .NET 10 Roslyn 单独编译该断言与 DTO，首次缺少 ExportOptions 和 Exports（CS1061），补充后编译通过。单独编译引用 xunit.assert 有 CS1701 版本统一提示。后续仍用正式工程和隔离网关验证行为。
3. T13 从 iam-admin 根目录以 TypeScript 的 checkJs 检查[角色页](../../../../apps/iam-admin/tests/role-features.test.mjs)与[商品页](../../../../apps/iam-admin/tests/product-fields.test.mjs)浏览器用例中的接口样本。分别缺少 exports（TS2353）、ProductExport（TS2694），补充前端契约并接入配置与选列后两个样本通过。

### 集成与构建验证

- aspnet-core 下设置 `DOTNET_PROCESSOR_COUNT=2`，清除 `Audit__RetentionDays`。执行 `dotnet restore Nexus.slnx -m:1` 及 `dotnet build <工程> --no-restore -m:1`，IAM 集成、架构工程和依赖构建成功。保留已有 `Organizations/PositionApiTests.cs:67` 的 CS8604 警告。
- 同步工单 42 至 `98c8a12` 后首次以 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore -p:BuildProjectReferences=false --filter FullyQualifiedName~ProductExportTests` 执行真实网关专项，1/1 通过。两厂四行只导出一厂 A、D 两行，保留脱敏及空值，跨用途配置返回 400，仅查看、越权列、本人追加许可和撤销后旧选列请求均返回 403。收窄强制条件后只导出 D。
- 同步工单 36 至 `a5653f9` 后重新构建 IAM 集成工程，FieldReadTests 8/8 通过。用 `dotnet vstest` 运行 Nexus.Architecture.Tests，176/176 通过。IAM 集成筛选 `FullyQualifiedName~Detail_edit_and_export|FullyQualifiedName~Shared_changes_reach_both_roles|FullyQualifiedName~Current_membership_changes_rows|FullyQualifiedName~ProductFieldTests|FullyQualifiedName~MetadataDiscoveryTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Published_profiles_mask_contacts`，33/33 通过。覆盖原导出名称、共享条件、项目关系变化与不可用、逐行字段、发布清单、模块装配和资料读写。只使用隔离测试资源。
- apps/iam-admin 根目录以 Node 24.19.0 和 pnpm 10.33.4 执行 `corepack pnpm install --offline --frozen-lockfile`、`corepack pnpm typecheck` 及 `corepack pnpm build`，均通过。浏览器专项首次使用相对路径，在共享进程中启动 Sass 时收到 ERR_INVALID_ARG_VALUE，未执行页面断言。按项目脚本改为绝对路径重新执行。
- 合并后补跑 IAM 集成 `FullyQualifiedName~ProductExportTests|FullyQualifiedName~Explanations_match_gateway_fields`，2/2 通过，与上述 33 项合计 35 项。未运行解决方案全量回归。
- 使用 `corepack pnpm exec node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/product-fields.test.mjs "$PWD"/tests/role-features.test.mjs`，5/5 通过且无跳过。浏览器拦截 HTTP 模拟角色与导出响应，验证版本冲突后的配置、导出选列、403 零文件、重试下载和实际 JSON 内容。真实网关与隔离数据库由上述 IAM 测试单独验证。
- 检查本次 Markdown 本地链接、章节锚点、目录结构和 `git diff --check`。
