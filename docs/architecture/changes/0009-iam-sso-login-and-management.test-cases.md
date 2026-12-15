# IAM 真实登录与用户/应用管理（SSO OIDC 授权码） · 测试用例文档

> 使用说明：变更级、可执行的验收用例，由 `test-case-design-agent` 编写，编码前必须经人工确认（Full Gate 5 / Lite 唯一 HITL）。测试类型仅限四类：Unit Test（`TC-U-*`）、Integration Test（`TC-I-*`）、Static Analysis（`TC-SA-*`）、Build Verification（`TC-BV-*`）；正向/负向/边界/回归/一致性只作为覆盖意图标签。本文档的「测试实现映射」与同名 `test-manifest.json` 共同构成**测试实施契约**：Unit/Integration 测试代码与夹具只由 `test-case-impl-agent` 按该映射编写，并只通过 test-evidence runner 执行 red profile；每个步骤的 green 与全部步骤完成后的 final 独立验证由 `test-case-execution-agent` 通过 runner 执行。本文档不得预填执行结果。规则见 [workflow.md](../../../docs/development/workflow.md) 与 [test-evidence README](../../../.claude/workflow/tools/test-evidence/README.md)。

## 头部

- 变更编号：ARCH-CHG-0009
- 变更名称：IAM 真实登录与用户/应用管理（SSO OIDC 授权码）
- 工作流模式：Full
- 所属模块 / Feature：architecture/iam-sso-login-and-management（架构变更）
- 关联需求 / Spec：`docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4（FR-1～FR-10、AC-1～AC-13）；`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md`（AC-S1～AC-S29，Gate 3 已批准）
- 关联功能拆分：`docs/architecture/changes/0009-iam-sso-login-and-management.features.md`（FS-1～FS-12，Gate 2 已批准）
- 关联技术设计：`docs/architecture/changes/0009-iam-sso-login-and-management.md` §6.1～§6.13（Gate 4 已批准）；ADR-0002 `docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md`
- 关联 Plan：`docs/architecture/changes/0009-iam-sso-login-and-management.plan.md`（S-1～S-14）
- 关联变更记录：`docs/architecture/changes/0009-iam-sso-login-and-management.md`
- 测试 manifest：`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`
- 证据目录：`.claude/workflow/evidence/ARCH-CHG-0009/`（运行时创建，不预建）
- 文档状态：已完成
- 审批记录：见 State `.claude/workflow/state/ARCH-CHG-0009/test-cases.state.md`「审批记录」区；该区记录 `manifest_sha256`

## 1. 测试策略与基础设施现状

- 测试目标：证明 ARCH-CHG-0009 的 IAM 后端（配置 fail-fast、密码哈希与 PKCE/JWT 安全原语、SQLite 迁移与幂等种子、真实登录/SSO 会话、OAuth 授权码 + PKCE S256 授权/令牌/用户信息端点、JWT Bearer 校验、登出与即时撤销、用户/应用管理 API）与前端（`apps/sso` 真实登录页、`iam-admin`/`file-admin` 真实 OAuth 接入与 401/登出处理、`iam-admin` 用户/应用管理页面）满足 AC-1～AC-13、AC-S1～AC-S29 与 FS-1～FS-12，且不破坏既有仓库结构、前端业务与历史文档/ADR。
- 四类测试基础设施（只写已核对的事实与实际命令；本代理未执行任何命令）：
  - **Unit Test**：仓库当前 `aspnet-core/` 仅含 `AGENTS.md`，没有可构建解决方案/工程，也没有现成测试框架。Plan S-1 创建 `Nexus.Iam.sln` 与两个测试工程 `.csproj` 骨架（`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj`、`Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`，Gate 4 已批准新增测试工程，采用 xUnit）；S-2 起 `dotnet test` 可用。测试源码由 `test-case-impl-agent` 在 Gate 5 后编写，测试根与产品文件分离。前端三个应用均无单元测试框架（`vendor/vben/` 内测试不属于应用测试），本变更不新增前端单测/E2E 框架。
  - **Integration Test**：后端通过 xUnit + `WebApplicationFactory` + 临时 SQLite 文件（文件型、非内存）在 `Nexus.Iam.IntegrationTests` 编写，需 .NET 8 SDK 与 S-1 工程；不依赖外部服务、RabbitMQ 或 Redis。前端无可用集成/E2E 设施，真实浏览器 UI 交互为 Gate 4 已披露、2026-12-15 人工确认接受的边界（见 §7），非阻塞。
  - **Static Analysis**：前端现有 `corepack pnpm typecheck` 可用（各自应用根目录）；静态检查以现有工具（`python3 -c` 单条 argv、标准库；必要时调用 `git`）承载，不新建脚本/工具文件。后端当前无可运行的 lint/analyzer 配置，静态检查使用 `python3 -c` 做文件/内容/结构和禁止项扫描。文档检查使用 `python3 -c` 做存在性、内容、禁用词与 Markdown 相对链接校验。
  - **Build Verification**：后端 `dotnet build aspnet-core/Nexus.Iam.sln`（S-1 创建解决方案后可用；S-1 red 基线即记录解决方案缺失的失败，不把解决方案存在作为 runner 前置条件）。前端现有 `corepack pnpm build` 与 `corepack pnpm typecheck`（各自应用根目录 `apps/sso`、`apps/iam-admin`、`apps/file-admin`）。三个应用当前均可构建，`dist/` 属 `.gitignore` 且工作区已有基线产物。
  - **.NET 测试结果接入适配器**：test-evidence 已注册 `junit-xml`、`trx`、`exit-code` 三个 adapter（`trx` 由 ARCH-CHG-0010 交付并验证）。本变更 S-2～S-9 的 .NET case profile 使用 `trx` adapter，直接运行 .NET 内置 `dotnet test <测试工程.csproj> --logger "trx;LogFileName=<artifact>.trx" --results-directory {{evidence_dir}}`（cwd 为仓库根 `.`）产出 TRX XML；TRX 由 SDK 原生产出、零额外依赖，不需要测试夹具或 NuGet logger 包。`artifact` 为 `{{evidence_dir}}/` 下的 `.trx` 文件；`trx` adapter 语义见 §3.1 与 [test-evidence README](../../../.claude/workflow/tools/test-evidence/README.md)。
- **四类无法覆盖的验收边界（已接受，非阻塞，详见 §7）**：前端真实浏览器 UI 用户可见行为（AC-S20/AC-S21 的深层链接跳转与真实渲染、AC-S23/AC-S24 页面渲染/点击/表单/确认删除交互、AC-S25/AC-S26/AC-S27 的浏览器端 401 交互与无白屏/无循环的用户可见行为）无法由四类现有测试设施覆盖；2026-12-15 人工确认接受该边界（Gate 4 已披露，Gate 5 前再次确认）。已映射用例覆盖其后端语义（Integration）、静态源码/构建产物检查（Static Analysis）与 typecheck/build 正确性（Build Verification），不新增前端单测/E2E 框架；该缺口如实记录但不作为 `needs_input` 阻塞项。上一轮识别的 Gate 5 工具链缺陷（指纹覆盖要求磁盘存在、混合 manifest 中 checks-only 空指纹被拦截）与 JUnit 夹具可行性问题已由 ARCH-CHG-0010 与人工裁决关闭（见 §7、§8）。
- 明确不引入：新测试框架、新依赖、新工程脚手架、新脚本入口（除已在上游批准的 S-1 两个测试工程 `.csproj` 外）；不引入 JUnit 转换夹具或 NuGet logger 包；不引入前端单测/E2E 框架；不修改 `vendor/`。
- 执行责任：
  - `test-case-design-agent`：只设计四类用例、测试实现映射与 test-manifest，不执行命令。
  - `test-case-impl-agent`：Unit/Integration cases 的测试代码与夹具的唯一写入者；按映射写测试/夹具并只通过 runner 执行本步骤已批准的 red profile。Integration checks / Static Analysis / Build Verification 不写测试文件，只通过 runner 执行本步骤已批准的 red 基线 profile；不直接运行测试命令或自报 PASS。
  - `test-case-execution-agent`：只通过 runner 执行本步骤 green profile 与全部完成后的 final 独立验证；不执行红测、不直接运行测试命令。
  - `dotnet-agent` / `vue-agent` / `python-agent`：只写产品文件，不写、不改、不执行测试作为正式证据。
- 测试指纹与证据策略：runner 在每次运行前后计算测试文件/夹具 SHA-256；reducer 生成确定性 `evidence-summary.json`，并核对 red/green/final 指纹、required 覆盖、artifact 哈希与最终性。`fingerprints.include` 覆盖两个测试根下全部 `.cs`（如 `aspnet-core/modules/iam/test/Nexus.Iam.Tests/**/*.cs`、`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/**/*.cs`，含 `Support/*.cs` 测试辅助类；不含 S-1 产品所有的 `.csproj`）。checks-only 步骤没有测试文件，所有指纹字段统一记 `N/A`。缺失 summary/指纹（有 cases 时）即 `BLOCKED`，不一致即 `FAIL`。

## 2. 验收追踪矩阵

| 验收标准 / 来源 | FS | 设计 / Spec 依据 | Plan 步骤 | 测试用例 |
| --- | --- | --- | --- | --- |
| AC-1（FR-1、FR-10） | FS-1、FS-8 | 设计 §6.1/§6.2/§6.3/§6.6；Spec AC-S1、AC-S2、AC-S19 | S-1、S-2、S-3 | TC-SA-1、TC-SA-2、TC-BV-1、TC-U-2、TC-U-3、TC-I-1、TC-I-2、TC-I-3、TC-I-4 |
| AC-2（FR-1、FR-10） | FS-2、FS-7、FS-8 | 设计 §6.3/§6.6/§6.11；Spec AC-S2、AC-S19、AC-S28 | S-2、S-3 | TC-U-1、TC-U-2、TC-I-3、TC-I-4、TC-SA-1、TC-SA-2 |
| AC-3（FR-2、FR-3、FR-7） | FS-3、FS-4、FS-5、FS-9 | 设计 §6.1/§6.4/§6.7；Spec AC-S7、AC-S11、AC-S12、AC-S13、AC-S20 | S-4、S-5、S-6、S-10、S-11、S-12 | TC-U-6、TC-U-8、TC-I-5、TC-I-9、TC-I-10、TC-I-12、TC-I-15、TC-SA-6、TC-SA-7、TC-SA-8、TC-BV-2～TC-BV-7 |
| AC-4（FR-3） | FS-5、FS-6、FS-9 | 设计 §6.4/§6.7；Spec AC-S7、AC-S14、AC-S21 | S-5、S-6、S-7、S-9、S-12 | TC-U-6、TC-I-10、TC-I-12、TC-I-17、TC-I-19、TC-I-29、TC-SA-8、TC-BV-6、TC-BV-7 |
| AC-5（FR-2、FR-5） | FS-2、FS-3 | 设计 §6.4/§6.5/§6.8；Spec AC-S5、AC-S6、AC-S8、AC-S19 | S-2、S-4、S-8、S-10 | TC-U-1、TC-U-4、TC-U-11、TC-I-6、TC-I-7、TC-I-23、TC-SA-6 |
| AC-6（FR-5） | FS-2、FS-6、FS-10 | 设计 §6.3/§6.5；Spec AC-S3、AC-S4、AC-S5、AC-S6、AC-S23 | S-8、S-13 | TC-U-4、TC-I-21、TC-I-22、TC-I-23、TC-I-24、TC-SA-9、TC-BV-8、TC-BV-9 |
| AC-7（FR-6） | FS-7、FS-10 | 设计 §6.5/§6.6；Spec AC-S17、AC-S18、AC-S24 | S-9、S-13 | TC-U-4、TC-I-26、TC-I-27、TC-I-28、TC-I-29、TC-SA-5、TC-SA-9、TC-BV-8、TC-BV-9 |
| AC-8（FR-3、FR-4） | FS-4、FS-5 | 设计 §6.4/§6.6；Spec AC-S9、AC-S10、AC-S12 | S-2、S-5、S-9 | TC-U-3、TC-U-5、TC-I-11、TC-I-29、TC-SA-5 |
| AC-9（FR-3、FR-8） | FS-5、FS-6 | 设计 §6.4/§6.8；Spec AC-S12、AC-S13、AC-S14、AC-S15、AC-S16 | S-2、S-6、S-7、S-8 | TC-U-9、TC-U-10、TC-I-13、TC-I-16、TC-I-18、TC-I-24 |
| AC-10（FR-5、FR-6、FR-9） | FS-6、FS-7、FS-10 | 设计 §6.4/§6.5；Spec AC-S15、AC-S16、AC-S23、AC-S24 | S-6、S-8、S-9、S-13 | TC-U-9、TC-I-16、TC-I-21、TC-I-25、TC-I-28、TC-SA-9 |
| AC-11（FR-3、FR-8） | FS-5、FS-9、FS-11 | 设计 §6.1/§6.4/§6.7/§6.8；Spec AC-S14、AC-S26、AC-S27 | S-6、S-7、S-11、S-12 | TC-I-17、TC-I-18、TC-I-19、TC-I-20、TC-SA-7、TC-SA-8 |
| AC-12（FR-7） | FS-1、FS-9、FS-10、FS-11 | 设计 §6.2/§6.7；Spec AC-S1、AC-S12、AC-S20～AC-S27 | S-1、S-10、S-11、S-12、S-13 | TC-BV-1、TC-BV-2、TC-BV-3、TC-BV-4、TC-BV-5、TC-BV-6、TC-BV-7、TC-BV-8、TC-BV-9、TC-SA-6、TC-SA-7、TC-SA-8、TC-SA-9 |
| AC-13（FR-7、FR-10） | FS-12 | 设计 §6.10；Spec AC-S28、AC-S29；变更记录 §6.10 | S-14 | TC-SA-10 |
| FS-1（配置/骨架） | FS-1 | 设计 §6.2/§6.3/§6.6；Spec AC-S1、AC-S2、AC-S28 | S-1、S-2 | TC-SA-1、TC-SA-2、TC-SA-3、TC-BV-1、TC-U-2、TC-I-1、TC-I-2、TC-I-3、TC-I-4 |
| FS-2（用户与生命周期） | FS-2 | 设计 §6.3/§6.5；Spec AC-S3、AC-S4、AC-S5、AC-S6、AC-S23 | S-2、S-3、S-4、S-8、S-13 | TC-U-1、TC-U-4、TC-U-10、TC-U-11、TC-I-3、TC-I-6、TC-I-14、TC-I-21、TC-I-22、TC-I-23、TC-I-24、TC-I-25、TC-SA-9 |
| FS-3（登录与 SSO 会话） | FS-3 | 设计 §6.1/§6.4/§6.8；Spec AC-S7、AC-S8、AC-S19 | S-4、S-10 | TC-U-4、TC-U-6、TC-U-11、TC-I-5、TC-I-6、TC-I-7、TC-I-8、TC-I-9、TC-I-10、TC-SA-6 |
| FS-4（客户端与白名单） | FS-4 | 设计 §6.4/§6.6；Spec AC-S9、AC-S10 | S-2、S-5、S-9 | TC-U-3、TC-U-5、TC-I-9、TC-I-10、TC-I-11、TC-I-29、TC-SA-5 |
| FS-5（授权码与令牌） | FS-5 | 设计 §6.4；Spec AC-S10、AC-S11、AC-S12、AC-S13、AC-S14 | S-2、S-5、S-6、S-7、S-9 | TC-U-6、TC-U-7、TC-U-8、TC-U-9、TC-U-10、TC-I-9、TC-I-10、TC-I-11、TC-I-12、TC-I-13、TC-I-14、TC-I-15、TC-I-16、TC-I-17、TC-I-18、TC-I-19、TC-I-20、TC-I-29、TC-SA-4 |
| FS-6（Bearer 校验与用户信息） | FS-6 | 设计 §6.4/§6.5；Spec AC-S13、AC-S14、AC-S15、AC-S16 | S-6、S-7、S-8、S-9 | TC-U-9、TC-U-10、TC-I-14、TC-I-16、TC-I-17、TC-I-19、TC-I-25、TC-I-28、TC-SA-7、TC-SA-8、TC-SA-9 |
| FS-7（应用管理） | FS-7 | 设计 §6.5；Spec AC-S17、AC-S18、AC-S24 | S-3、S-9、S-13 | TC-U-4、TC-I-26、TC-I-27、TC-I-28、TC-I-29、TC-SA-5、TC-SA-9 |
| FS-8（初始化与默认数据） | FS-8 | 设计 §6.3/§6.6/§6.11；Spec AC-S2、AC-S19 | S-1、S-2、S-3 | TC-U-2、TC-U-3、TC-I-1、TC-I-2、TC-I-3、TC-I-4、TC-SA-2、TC-SA-3 |
| FS-9（SSO 登录页与前端认证） | FS-9 | 设计 §6.1/§6.7；Spec AC-S20、AC-S21、AC-S22 | S-10、S-11、S-12 | TC-SA-6、TC-SA-7、TC-SA-8、TC-BV-2、TC-BV-3、TC-BV-4、TC-BV-5、TC-BV-6、TC-BV-7、TC-I-9、TC-I-10、TC-I-12、TC-I-15 |
| FS-10（管理页面） | FS-10 | 设计 §6.5/§6.6/§6.7；Spec AC-S23、AC-S24、AC-S25 | S-13 | TC-I-21、TC-I-22、TC-I-23、TC-I-24、TC-I-25、TC-I-26、TC-I-27、TC-I-28、TC-SA-9、TC-BV-8、TC-BV-9 |
| FS-11（登出、401 与重新认证） | FS-11 | 设计 §6.4/§6.7/§6.8；Spec AC-S25、AC-S26、AC-S27 | S-11、S-12、S-6、S-7 | TC-I-17、TC-I-18、TC-I-19、TC-I-20、TC-SA-7、TC-SA-8、TC-BV-4、TC-BV-5、TC-BV-6、TC-BV-7、TC-BV-8、TC-BV-9 |
| FS-12（文档与配置说明） | FS-12 | 设计 §6.6/§6.9/§6.10；Spec AC-S28、AC-S29 | S-2、S-10～S-14 | TC-U-2、TC-SA-2、TC-SA-3、TC-SA-6、TC-SA-7、TC-SA-8、TC-SA-10 |

> 说明：行为验收（AC-3～AC-11、AC-S3～AC-S27 的后端/API 语义）由 Unit Test 与 Integration Test（均为 `cases[]`，本变更 .NET 使用 `trx` adapter）覆盖；静态验收（工程结构、密钥/配置分离、无 mock 残留、禁用扩展、文档一致性）由 Static Analysis 覆盖；可构建步骤由 Build Verification 覆盖。AC-S20/AC-S21/AC-S23～AC-S27 中的「真实浏览器用户可见行为」无法由四类现有设施覆盖，已映射的用例仅覆盖其后端语义、静态源码/构建产物与类型/构建正确性，该缺口为 2026-12-15 人工确认接受的边界（非阻塞，见 §7）。

## 3. 测试实现映射（测试实施契约）

测试文件、测试夹具与测试根由本节约束；产品文件仍由 Plan 约束，二者必须分离。Gate 5 同时确认本文档与本节映射。

| Plan 步骤 | 栈 | 覆盖类型 | 测试根 / 测试文件 / 夹具（Unit/Integration cases） | 覆盖 TC | red profile | green profile | final profile | adapter / artifact | 预期（red→green→final） | 回归与意图 | runner 指纹范围 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| S-1 | dotnet / code | Build Verification（check） | N/A | TC-BV-1 | `red:S-1:bv` | `green:S-1:bv` | `final:S-1:bv` | `exit-code` / `red-S-1-bv.log`、`green-S-1-bv.log`、`final-S-1-bv.log` | fail→pass→pass | regression / consistency | N/A |
| S-1 | dotnet / code | Static Analysis（check） | N/A | TC-SA-1、TC-SA-2 | `red:S-1:sa1`、`red:S-1:sa2` | `green:S-1:sa1`、`green:S-1:sa2` | `final:S-1:sa1`、`final:S-1:sa2` | `exit-code` / `red-S-1-sa1.log`、`red-S-1-sa2.log` 等同名阶段日志 | fail→pass→pass | consistency / boundary | N/A |
| S-2 | dotnet / code | Unit Test | `aspnet-core/modules/iam/test/Nexus.Iam.Tests` / `Security/PasswordHasherTests.cs`、`Configuration/IamOptionsValidatorTests.cs`、`Configuration/OAuthOptionsValidationTests.cs`、`Validation/InputValidatorTests.cs`、`Validation/RedirectReturnToValidatorTests.cs`、`Security/PkceAndRandomTests.cs`、`Security/AtHashAndHashHelperTests.cs`、`Security/JwtTokenServiceTests.cs`、`Security/JwtTokenValidatorTests.cs`、`Security/RevocationAndTokenVersionTests.cs`、`Security/LoginFailureMessageTests.cs` | TC-U-1～TC-U-11 | `red:S-2:unit` | `green:S-2:unit` | `final:S-2:unit` | `trx` / `red-S-2-unit.trx`、`green-S-2-unit.trx`、`final-S-2-unit.trx` | fail→pass→pass | functional / negative / boundary | SHA-256（测试根 `.cs`） |
| S-2 | dotnet / code | Integration Test（case） | `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests` / `Host/StartupConfigurationTests.cs` / `Support/IamTestHost.cs`、`Support/AuthFlowHelper.cs`、`Support/TestDataFactory.cs` | TC-I-1、TC-I-2 | `red:S-2:int` | `green:S-2:int` | `final:S-2:int` | `trx` / `red-S-2-int.trx`、`green-S-2-int.trx`、`final-S-2-int.trx` | TC-I-1 fail→pass→pass；TC-I-2 PASS（回归）→pass→pass | functional / regression | SHA-256（测试根 `.cs`） |
| S-2 | dotnet / code | Static Analysis（check） | N/A | TC-SA-3 | `red:S-2:sa3` | `green:S-2:sa3` | `final:S-2:sa3` | `exit-code` / `red-S-2-sa3.log` 等 | fail→pass→pass | consistency | N/A |
| S-3 | dotnet / code | Integration Test（case） | `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests` / `Seed/SeedIdempotencyTests.cs` / `Support/IamTestHost.cs`、`Support/TestDataFactory.cs` | TC-I-3、TC-I-4 | `red:S-3:int` | `green:S-3:int` | `final:S-3:int` | `trx` / `red-S-3-int.trx` 等 | fail→pass→pass | functional / regression / boundary | SHA-256（测试根 `.cs`） |
| S-4 | dotnet / code | Integration Test（case） | `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests` / `Auth/LoginSessionTests.cs`、`Auth/LoginReturnToTests.cs` / `Support/IamTestHost.cs`、`Support/AuthFlowHelper.cs`、`Support/TestDataFactory.cs` | TC-I-5～TC-I-8 | `red:S-4:int` | `green:S-4:int` | `final:S-4:int` | `trx` / `red-S-4-int.trx` 等 | fail→pass→pass | functional / negative / boundary | SHA-256（测试根 `.cs`） |
| S-5 | dotnet / code | Integration Test（case） | `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests` / `OAuth/AuthorizeEndpointTests.cs` / `Support/IamTestHost.cs`、`Support/AuthFlowHelper.cs`、`Support/TestDataFactory.cs` | TC-I-9～TC-I-11 | `red:S-5:int` | `green:S-5:int` | `final:S-5:int` | `trx` / `red-S-5-int.trx` 等 | fail→pass→pass | functional / negative / boundary | SHA-256（测试根 `.cs`） |
| S-6 | dotnet / code | Integration Test（case） | `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests` / `OAuth/TokenEndpointTests.cs`、`OAuth/UserInfoBearerTests.cs` / `Support/IamTestHost.cs`、`Support/AuthFlowHelper.cs`、`Support/TestDataFactory.cs` | TC-I-12～TC-I-17 | `red:S-6:int` | `green:S-6:int` | `final:S-6:int` | `trx` / `red-S-6-int.trx` 等 | fail→pass→pass | functional / negative / boundary / regression | SHA-256（测试根 `.cs`） |
| S-6 | dotnet / code | Static Analysis（check） | N/A | TC-SA-4 | `red:S-6:sa4` | `green:S-6:sa4` | `final:S-6:sa4` | `exit-code` / `red-S-6-sa4.log` 等 | fail→pass→pass | consistency / negative | N/A |
| S-7 | dotnet / code | Integration Test（case） | `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests` / `Auth/LogoutRevocationTests.cs` / `Support/IamTestHost.cs`、`Support/AuthFlowHelper.cs`、`Support/TestDataFactory.cs` | TC-I-18～TC-I-20 | `red:S-7:int` | `green:S-7:int` | `final:S-7:int` | `trx` / `red-S-7-int.trx` 等 | fail→pass→pass | functional / negative / regression | SHA-256（测试根 `.cs`） |
| S-8 | dotnet / code | Integration Test（case） | `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests` / `Users/UsersApiTests.cs` / `Support/IamTestHost.cs`、`Support/AuthFlowHelper.cs`、`Support/TestDataFactory.cs` | TC-I-21～TC-I-25 | `red:S-8:int` | `green:S-8:int` | `final:S-8:int` | `trx` / `red-S-8-int.trx` 等 | fail→pass→pass | functional / negative / boundary / regression | SHA-256（测试根 `.cs`） |
| S-9 | dotnet / code | Integration Test（case） | `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests` / `Apps/AppsApiTests.cs` / `Support/IamTestHost.cs`、`Support/AuthFlowHelper.cs`、`Support/TestDataFactory.cs` | TC-I-26～TC-I-29 | `red:S-9:int` | `green:S-9:int` | `final:S-9:int` | `trx` / `red-S-9-int.trx` 等 | fail→pass→pass | functional / negative / regression / consistency | SHA-256（测试根 `.cs`） |
| S-9 | dotnet / code | Static Analysis（check） | N/A | TC-SA-5 | `red:S-9:sa5` | `green:S-9:sa5` | `final:S-9:sa5` | `exit-code` / `red-S-9-sa5.log` 等 | fail→pass→pass | consistency / negative | N/A |
| S-10 | vue / code | Static Analysis（check） | N/A | TC-SA-6 | `red:S-10:sa6` | `green:S-10:sa6` | `final:S-10:sa6` | `exit-code` / `red-S-10-sa6.log` 等 | fail→pass→pass | consistency / negative | N/A |
| S-10 | vue / code | Build Verification（check） | N/A | TC-BV-2、TC-BV-3 | `red:S-10:bv-typecheck`、`red:S-10:bv-build` | `green:S-10:bv-typecheck`、`green:S-10:bv-build` | `final:S-10:bv-typecheck`、`final:S-10:bv-build` | `exit-code` / `red-S-10-bv-typecheck.log`、`red-S-10-bv-build.log` 等 | TC-BV-2 PASS（回归）→pass→pass；TC-BV-3 PASS（回归）→pass→pass | regression | N/A |
| S-11 | vue / code | Static Analysis（check） | N/A | TC-SA-7 | `red:S-11:sa7` | `green:S-11:sa7` | `final:S-11:sa7` | `exit-code` / `red-S-11-sa7.log` 等 | fail→pass→pass | consistency / negative | N/A |
| S-11 | vue / code | Build Verification（check） | N/A | TC-BV-4、TC-BV-5 | `red:S-11:bv-typecheck`、`red:S-11:bv-build` | `green:S-11:bv-typecheck`、`green:S-11:bv-build` | `final:S-11:bv-typecheck`、`final:S-11:bv-build` | `exit-code` / `red-S-11-bv-typecheck.log`、`red-S-11-bv-build.log` 等 | PASS（回归）→pass→pass | regression | N/A |
| S-12 | vue / code | Static Analysis（check） | N/A | TC-SA-8 | `red:S-12:sa8` | `green:S-12:sa8` | `final:S-12:sa8` | `exit-code` / `red-S-12-sa8.log` 等 | fail→pass→pass | consistency / negative | N/A |
| S-12 | vue / code | Build Verification（check） | N/A | TC-BV-6、TC-BV-7 | `red:S-12:bv-typecheck`、`red:S-12:bv-build` | `green:S-12:bv-typecheck`、`green:S-12:bv-build` | `final:S-12:bv-typecheck`、`final:S-12:bv-build` | `exit-code` / `red-S-12-bv-typecheck.log`、`red-S-12-bv-build.log` 等 | PASS（回归）→pass→pass | regression | N/A |
| S-13 | vue / code | Static Analysis（check） | N/A | TC-SA-9 | `red:S-13:sa9` | `green:S-13:sa9` | `final:S-13:sa9` | `exit-code` / `red-S-13-sa9.log` 等 | fail→pass→pass | consistency / functional | N/A |
| S-13 | vue / code | Build Verification（check） | N/A | TC-BV-8、TC-BV-9 | `red:S-13:bv-typecheck`、`red:S-13:bv-build` | `green:S-13:bv-typecheck`、`green:S-13:bv-build` | `final:S-13:bv-typecheck`、`final:S-13:bv-build` | `exit-code` / `red-S-13-bv-typecheck.log`、`red-S-13-bv-build.log` 等 | PASS（回归）→pass→pass | regression | N/A |
| S-14 | docs | Static Analysis（check） | N/A | TC-SA-10 | `red:S-14:sa10` | `green:S-14:sa10` | `final:S-14:sa10` | `exit-code` / `red-S-14-sa10.log` 等 | fail→pass→pass | consistency | N/A |

映射规则：

- 每个 Plan 步骤至少映射一个四类 TC 并至少有一行；每个步骤都有 red 与 green profile，所有 required TC 均被 final profile 覆盖。S-1 为 checks-only（无测试源码，指纹 `N/A`）；S-2～S-9 为 Unit/Integration cases + 可选 Static Analysis；S-10～S-13 为前端 Static Analysis + Build Verification；S-14（docs）为 Static Analysis。
- 行为验收只由 Unit Test 与 Integration Test（`cases[]`，adapter 为 `junit-xml` 或 `trx`；本变更 .NET 使用 `trx`）覆盖；没有 `integration` 类型的 `checks[]` 项（后端集成行为全部由 `Nexus.Iam.IntegrationTests` xUnit case 覆盖）。静态验收由 `TC-SA-*` 覆盖；可构建步骤由 `TC-BV-*` 覆盖。
- `cases[]` 只承载 `unit` / `integration` 测试代码结果，测试文件与夹具全部位于 Plan 测试根内（`aspnet-core/modules/iam/test/Nexus.Iam.Tests/**`、`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/**` 除 `.csproj` 外），与 Plan 产品文件无重叠，不位于 `vendor/`、`node_modules/`、构建产物或未批准目录。
- 新增测试基础设施仅限 Gate 4 已批准的 S-1 两个测试工程 `.csproj`（产品步骤创建）；不新增测试框架、NuGet 包、JUnit 转换夹具、前端依赖或脚本入口。
- 测试指纹覆盖每个 case 的 `test_file` 与测试辅助 `.cs` 文件：`fingerprints.include` 匹配两个测试根下全部 `.cs`（如 `aspnet-core/modules/iam/test/Nexus.Iam.Tests/**/*.cs`、`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/**/*.cs`），不包含 `.csproj`；checks-only manifest 无测试文件时记 `N/A`。
- 表中 profile、adapter、artifact、cwd 与 argv 与 test-manifest 完全一致；具体命令只在 manifest 中维护，避免文档与机器契约漂移。前端构建命令在应用根目录执行（cwd 分别为 `apps/sso`、`apps/iam-admin`、`apps/file-admin`），其余命令 cwd 为仓库根 `.`。

### 3.1 Test Manifest 与运行 Profile

- manifest 路径：`docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json`；Schema：`.claude/workflow/schemas/test-manifest.schema.json`。
- 生成流程：设计代理写文档与 manifest（`source.test_cases_sha256: null`）→ Skill 执行 `manifest.py freeze` 写入文档哈希 → `manifest.py lint` → `manifest.py hash` 得到 `manifest_sha256` → 写入 `test-cases.state.md` 审批记录 → Gate 5 一并批准。ARCH-CHG-0010 已修复 Gate 5 前指纹覆盖死锁与混合 manifest 中 checks-only profile 空指纹问题，并交付 `trx` adapter；上一轮阻塞项已全部关闭，Skill 可按上述流程执行 freeze/lint/hash 并进入 Gate 5 批准。
- 运行入口：`runner.py` 只执行 manifest 中已批准 profile，使用 `argv` 数组、`shell=False`、显式 cwd 与超时；每次运行先写 `running` 结果快照，结束后原子替换为 `complete / aborted / runner_error`。
- 汇总入口：`reducer.py` 校验 manifest/批准哈希、argv/cwd、required ID、预期状态、指纹、artifact、最终性与 retry 规则，生成确定性 `evidence-summary.json`；不得手改 summary/result。
- 类型、adapter 与 expected 约束：
  - cases（11 个 unit + 29 个 integration = 40）：`kind ∈ {unit, integration}`，本变更 .NET cases 使用 adapter `trx`（另一已注册 adapter 为 `junit-xml`，本变更不使用）；除 `TC-I-2`（回归特征化，`expected.red = pass`）外均为新行为 `expected.red = fail`；所有 cases `green = final = pass`。
  - checks（10 个 static_analysis + 9 个 build_verification = 19）：adapter `exit-code`，一个 profile 恰好一个 check；S-1 的 `TC-SA-1`、`TC-SA-2`、`TC-BV-1` 及 S-2～S-14 全部 `TC-SA-*` 为 `expected.red = fail`；前端 `TC-BV-2`～`TC-BV-9` 为回归基线 `expected.red = pass`；所有 checks `green = final = pass`。
  - 同一 profile 的 `required_ids` 属于同一种 `kind`；`junit-xml` 与 `trx` 只引用 cases，`exit-code` 必须且只能引用一个 check。共 84 个 profile（28 组 × red/green/final，其中 S-1/S-6/S-9/S-10/S-11/S-12/S-13 含多组）；其中 27 个为 `trx`（S-2～S-9 的 unit/int profiles）、57 个为 `exit-code`。
- **.NET 测试执行与 TRX 证据**（`trx` adapter 由 ARCH-CHG-0010 交付并验证）：
  - 每个 S-2～S-9 的 `trx` profile 的 argv 为 `["dotnet", "test", "<对应测试工程 csproj>", "--logger", "trx;LogFileName=<artifact>.trx", "--results-directory", "{{evidence_dir}}"]`，cwd 为仓库根 `.`；`artifact` 为 `{{evidence_dir}}/<artifact>.trx`（主 artifact）。runner 通过 `dotnet test` 原生产出 TRX，不经过任何测试夹具或转换脚本，无额外 NuGet 依赖。
  - `trx` adapter 证据语义：解析 TRX `TestRun`/`UnitTestResult`（`Passed`→passed；`NotExecuted`/`Inconclusive`/`Pending`→skipped；其余→failed），selector 依次尝试 `testName`、`className::methodName`、`className.methodName`、`className#methodName`、方法名；提供 `required_ids` 时只上报该 profile 的 case，匹配到其他 manifest case 的结果忽略，未知 selector 记为 issue 使 profile 无效。若 TRX 主 artifact 不存在且 `required_ids` 非空且 `dotnet test` 退出码非零（例如编译失败或测试宿主启动失败），adapter 为每个 required case 合成 `failed` 结果（带 `note` 与 `failure_digest`），runner 并在 artifact 路径写入说明性占位文件纳入哈希，因此新行为红测编译失败可判 `RED_OK`，同一步骤 green/final 出现同样编译失败判 `FAIL` 而非 `BLOCKED`；若 TRX 缺失但退出码为 0 或无 `required_ids`，adapter 抛错并记为 `BLOCKED`。详见 [test-evidence README](../../../.claude/workflow/tools/test-evidence/README.md)。
  - 所有后端 case 在各自测试文件中以单个 `[Fact]` 方法实现（不使用 `[Theory]`），方法名全局唯一（与 selector 完全一致），以保证 `trx` selector 与 manifest case 1:1 映射、无重复重试。
- **运行 Profile 清单**（与 manifest 一致，共 84 个，artifact 均在 `{{evidence_dir}}` 内）：
  - S-1：`red/green/final:S-1:sa1`（TC-SA-1）、`red/green/final:S-1:sa2`（TC-SA-2）、`red/green/final:S-1:bv`（TC-BV-1）。
  - S-2：`red/green/final:S-2:unit`（TC-U-1～TC-U-11，trx）、`red/green/final:S-2:int`（TC-I-1、TC-I-2，trx）、`red/green/final:S-2:sa3`（TC-SA-3）。
  - S-3：`red/green/final:S-3:int`（TC-I-3、TC-I-4）。
  - S-4：`red/green/final:S-4:int`（TC-I-5～TC-I-8）。
  - S-5：`red/green/final:S-5:int`（TC-I-9～TC-I-11）。
  - S-6：`red/green/final:S-6:int`（TC-I-12～TC-I-17）、`red/green/final:S-6:sa4`（TC-SA-4）。
  - S-7：`red/green/final:S-7:int`（TC-I-18～TC-I-20）。
  - S-8：`red/green/final:S-8:int`（TC-I-21～TC-I-25）。
  - S-9：`red/green/final:S-9:int`（TC-I-26～TC-I-29）、`red/green/final:S-9:sa5`（TC-SA-5）。
  - S-10：`red/green/final:S-10:sa6`（TC-SA-6）、`red/green/final:S-10:bv-typecheck`（TC-BV-2）、`red/green/final:S-10:bv-build`（TC-BV-3）。
  - S-11：`red/green/final:S-11:sa7`（TC-SA-7）、`red/green/final:S-11:bv-typecheck`（TC-BV-4）、`red/green/final:S-11:bv-build`（TC-BV-5）。
  - S-12：`red/green/final:S-12:sa8`（TC-SA-8）、`red/green/final:S-12:bv-typecheck`（TC-BV-6）、`red/green/final:S-12:bv-build`（TC-BV-7）。
  - S-13：`red/green/final:S-13:sa9`（TC-SA-9）、`red/green/final:S-13:bv-typecheck`（TC-BV-8）、`red/green/final:S-13:bv-build`（TC-BV-9）。
  - S-14：`red/green/final:S-14:sa10`（TC-SA-10）。
- 每个 final profile 复用其所属步骤的 `step_id`（与 red/green 相同），避免 reducer 生成额外不完整步骤；全部 required cases/checks 均由对应 red/green/final profile 覆盖。
- `preconditions`（manifest 声明，runner 不自动满足）：后端 `trx` profile 要求 .NET 8 SDK 可用、S-1 已创建对应测试工程 `.csproj` 且测试源码已按映射编写；S-10～S-13 的静态检查使用 git 初始 commit `18bdb6e` 作为工作树差异基线（已确认：初始 commit 可解析、实现期间不改变初始 commit 语义；合法的工作流 State 文件修改不纳入静态不可变检查）与当前应用构建产物 `dist/`（已确认：`apps/*/dist` 属 `.gitignore` 构建产物；red 使用已有基线产物；green/final 需先执行本步骤 `bv-build` 再执行静态检查）；前端构建/typecheck 要求应用依赖已安装（`node_modules` 存在）；S-1 的 Build Verification 不把解决方案存在作为前置条件。不满足时执行代理返回 `BLOCKED`。

## 4. 测试用例总览

用例类型与编号：

- `TC-U-*`：Unit Test
- `TC-I-*`：Integration Test（本变更全部为 case）
- `TC-SA-*`：Static Analysis
- `TC-BV-*`：Build Verification

覆盖意图标签（每个用例/检查至少一个）：`functional`（功能正向）、`negative`（负向/错误）、`boundary`（边界/兼容）、`regression`（回归）、`consistency`（一致性）。

| ID | 类型 | 覆盖意图 | 技术栈 | 目标行为 / 文件 / 检查 | 优先级 | 预期初始结果 |
| --- | --- | --- | --- | --- | --- | --- |
| TC-U-1 | Unit Test | functional / negative / consistency | dotnet | 密码哈希 PBKDF2-HMAC-SHA256 格式与恒时校验（`Security/PasswordHasherTests.cs`） | P0 | FAIL |
| TC-U-2 | Unit Test | negative / boundary / consistency | dotnet | IAM 主配置校验：签名密钥缺失/过短/开发默认/ClockSkew 非法（`Configuration/IamOptionsValidatorTests.cs`） | P0 | FAIL |
| TC-U-3 | Unit Test | functional / negative / boundary | dotnet | OAuth 客户端与重定向白名单配置校验（`Configuration/OAuthOptionsValidationTests.cs`） | P0 | FAIL |
| TC-U-4 | Unit Test | functional / negative / boundary | dotnet | 用户/应用/密码策略/分页关键字输入校验（`Validation/InputValidatorTests.cs`） | P0 | FAIL |
| TC-U-5 | Unit Test | functional / negative / boundary | dotnet | `redirect_uri` 精确白名单与 `return_to` 校验（`Validation/RedirectReturnToValidatorTests.cs`） | P0 | FAIL |
| TC-U-6 | Unit Test | functional / boundary | dotnet | PKCE S256 与随机值生成（`Security/PkceAndRandomTests.cs`） | P0 | FAIL |
| TC-U-7 | Unit Test | functional / consistency | dotnet | `at_hash` 与摘要哈希辅助（`Security/AtHashAndHashHelperTests.cs`） | P0 | FAIL |
| TC-U-8 | Unit Test | functional / boundary | dotnet | JWT 签发 HS256 头/claims/寿命/at_hash/nonce（`Security/JwtTokenServiceTests.cs`） | P0 | FAIL |
| TC-U-9 | Unit Test | negative / boundary | dotnet | JWT 校验拒绝矩阵（`Security/JwtTokenValidatorTests.cs`） | P0 | FAIL |
| TC-U-10 | Unit Test | negative / regression | dotnet | TokenVersion 与撤销 jti 语义（`Security/RevocationAndTokenVersionTests.cs`） | P0 | FAIL |
| TC-U-11 | Unit Test | negative / consistency | dotnet | 通用登录失败消息非敏感且一致（`Security/LoginFailureMessageTests.cs`） | P0 | FAIL |
| TC-I-1 | Integration Test | negative / functional | dotnet | 配置非法启动 fail-fast、环境变量/配置覆盖（`Host/StartupConfigurationTests.cs`） | P0 | FAIL |
| TC-I-2 | Integration Test | regression / functional | dotnet | 首次启动迁移、重启保留数据（`Host/StartupConfigurationTests.cs`，回归特征化） | P0 | PASS |
| TC-I-3 | Integration Test | functional / consistency | dotnet | 首次启动种子：初始用户与默认应用（`Seed/SeedIdempotencyTests.cs`） | P0 | FAIL |
| TC-I-4 | Integration Test | functional / regression / boundary | dotnet | 重复启动/种子幂等、保留已有、配置化初始用户（`Seed/SeedIdempotencyTests.cs`） | P0 | FAIL |
| TC-I-5 | Integration Test | functional / boundary | dotnet | 登录成功：哈希会话、Cookie 属性、重定向、无缓存头（`Auth/LoginSessionTests.cs`） | P0 | FAIL |
| TC-I-6 | Integration Test | negative / boundary | dotnet | 登录失败（错误/缺失/禁用/删除）通用 401、不建会话（`Auth/LoginSessionTests.cs`） | P0 | FAIL |
| TC-I-7 | Integration Test | negative / boundary | dotnet | 非法 `returnTo` 400、不建会话（`Auth/LoginReturnToTests.cs`） | P0 | FAIL |
| TC-I-8 | Integration Test | boundary / regression | dotnet | Cookie/会话有效期配置可调、替换旧会话（`Auth/LoginSessionTests.cs`） | P1 | FAIL |
| TC-I-9 | Integration Test | functional / boundary | dotnet | 无有效会话 authorize 302 到 SSO 登录页并原样编码 `return_to`、无 code（`OAuth/AuthorizeEndpointTests.cs`） | P0 | FAIL |
| TC-I-10 | Integration Test | functional / consistency | dotnet | 有效会话 authorize 签发哈希绑定授权码并 302 带 code+state（`OAuth/AuthorizeEndpointTests.cs`） | P0 | FAIL |
| TC-I-11 | Integration Test | negative / boundary | dotnet | authorize 非法 client/redirect/state/PKCE/nonce/scope 返回 OAuth 错误不签码（`OAuth/AuthorizeEndpointTests.cs`） | P0 | FAIL |
| TC-I-12 | Integration Test | functional / consistency | dotnet | token 成功签发 access/id_token 及预期 claims、PKCE 与绑定校验（`OAuth/TokenEndpointTests.cs`） | P0 | FAIL |
| TC-I-13 | Integration Test | negative / boundary | dotnet | 授权码重放/过期/错绑/PKCE 失败返回 `invalid_grant`（`OAuth/TokenEndpointTests.cs`） | P0 | FAIL |
| TC-I-14 | Integration Test | negative / boundary | dotnet | 不支持的 grant_type（含 refresh）与会话/用户失效拒绝（`OAuth/TokenEndpointTests.cs`） | P0 | FAIL |
| TC-I-15 | Integration Test | functional / consistency | dotnet | userinfo 有效 Bearer 返回用户信息 JSON（`OAuth/UserInfoBearerTests.cs`） | P0 | FAIL |
| TC-I-16 | Integration Test | negative / boundary | dotnet | userinfo 无效令牌 401 `invalid_token` + `WWW-Authenticate`（`OAuth/UserInfoBearerTests.cs`） | P0 | FAIL |
| TC-I-17 | Integration Test | regression / boundary | dotnet | userinfo 不要求 SSO 会话、过期令牌可凭有效会话重新授权（`OAuth/UserInfoBearerTests.cs`） | P1 | FAIL |
| TC-I-18 | Integration Test | functional / consistency | dotnet | logout 撤销 jti、删除会话、清 Cookie、令牌立即 401（`Auth/LogoutRevocationTests.cs`） | P0 | FAIL |
| TC-I-19 | Integration Test | regression / functional | dotnet | logout 不撤销其他客户端令牌、无 SLO（`Auth/LogoutRevocationTests.cs`） | P0 | FAIL |
| TC-I-20 | Integration Test | boundary / functional | dotnet | logout 无凭证幂等 200、机会式清理过期撤销记录（`Auth/LogoutRevocationTests.cs`） | P1 | FAIL |
| TC-I-21 | Integration Test | functional / boundary | dotnet | 用户列表/详情：分页、关键字、排序、无密码字段、404（`Users/UsersApiTests.cs`） | P0 | FAIL |
| TC-I-22 | Integration Test | functional / regression | dotnet | 用户创建/编辑/重置密码/删除、新用户可登录（`Users/UsersApiTests.cs`） | P0 | FAIL |
| TC-I-23 | Integration Test | negative / boundary | dotnet | 用户非法输入/重复用户名 400/409、无部分写入（`Users/UsersApiTests.cs`） | P0 | FAIL |
| TC-I-24 | Integration Test | functional / regression | dotnet | 禁用/重置/删除使用户令牌、会话与未用授权码失效，重启用不复活（`Users/UsersApiTests.cs`） | P0 | FAIL |
| TC-I-25 | Integration Test | negative / functional | dotnet | 用户 API 需 Bearer、任意已登录用户可 CRUD、无角色/应用门控（`Users/UsersApiTests.cs`） | P0 | FAIL |
| TC-I-26 | Integration Test | functional / boundary | dotnet | 应用 CRUD/列表/详情：分页、关键字、排序（`Apps/AppsApiTests.cs`） | P0 | FAIL |
| TC-I-27 | Integration Test | negative / boundary | dotnet | 应用非法输入/重复/缺失 400/409/404、无部分写入（`Apps/AppsApiTests.cs`） | P0 | FAIL |
| TC-I-28 | Integration Test | negative / functional | dotnet | 应用 API 需 Bearer、任意已登录用户可 CRUD、无角色门控（`Apps/AppsApiTests.cs`） | P0 | FAIL |
| TC-I-29 | Integration Test | consistency / regression | dotnet | 应用 CRUD 不改变 OAuth 客户端/白名单/授权流程（`Apps/AppsApiTests.cs`） | P0 | FAIL |
| TC-SA-1 | Static Analysis | consistency / functional | dotnet | S-1 后端布局：解决方案/工程、仅 SQLite、迁移表、错误码、无新顶层目录 | P0 | FAIL |
| TC-SA-2 | Static Analysis | consistency / negative | dotnet | S-1 Host 与配置骨架：Program 关键点、基础无密钥、Development 仅开发默认 | P0 | FAIL |
| TC-SA-3 | Static Analysis | consistency / negative | dotnet | S-2 配置校验代码与密钥/开发默认值分离 | P0 | FAIL |
| TC-SA-4 | Static Analysis | negative / consistency | dotnet | S-6 OAuth 扩展禁止（无 refresh/discovery/JWKS/consent/SLO）与敏感日志 | P0 | FAIL |
| TC-SA-5 | Static Analysis | consistency / negative | dotnet | S-9 应用管理与 OAuth 配置解耦、无 OAuth 客户端/白名单管理 API | P0 | FAIL |
| TC-SA-6 | Static Analysis | consistency / negative | vue | S-10 `apps/sso` 去除 mock/密钥、真实登录接线、Vite 代理、构建产物与改动范围 | P0 | FAIL |
| TC-SA-7 | Static Analysis | consistency / negative | vue | S-11 `apps/iam-admin` 真实 OAuth/PKCE/401/登出接线、去除 mock、环境与改动范围 | P0 | FAIL |
| TC-SA-8 | Static Analysis | consistency / negative | vue | S-12 `apps/file-admin` 真实 OAuth/PKCE/401/登出接线、去除 mock、环境与改动范围 | P0 | FAIL |
| TC-SA-9 | Static Analysis | consistency / functional | vue | S-13 `iam-admin` 用户/应用管理路由、API、页面与 i18n 静态约束 | P0 | FAIL |
| TC-SA-10 | Static Analysis | consistency | docs | S-14 文档同步、真实流程/端点/配置、无 mock 残留、相对链接与受保护文档未改 | P0 | FAIL |
| TC-BV-1 | Build Verification | regression | dotnet | `dotnet build aspnet-core/Nexus.Iam.sln`（S-1 后） | P0 | FAIL |
| TC-BV-2 | Build Verification | regression | vue | `corepack pnpm typecheck`（`apps/sso`） | P0 | PASS |
| TC-BV-3 | Build Verification | regression | vue | `corepack pnpm build`（`apps/sso`） | P0 | PASS |
| TC-BV-4 | Build Verification | regression | vue | `corepack pnpm typecheck`（`apps/iam-admin`） | P0 | PASS |
| TC-BV-5 | Build Verification | regression | vue | `corepack pnpm build`（`apps/iam-admin`） | P0 | PASS |
| TC-BV-6 | Build Verification | regression | vue | `corepack pnpm typecheck`（`apps/file-admin`） | P0 | PASS |
| TC-BV-7 | Build Verification | regression | vue | `corepack pnpm build`（`apps/file-admin`） | P0 | PASS |
| TC-BV-8 | Build Verification | regression | vue | `corepack pnpm typecheck`（`apps/iam-admin`，含管理页面） | P0 | PASS |
| TC-BV-9 | Build Verification | regression | vue | `corepack pnpm build`（`apps/iam-admin`，含管理页面） | P0 | PASS |

预期初始结果规则：

- Unit/Integration case 新行为：`FAIL`；回归 / 特征化：`PASS`（仅 `TC-I-2`）。
- 检查型 TC（Static Analysis / Build Verification）：按 manifest 的 `expected.red` 填 `FAIL` 或 `PASS`（red 阶段只记录基线，结果不参与裁决，但 profile 仍须执行并写入结果）。
- 基础设施无法执行：`BLOCKED`。
- 回归用例意外失败、新行为用例意外通过、检查结果与 expected 不符，均不得进入产品实现，按测试设计/测试实现/配置归属修复后重新红测。

## 5. 用例详情

### TC-U-1 密码哈希 PBKDF2-HMAC-SHA256 格式与校验

- **覆盖**：AC-2、AC-5；FR-2；FS-2；Spec AC-S5；设计 §6.3/§6.9；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：functional / negative / consistency
- **前置条件**：S-2 已实现密码哈希原语（测试在 red 阶段因类型缺失编译失败属预期）。
- **输入 / 操作步骤**：
  1. 调用密码哈希服务对明文密码哈希两次，检查格式 `pbkdf2-sha256$100000$<base64 16 字节盐>$<base64 32 字节哈希>`。
  2. 校验正确密码返回 true、错误密码返回 false；两次哈希同密码产生不同盐/哈希。
  3. 断言哈希结果不含明文、盐长度 16 字节、派生密钥长度 32 字节、迭代次数 100000。
- **预期结果**：格式与参数符合设计 §6.3/§6.9；同密码不同盐；正确密码验证通过、错误密码失败；输出不含明文。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Security/PasswordHasherTests.cs` / `PasswordHasher_RoundTripsPbkdf2Format_AndRejectsWrongPassword`
- **manifest case / check ID**：TC-U-1
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx`、`green-S-2-unit.trx`、`final-S-2-unit.trx`
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用（Unit case；需 S-1 测试工程与 .NET 8 SDK）
- **证据要求**：profile result 快照、`evidence-summary.json` 中该 case 状态与指纹、trx artifact SHA-256、失败输出。

### TC-U-2 IAM 主配置校验与签名密钥约束

- **覆盖**：AC-1、AC-2；AC-S28；FR-1、FR-10；FS-1、FS-8、FS-12；设计 §6.6/§6.9；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：negative / boundary / consistency
- **前置条件**：S-2 配置选项与校验器存在。
- **输入 / 操作步骤**：
  1. 构造合法配置（`Iam:Jwt:SigningKey` UTF-8 ≥32 字节、`ClockSkewSeconds >= 0`、Development 允许开发默认值），校验通过。
  2. 分别构造缺失/空白/过短签名密钥、非 Development 使用开发默认密钥、`ClockSkewSeconds < 0` 的配置，断言校验失败且错误消息不包含密钥值。
  3. 验证环境变量/配置覆盖后的合法值通过校验。
- **预期结果**：合法配置通过；非法配置在启动前失败并返回非敏感错误；错误不泄露密钥内容。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Configuration/IamOptionsValidatorTests.cs` / `IamOptionsValidator_RejectsInvalidSigningKeyAndClockSkew`
- **manifest case / check ID**：TC-U-2
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-3 OAuth 客户端与重定向白名单配置校验

- **覆盖**：AC-8；AC-S1、AC-S9、AC-S10、AC-S28；FR-3、FR-4；FS-4、FS-5；设计 §6.4/§6.6；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：functional / negative / boundary
- **前置条件**：S-2 OAuth 选项校验器存在。
- **输入 / 操作步骤**：
  1. 合法配置：`Clients` 非空且唯一，`RedirectWhitelist` 键均为已注册客户端，URI 为绝对 http/https、无 userinfo/fragment、无重复；校验通过。
  2. 分别构造空客户端、重复键、白名单键未注册、相对 URI、带 userinfo/fragment、重复 URI，断言校验失败。
  3. 校验非 Development 下不允许开发默认签名密钥/开发默认值（结合配置选项）。
- **预期结果**：合法配置通过；全部非法形态失败；失败信息非敏感。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Configuration/OAuthOptionsValidationTests.cs` / `OAuthOptionsValidator_ValidatesClientsWhitelistAndDevDefaults`
- **manifest case / check ID**：TC-U-3
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-4 用户/应用/密码/分页输入校验

- **覆盖**：AC-5、AC-6、AC-7；AC-S3、AC-S4、AC-S5、AC-S17；FR-5、FR-6；FS-2、FS-7；设计 §6.5；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：functional / negative / boundary
- **前置条件**：S-2 输入校验器存在。
- **输入 / 操作步骤**：
  1. 用户字段：`username` 3–32 且匹配 `^[A-Za-z0-9][A-Za-z0-9._-]{2,31}$`、`displayName` 1–64、密码 8–128 且至少含字母和数字、`enabled` 默认 true；合法值通过、边界值与非法形态失败。
  2. 应用字段：`name` 1–64、`code` 2–32 匹配 `^[A-Za-z0-9][A-Za-z0-9._-]{1,31}$`、`url` 为绝对 http/https ≤512 且无 userinfo、`description` 可空 ≤256；合法通过、非法失败。
  3. 分页/关键字：`page` ≥1、`pageSize` 默认 20 最大 100、超限钳制或拒绝符合设计 §6.5；关键字长度边界校验。
- **预期结果**：合法输入通过、非法输入给出明确可判定错误；边界值符合设计规则。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Validation/InputValidatorTests.cs` / `InputValidators_ValidateUserAppPasswordAndPagination`
- **manifest case / check ID**：TC-U-4
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-5 redirect_uri 白名单与 return_to 校验

- **覆盖**：AC-8；AC-S8、AC-S10；FR-2、FR-3、FR-4；FS-3、FS-4、FS-5；设计 §6.4/§6.6；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：functional / negative / boundary
- **前置条件**：S-2 `redirect_uri` 与 `return_to` 校验器存在。
- **输入 / 操作步骤**：
  1. `redirect_uri` 与配置白名单精确匹配（含路径、端口、末尾斜杠）通过；非白名单、前缀相似、编码差异、带 fragment 等失败。
  2. `return_to` 仅接受配置 Issuer 下 `/api/oauth/authorize` 绝对 URL（带合法查询参数）；其他 origin、路径、userinfo、相对地址、空值失败。
- **预期结果**：仅精确匹配配置值通过；其余拒绝且不抛敏感异常。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Validation/RedirectReturnToValidatorTests.cs` / `RedirectAndReturnToValidators_RequireExactConfiguredTargets`
- **manifest case / check ID**：TC-U-5
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-6 PKCE S256 与随机值生成

- **覆盖**：AC-3、AC-4；AC-S11、AC-S13；FR-3；FS-3、FS-5；设计 §6.4；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：functional / boundary
- **前置条件**：S-2 PKCE 与随机值辅助存在。
- **输入 / 操作步骤**：
  1. 生成 verifier（43–128 字符 base64url）与 `S256` challenge，校验 challenge 等于 `base64url(SHA-256(verifier))`。
  2. 校验 verifier 长度/字符集边界（43、44、128 合法；42、129、非法字符拒绝）。
  3. 生成 state/nonce/会话令牌/授权码随机值，断言 base64url、至少 256 位熵且多次生成不重复。
- **预期结果**：S256 计算正确、verifier 校验按边界拒绝非法值、随机值满足 256 位 base64url 且唯一。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Security/PkceAndRandomTests.cs` / `PkceHelpers_GenerateS256ChallengeAndRandomValues`
- **manifest case / check ID**：TC-U-6
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-7 at_hash 与摘要哈希辅助

- **覆盖**：AC-S11、AC-S13、AC-S28；FR-3；FS-5；设计 §6.4/§6.9；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：functional / consistency
- **前置条件**：S-2 摘要与 `at_hash` 辅助存在。
- **输入 / 操作步骤**：
  1. 给定 access token 字符串，计算 `at_hash`，断言等于 `base64url(SHA-256(access_token) 左 128 位)`（去掉 padding）。
  2. 计算会话令牌/授权码/jti 的 SHA-256 哈希，断言确定性、非明文、不同输入不同输出。
- **预期结果**：`at_hash` 与摘要哈希计算符合设计定义，不输出明文。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Security/AtHashAndHashHelperTests.cs` / `CryptoHelpers_ComputeAtHashAndDigestHashes`
- **manifest case / check ID**：TC-U-7
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-8 JWT 签发头与 claims

- **覆盖**：AC-3、AC-4；AC-S11、AC-S13；FR-3；FS-5；设计 §6.4；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：functional / boundary
- **前置条件**：S-2 JWT 签发服务存在。
- **输入 / 操作步骤**：
  1. 签发 access token 与 id_token，解析 header/payload，不验证签名或使用同一签名密钥验证。
  2. 断言 header：access `alg=HS256`、`typ=at+jwt`；id `alg=HS256`、`typ=JWT`。
  3. 断言 claims：iss/sub/aud/client_id/sid/jti/iat/nbf/exp/scope/ver=`token_use=access`；id_token 含 azp/auth_time/nonce（传入时）/at_hash/sid/preferred_username/name/`token_use=id`；无 roles/密码；寿命按配置（默认 access/id 60 分钟）。
  4. 两次签发 jti 不同；`at_hash` 匹配 access token。
- **预期结果**：头与 claims、寿命、唯一性符合设计 §6.4。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Security/JwtTokenServiceTests.cs` / `JwtTokenService_IssuesAccessAndIdTokensWithExpectedHeadersAndClaims`
- **manifest case / check ID**：TC-U-8
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-9 JWT 校验拒绝矩阵

- **覆盖**：AC-9、AC-10；AC-S13、AC-S15、AC-S16；FR-3、FR-8、FR-9；FS-5、FS-6；设计 §6.4；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：negative / boundary
- **前置条件**：S-2 JWT 校验器存在。
- **输入 / 操作步骤**：
  1. 构造有效 access token 作为基线通过校验。
  2. 逐一构造：篡改签名、`alg=none`、非 HS256、错误 `typ`、错误 `token_use`、把 id_token 作为 access token、错误 iss/aud、缺失必需 claim、过期 token、未生效 nbf（ClockSkew=0）、错误 aud 等。
  3. 断言均被拒绝且不抛敏感异常。
- **预期结果**：有效 token 通过；全部异常形态被拒绝。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Security/JwtTokenValidatorTests.cs` / `JwtTokenValidator_RejectsInvalidTokensAndClaimMismatches`
- **manifest case / check ID**：TC-U-9
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-10 TokenVersion 与撤销 jti 语义

- **覆盖**：AC-9；AC-S6、AC-S13；FR-2、FR-3、FR-8；FS-2、FS-5、FS-6；设计 §6.4；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：negative / regression
- **前置条件**：S-2 校验逻辑/服务接口可注入 TokenVersion 与撤销查询。
- **输入 / 操作步骤**：
  1. 构造令牌校验上下文：用户存在且 `Enabled`、`TokenVersion == ver`、jti 哈希未在撤销表。
  2. 分别制造 TokenVersion 不匹配、jti 哈希命中撤销表、用户禁用/删除等组合，断言被拒绝；版本匹配且未撤销时通过。
  3. 断言比较对象为 SHA-256 哈希而非原始 jti。
- **预期结果**：仅当用户有效、版本匹配且 jti 未被撤销时通过；其余拒绝。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Security/RevocationAndTokenVersionTests.cs` / `RevocationAndTokenVersion_RejectsMismatchAndRevokedJti`
- **manifest case / check ID**：TC-U-10
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-U-11 通用登录失败消息

- **覆盖**：AC-5；AC-S5、AC-S8、AC-S28；FR-2；FS-3；设计 §6.4/§6.8；Plan S-2
- **测试类型**：Unit Test
- **覆盖意图**：negative / consistency
- **前置条件**：S-2 登录失败消息构造存在。
- **输入 / 操作步骤**：
  1. 对「用户不存在、密码错误、用户禁用、用户已删除」四种情况调用通用失败消息构造。
  2. 断言语义与文案一致（“用户名或密码错误”类通用消息），不包含用户是否存在/禁用等敏感区分信息；消息中不含密码/哈希。
- **预期结果**：四种失败返回一致且非敏感消息。
- **预期初始结果**：FAIL
- **预期红测模式**：`compile_error`
- **执行载体**：Unit case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.Tests/Security/LoginFailureMessageTests.cs` / `LoginFailureMessage_IsGenericAndNonSensitive`
- **manifest case / check ID**：TC-U-11
- **red / green / final profile**：`red:S-2:unit` / `green:S-2:unit` / `final:S-2:unit`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-unit.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：不适用
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-1 配置非法启动 fail-fast 与环境覆盖

- **覆盖**：AC-1、AC-2；AC-S1、AC-S28；FR-1、FR-10；FS-1、FS-8、FS-12；设计 §6.6；Plan S-2
- **测试类型**：Integration Test
- **覆盖意图**：negative / functional
- **前置条件**：S-1 解决方案与测试工程；临时 SQLite 文件。
- **输入 / 操作步骤**：
  1. 以缺失/过短签名密钥、非法 `ClockSkewSeconds`、非法白名单等配置启动测试 Host，断言启动失败（fail-fast）且错误不泄露密钥值。
  2. 通过环境变量/配置覆盖默认值后启动测试 Host，断言启动成功并可访问基础 HTTP 端点。
- **预期结果**：非法配置无法启动；环境变量/配置覆盖生效；临时 SQLite 不依赖外部服务。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Host/StartupConfigurationTests.cs` / `Startup_InvalidConfiguration_FailsFast_AndEnvironmentOverridesApply`
- **manifest case / check ID**：TC-I-1
- **red / green / final profile**：`red:S-2:int` / `green:S-2:int` / `final:S-2:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-int.trx`、`green-S-2-int.trx`、`final-S-2-int.trx`
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 测试工程 `.csproj` 存在；测试源码已按映射编写（Unit/Integration case，不满足时执行代理记 `BLOCKED`）。
- **证据要求**：result 快照、summary 状态、artifact SHA-256、失败输出。

### TC-I-2 首次启动迁移与重启保留数据

- **覆盖**：AC-1；AC-S1、AC-S2；FR-1、FR-10；FS-1、FS-8；设计 §6.2/§6.3；Plan S-2（回归特征化）
- **测试类型**：Integration Test
- **覆盖意图**：regression / functional
- **前置条件**：S-1 已实现 Host 启动、迁移与 SQLite 配置（存在基线可运行行为）；临时 SQLite 文件。
- **输入 / 操作步骤**：
  1. 以临时 SQLite 文件路径启动测试 Host，等待迁移完成。
  2. 通过测试数据写入/读取（不依赖业务端点，直接使用 Host 数据库或基础查询）验证数据库文件与核心表存在且可读写。
  3. 关闭并重新启动 Host，断言已有数据保留、数据库可用。
- **预期结果**：首次启动迁移成功、重启保留数据、临时文件可清理；在 S-2 red 阶段基线应通过（回归特征化）。
- **预期初始结果**：PASS
- **预期红测模式**：`assertion_failure`（仅描述回归意外失败模式；预期基线通过）
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Host/StartupConfigurationTests.cs` / `Host_FirstStartMigratesAndRestartRetainsData`
- **manifest case / check ID**：TC-I-2
- **red / green / final profile**：`red:S-2:int` / `green:S-2:int` / `final:S-2:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-2-int.trx` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程与 Host 骨架；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256；若基线意外失败须停止并修订。

### TC-I-3 首次启动种子：初始用户与默认应用

- **覆盖**：AC-1、AC-2；AC-S2、AC-S19；FR-1、FR-10；FS-2、FS-7、FS-8；设计 §6.3/§6.6/§6.11；Plan S-3
- **测试类型**：Integration Test
- **覆盖意图**：functional / consistency
- **前置条件**：临时 SQLite 文件、Development 环境配置的初始用户与默认应用。
- **输入 / 操作步骤**：
  1. 启动测试 Host 触发迁移与种子。
  2. 查询 `iam_users` 断言初始用户存在、密码为哈希（非明文）、角色/状态与配置一致；查询 `iam_apps` 断言默认应用 `iam-admin`、`file-admin` 及配置 URL 存在。
  3. 断言初始用户与默认应用字段符合设计 §6.3/§6.11。
- **预期结果**：首次启动自动创建初始用户与默认应用记录，密码为哈希格式。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Seed/SeedIdempotencyTests.cs` / `Seed_FirstStartCreatesInitialUserAndDefaultApps`
- **manifest case / check ID**：TC-I-3
- **red / green / final profile**：`red:S-3:int` / `green:S-3:int` / `final:S-3:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-3-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-4 重复启动种子幂等与配置变体

- **覆盖**：AC-1、AC-2；AC-S2、AC-S19、AC-S28；FR-1、FR-10；FS-1、FS-2、FS-7、FS-8；设计 §6.3/§6.6；Plan S-3
- **测试类型**：Integration Test
- **覆盖意图**：functional / regression / boundary
- **前置条件**：临时 SQLite 文件；可配置初始用户参数。
- **输入 / 操作步骤**：
  1. 首次启动后修改初始用户/默认应用数据（例如修改显示名或删除某默认应用），再次启动 Host。
  2. 断言重复启动/种子幂等：不重复插入、不覆盖已有用户修改、不重新创建用户已删除的数据（按设计语义）。
  3. 使用自定义初始用户配置（不同用户名/密码）重新初始化数据库，断言按配置创建。
- **预期结果**：重复启动幂等、保留已有数据、支持配置化初始用户。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Seed/SeedIdempotencyTests.cs` / `Seed_RepeatedStartup_IsIdempotent_PreservesExistingAndSupportsConfigVariants`
- **manifest case / check ID**：TC-I-4
- **red / green / final profile**：`red:S-3:int` / `green:S-3:int` / `final:S-3:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-3-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-5 登录成功：哈希会话、Cookie 与重定向

- **覆盖**：AC-3、AC-5；AC-S7、AC-S8、AC-S19；FR-2、FR-3；FS-3；设计 §6.1/§6.4/§6.8；Plan S-4
- **测试类型**：Integration Test
- **覆盖意图**：functional / boundary
- **前置条件**：种子初始用户可用；配置合法 `returnTo`（Issuer 下 `/api/oauth/authorize`）。
- **输入 / 操作步骤**：
  1. POST `/api/auth/login` JSON `{username,password,returnTo}` 使用正确初始用户口令。
  2. 断言 200 与 `{code:0,message,data:{redirectUrl:returnTo}}`、`Cache-Control: no-store`。
  3. 断言 `nexus_iam_session` Cookie 为 HttpOnly、SameSite=Lax、Path=/、Secure 按配置、值非明文；会话表存在对应 SHA-256 哈希记录。
- **预期结果**：登录成功返回重定向 URL、设置安全 Cookie、保存哈希会话、响应不缓存。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Auth/LoginSessionTests.cs` / `Login_ValidCredentials_CreatesHashedSessionSetsCookieReturnsRedirect`
- **manifest case / check ID**：TC-I-5
- **red / green / final profile**：`red:S-4:int` / `green:S-4:int` / `final:S-4:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-4-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写；临时 SQLite。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-6 登录失败通用 401 不建会话

- **覆盖**：AC-5；AC-S5、AC-S6、AC-S8、AC-S19；FR-2；FS-2、FS-3；设计 §6.4/§6.8；Plan S-4
- **测试类型**：Integration Test
- **覆盖意图**：negative / boundary
- **前置条件**：存在启用用户、禁用用户、已删除用户。
- **输入 / 操作步骤**：
  1. 分别以错误密码、不存在用户名、禁用用户、删除用户提交登录。
  2. 断言均返回 401 且消息为通用错误（不区分用户不存在/禁用），不返回可区分字段、不设置会话 Cookie、不创建会话记录。
  3. 断言响应头 `Cache-Control: no-store`。
- **预期结果**：所有失败统一 401 通用消息，不泄露账户状态，不建会话。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Auth/LoginSessionTests.cs` / `Login_InvalidDisabledOrMissingUser_ReturnsGenericUnauthorizedWithoutSession`
- **manifest case / check ID**：TC-I-6
- **red / green / final profile**：`red:S-4:int` / `green:S-4:int` / `final:S-4:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-4-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-7 非法 returnTo 拒绝

- **覆盖**：AC-5；AC-S7、AC-S8；FR-2；FS-3；设计 §6.4/§6.8；Plan S-4
- **测试类型**：Integration Test
- **覆盖意图**：negative / boundary
- **前置条件**：初始用户可用。
- **输入 / 操作步骤**：
  1. POST `/api/auth/login` 使用有效用户名/密码但 `returnTo` 为外部 URL、其他路径、相对地址、空值、含 userinfo 等非法值。
  2. 断言返回 400（字段错误），不设置会话 Cookie、不创建会话记录，响应不缓存。
- **预期结果**：非法 `returnTo` 被拒绝，不登录、不建立会话。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Auth/LoginReturnToTests.cs` / `Login_InvalidReturnTo_ReturnsBadRequestWithoutSession`
- **manifest case / check ID**：TC-I-7
- **red / green / final profile**：`red:S-4:int` / `green:S-4:int` / `final:S-4:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-4-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-8 Cookie/会话有效期配置与替换旧会话

- **覆盖**：AC-S7、AC-S8；FR-2；FS-3；设计 §6.4/§6.6；Plan S-4
- **测试类型**：Integration Test
- **覆盖意图**：boundary / regression
- **前置条件**：可通过配置覆盖 Cookie 名/有效期/会话时长；初始用户可用。
- **输入 / 操作步骤**：
  1. 以自定义 Cookie 名与会话时长启动 Host，登录后断言 Cookie 名与 `Max-Age`/有效期按配置。
  2. 同一客户端再次登录，断言旧会话被删除/替换（会话记录与 Cookie 更新）。
  3. 断言恢复原配置值行为（`nexus_iam_session`、480 分钟、CookieSecure false）。
- **预期结果**：Cookie 名、Secure、有效期与会话寿命可配置；再次登录替换旧会话。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Auth/LoginSessionTests.cs` / `Login_ConfigurableCookieAndSessionLifetime_ReplacesExistingSession`
- **manifest case / check ID**：TC-I-8
- **red / green / final profile**：`red:S-4:int` / `green:S-4:int` / `final:S-4:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-4-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-9 无会话 authorize 重定向 SSO 登录页

- **覆盖**：AC-3；AC-S7、AC-S8、AC-S11、AC-S12；FR-3、FR-4；FS-3、FS-4、FS-5；设计 §6.4；Plan S-5
- **测试类型**：Integration Test
- **覆盖意图**：functional / boundary
- **前置条件**：无有效 SSO 会话（无 Cookie、过期会话、撤销会话各一组）。
- **输入 / 操作步骤**：
  1. 对每个无有效会话场景，GET `/api/oauth/authorize` 携带合法 client_id、redirect_uri、state、PKCE S256、可选 nonce/scope。
  2. 断言 302 到配置 `SsoLoginUrl`，查询参数 `return_to` 为原始 authorize URL 的 URL 编码；不返回 code、不创建授权码记录。
- **预期结果**：无有效会话时重定向到 SSO 登录页并保留原始请求参数，不签发授权码。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/AuthorizeEndpointTests.cs` / `Authorize_WithoutValidSession_RedirectsToSsoLoginWithEncodedReturnToAndNoCode`
- **manifest case / check ID**：TC-I-9
- **red / green / final profile**：`red:S-5:int` / `green:S-5:int` / `final:S-5:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-5-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-10 有效会话 authorize 签发授权码

- **覆盖**：AC-3、AC-4、AC-8；AC-S7、AC-S10、AC-S11、AC-S12、AC-S13；FR-3、FR-4；FS-3、FS-4、FS-5；设计 §6.4；Plan S-5
- **测试类型**：Integration Test
- **覆盖意图**：functional / consistency
- **前置条件**：已通过登录获得有效会话；配置白名单 client。
- **输入 / 操作步骤**：
  1. GET `/api/oauth/authorize` 携带合法参数（含 PKCE challenge、state、nonce、scope）。
  2. 断言 302 到精确 `redirect_uri`，包含 `code` 与原始 `state`；URL 不含 token。
  3. 断言 `iam_authorization_codes` 记录存在且 `CodeHash` 为哈希、绑定 client/user/session/redirect/challenge/method/scope/nonce，TTL 约 60 秒；响应 no-store。
- **预期结果**：有效会话签发哈希绑定授权码并正确重定向，无令牌泄露。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/AuthorizeEndpointTests.cs` / `Authorize_WithValidSession_IssuesHashedBoundCodeAndRedirectsWithCodeAndState`
- **manifest case / check ID**：TC-I-10
- **red / green / final profile**：`red:S-5:int` / `green:S-5:int` / `final:S-5:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-5-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-11 authorize 非法参数返回 OAuth 错误

- **覆盖**：AC-8；AC-S8、AC-S9、AC-S10、AC-S12；FR-3、FR-4；FS-4、FS-5；设计 §6.4/§6.6；Plan S-5
- **测试类型**：Integration Test
- **覆盖意图**：negative / boundary
- **前置条件**：有效会话可用。
- **输入 / 操作步骤**：
  1. 对 GET `/api/oauth/authorize` 逐一传入非法 response_type、未注册 client、非白名单/近似/带 fragment 的 redirect_uri、缺失或越界 state（空、>512）、非法 code_challenge（长度不在 43–128、非 base64url）、错误 method（非 S256）、非法 nonce、非法 scope、已禁用用户会话等。
  2. 断言返回 400 OAuth 错误 JSON（不重定向到 redirect_uri、不签发 code、不创建授权码记录）。
- **预期结果**：所有非法授权请求被拒绝且无 code/无重定向泄露。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/AuthorizeEndpointTests.cs` / `Authorize_InvalidClientRedirectOrParameters_ReturnsOAuthErrorWithoutCode`
- **manifest case / check ID**：TC-I-11
- **red / green / final profile**：`red:S-5:int` / `green:S-5:int` / `final:S-5:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-5-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-12 token 成功签发 access/id_token

- **覆盖**：AC-3、AC-4、AC-9；AC-S11、AC-S12、AC-S13、AC-S14、AC-S20、AC-S21；FR-3；FS-5、FS-6、FS-9；设计 §6.4；Plan S-6
- **测试类型**：Integration Test
- **覆盖意图**：functional / consistency
- **前置条件**：完成登录与 authorize 获得 code、verifier、state。
- **输入 / 操作步骤**：
  1. POST `/api/oauth/token`（form-urlencoded）`grant_type=authorization_code`、code、redirect_uri、client_id、code_verifier。
  2. 断言 200 返回 `access_token`、`id_token`、`token_type=Bearer`、`expires_in`、`scope`，无 `refresh_token`；响应头 no-store 与 `Pragma: no-cache`。
  3. 解码并验签 access/id_token：算法 HS256、头/claims/寿命/`at_hash`/`nonce`/`token_use` 符合设计 §6.4；`at_hash` 与 access token 匹配；授权码记录已标记消费时间。
- **预期结果**：合法 code+verifier 一次性换取带正确 claims 的 access/id_token。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/TokenEndpointTests.cs` / `Token_ValidCodeAndVerifier_IssuesSignedAccessAndIdTokensWithExpectedClaims`
- **manifest case / check ID**：TC-I-12
- **red / green / final profile**：`red:S-6:int` / `green:S-6:int` / `final:S-6:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-6-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-13 token 授权码重放/过期/错绑/PKCE 失败

- **覆盖**：AC-9；AC-S12、AC-S13；FR-3；FS-5；设计 §6.4；Plan S-6
- **测试类型**：Integration Test
- **覆盖意图**：negative / boundary
- **前置条件**：可获取合法授权码的测试数据；可调整授权码 TTL/时间。
- **输入 / 操作步骤**：
  1. 首次成功兑换后重放同一 code；断言 400 `invalid_grant`。
  2. 分别使用过期 code、错误 redirect_uri、错误 client_id、错误 code_verifier/错误 challenge method/PKCE 失败、已撤销/过期会话对应的 code、禁用/删除用户的 code。
  3. 断言均返回 `invalid_grant`、不签发令牌、不泄露内部原因。
- **预期结果**：所有失效/错绑/重放/PKCE 失败用例返回 `invalid_grant`。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/TokenEndpointTests.cs` / `Token_CodeReplayExpiredInvalidCrossClientRedirectMismatchOrPkceFailure_ReturnsInvalidGrant`
- **manifest case / check ID**：TC-I-13
- **red / green / final profile**：`red:S-6:int` / `green:S-6:int` / `final:S-6:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-6-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-14 token 不支持 grant_type 与会话/用户失效

- **覆盖**：AC-9；AC-S6、AC-S12、AC-S13、AC-S14；FR-3；FS-5；设计 §6.4；Plan S-6
- **测试类型**：Integration Test
- **覆盖意图**：negative / boundary
- **前置条件**：可获取合法授权码的测试数据。
- **输入 / 操作步骤**：
  1. POST `/api/oauth/token` 使用 `grant_type=refresh_token`（及其他不支持类型），断言 400 `unsupported_grant_type` 且不签发。
  2. 构造会话被删除/用户被禁用或删除后的 code，断言 `invalid_grant`。
  3. 断言无 refresh token 响应字段。
- **预期结果**：仅支持 `authorization_code`；不支持类型与会话/用户失效的 code 被拒绝。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/TokenEndpointTests.cs` / `Token_UnsupportedGrantTypesIncludingRefresh_ReturnUnsupportedGrantType_AndSessionOrUserInvalidRejectsCode`
- **manifest case / check ID**：TC-I-14
- **red / green / final profile**：`red:S-6:int` / `green:S-6:int` / `final:S-6:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-6-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-15 userinfo 有效令牌返回用户信息

- **覆盖**：AC-3；AC-S13、AC-S14；FR-3、FR-9；FS-5、FS-6、FS-9；设计 §6.4；Plan S-6
- **测试类型**：Integration Test
- **覆盖意图**：functional / consistency
- **前置条件**：已通过 token 端点获取有效 access token。
- **输入 / 操作步骤**：
  1. GET `/api/oauth/userinfo` 携带 `Authorization: Bearer <access_token>`。
  2. 断言 200 返回纯 JSON `{sub, username, displayName, enabled}`，与用户记录一致；不返回密码/哈希/id_token 等敏感字段。
- **预期结果**：有效 access token 返回用户信息 JSON。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/UserInfoBearerTests.cs` / `UserInfo_ValidAccessToken_ReturnsProfileJson`
- **manifest case / check ID**：TC-I-15
- **red / green / final profile**：`red:S-6:int` / `green:S-6:int` / `final:S-6:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-6-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-16 userinfo 无效令牌 401 与响应头

- **覆盖**：AC-9、AC-10；AC-S13、AC-S15、AC-S16、AC-S27；FR-8、FR-9；FS-5、FS-6；设计 §6.4/§6.5；Plan S-6
- **测试类型**：Integration Test
- **覆盖意图**：negative / boundary
- **前置条件**：可构造各类无效访问令牌。
- **输入 / 操作步骤**：
  1. 对 GET `/api/oauth/userinfo` 依次使用缺失 Bearer、格式错误、篡改签名、过期、错误 issuer/audience、id_token 冒充 access token、已撤销 jti、用户禁用后令牌、TokenVersion 不匹配令牌。
  2. 断言 401，响应体 `{error:"invalid_token"}`，响应头 `WWW-Authenticate: Bearer error="invalid_token"`。
- **预期结果**：所有无效令牌返回统一 401 与规范响应头。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/UserInfoBearerTests.cs` / `UserInfo_InvalidTokens_ReturnUnauthorizedInvalidTokenWithHeader`
- **manifest case / check ID**：TC-I-16
- **red / green / final profile**：`red:S-6:int` / `green:S-6:int` / `final:S-6:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-6-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-17 userinfo 无会话要求与过期令牌重新授权

- **覆盖**：AC-4、AC-9、AC-11；AC-S14、AC-S27；FR-3、FR-8；FS-5、FS-6、FS-11；设计 §6.4；Plan S-6
- **测试类型**：Integration Test
- **覆盖意图**：regression / boundary
- **前置条件**：一个已获取有效 access token 但无 SSO 会话的客户端；一个过期令牌 + 有效 SSO 会话。
- **输入 / 操作步骤**：
  1. 删除 SSO 会话（不撤销 access token）后调用 `/api/oauth/userinfo`，断言 access token 仍在有效期内被接受（不要求 SSO 会话、无 SLO）。
  2. 使用过期 access token 调 userinfo 返回 401；随后带有效 SSO 会话访问 authorize 可重新签发授权码（重新认证流程可行）。
- **预期结果**：userinfo 不依赖 SSO 会话；过期令牌被拒绝且有效会话可重新授权。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/OAuth/UserInfoBearerTests.cs` / `UserInfo_DoesNotRequireSsoSession_AndExpiredTokenCanReauthorizeWithValidSession`
- **manifest case / check ID**：TC-I-17
- **red / green / final profile**：`red:S-6:int` / `green:S-6:int` / `final:S-6:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-6-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-18 logout 撤销与立即 401

- **覆盖**：AC-9、AC-11；AC-S13、AC-S14、AC-S26、AC-S27；FR-3、FR-8；FS-5、FS-11；设计 §6.3/§6.4；Plan S-7
- **测试类型**：Integration Test
- **覆盖意图**：functional / consistency
- **前置条件**：持有有效 access token 与 SSO 会话 Cookie。
- **输入 / 操作步骤**：
  1. POST `/api/auth/logout` 同时携带 Bearer access token 与 Cookie。
  2. 断言返回 200 统一成功包装、无缓存头；Cookie 被清除（`Max-Age=0`）；SSO 会话被删除/撤销。
  3. 断言 `iam_revoked_tokens` 存在当前 jti 的 SHA-256 哈希（非明文）；立即使用同一 access token 调用受保护 API（如 userinfo/users）返回 401 `invalid_token`。
- **预期结果**：logout 立即撤销当前令牌并使会话失效，令牌不可再用。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Auth/LogoutRevocationTests.cs` / `Logout_RevokesCurrentJtiDeletesSessionExpiresCookie_AndTokenIsImmediatelyRejected`
- **manifest case / check ID**：TC-I-18
- **red / green / final profile**：`red:S-7:int` / `green:S-7:int` / `final:S-7:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-7-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-19 logout 不撤销其他客户端令牌、无 SLO

- **覆盖**：AC-4、AC-11；AC-S14、AC-S26、AC-S27；FR-3、FR-8；FS-5、FS-11；设计 §6.4；Plan S-7
- **测试类型**：Integration Test
- **覆盖意图**：regression / functional
- **前置条件**：同一用户分别通过 iam-admin 与 file-admin 客户端完成授权获取两个 access token，共用 SSO 会话。
- **输入 / 操作步骤**：
  1. 使用 iam-admin 的 access token + Cookie 调用 logout。
  2. 断言 iam-admin 令牌立即 401；file-admin 的 access token 在有效期内仍可访问 userinfo（无全局 SLO/广播撤销）。
  3. 断言 file-admin 的授权/令牌仍有效，无 SLO 端点或行为。
- **预期结果**：仅当前 jti 被撤销，另一应用令牌不受影响；无 SLO。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Auth/LogoutRevocationTests.cs` / `Logout_DoesNotRevokeOtherClientToken_NoSlo`
- **manifest case / check ID**：TC-I-19
- **red / green / final profile**：`red:S-7:int` / `green:S-7:int` / `final:S-7:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-7-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-20 logout 幂等与过期撤销清理

- **覆盖**：AC-11；AC-S14、AC-S26；FR-8；FS-11；设计 §6.3/§6.4；Plan S-7
- **测试类型**：Integration Test
- **覆盖意图**：boundary / functional
- **前置条件**：可插入已过期撤销记录。
- **输入 / 操作步骤**：
  1. 不带任何凭证、带无效令牌、重复注销，断言均返回 200 统一成功包装，不抛错、不产生敏感信息。
  2. 预置若干已过期撤销记录，调用 logout（或机会式清理触发），断言过期记录被清理且未过期记录保留。
- **预期结果**：logout 无凭证/重复调用幂等 200；过期撤销记录被机会式清理（无后台任务）。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Auth/LogoutRevocationTests.cs` / `Logout_IsIdempotentWithoutCredentials_AndOpportunisticallyCleansExpiredRevocations`
- **manifest case / check ID**：TC-I-20
- **red / green / final profile**：`red:S-7:int` / `green:S-7:int` / `final:S-7:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-7-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-21 用户列表与详情

- **覆盖**：AC-6、AC-10；AC-S3、AC-S23；FR-5、FR-9；FS-2、FS-6、FS-10；设计 §6.5；Plan S-8
- **测试类型**：Integration Test
- **覆盖意图**：functional / boundary
- **前置条件**：已认证 Bearer 令牌；存在多用户数据（含创建时间不同、用户名大小写与关键字）。
- **输入 / 操作步骤**：
  1. GET `/api/users` 使用默认 `page`/`pageSize`（20）、自定义分页、`pageSize` 边界（1、100、>100）、`keyword`（大小写不敏感子串）；断言 `{items,total,page,pageSize}` 与稳定排序 `createdAt desc, id asc`。
  2. GET `/api/users/{id}` 存在与不存在（404）场景。
  3. 断言所有响应无密码/哈希字段，字段仅 `id/username/displayName/enabled/createdAt/updatedAt`。
- **预期结果**：分页、检索、排序、详情与 404 语义正确，不泄露凭据。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UsersApiTests.cs` / `Users_ListGet_PaginationKeywordSortAndNoPassword`
- **manifest case / check ID**：TC-I-21
- **red / green / final profile**：`red:S-8:int` / `green:S-8:int` / `final:S-8:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-8-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-22 用户创建、编辑、重置密码、删除与新用户登录

- **覆盖**：AC-6；AC-S4、AC-S6、AC-S23；FR-5、FR-9；FS-2、FS-10；设计 §6.3/§6.5；Plan S-8
- **测试类型**：Integration Test
- **覆盖意图**：functional / regression
- **前置条件**：已认证 Bearer 令牌。
- **输入 / 操作步骤**：
  1. POST `/api/users` 创建新用户（合法 username/displayName/password/enabled），断言返回 UserDto、201/200 符合契约、数据库密码为哈希且非明文。
  2. PUT `/api/users/{id}` 修改 displayName/enabled；GET 验证。
  3. POST `/api/users/{id}/password` 重置密码；旧密码登录失败、新密码登录成功（结合 S-4 登录端点）。
  4. DELETE `/api/users/{id}`；再次 GET 404，相关会话/令牌/授权码按设计清理。
- **预期结果**：用户 CRUD、密码重置与删除行为正确，新用户可用新密码真实登录。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UsersApiTests.cs` / `Users_CreateUpdateResetPasswordDelete_AndNewUserCanLogin`
- **manifest case / check ID**：TC-I-22
- **red / green / final profile**：`red:S-8:int` / `green:S-8:int` / `final:S-8:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-8-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-23 用户非法输入与重复用户名

- **覆盖**：AC-5、AC-6；AC-S5、AC-S23；FR-5；FS-2；设计 §6.5；Plan S-8
- **测试类型**：Integration Test
- **覆盖意图**：negative / boundary
- **前置条件**：已认证 Bearer 令牌。
- **输入 / 操作步骤**：
  1. POST/PUT 用户分别传入非法 username（长度/字符集）、空/超长 displayName、弱密码（<8、无字母/数字、>128）、页大小非法等，断言 400 字段错误结构。
  2. 创建重复用户名（含大小写等价按设计规则）断言 409。
  3. 断言失败请求不产生部分写入（数据库无新增/无修改）。
- **预期结果**：非法输入 400、重复 409、错误码/响应结构符合契约且无部分写入。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UsersApiTests.cs` / `Users_InvalidInputOrDuplicate_ReturnsFieldErrorsOrConflict_WithoutPartialWrites`
- **manifest case / check ID**：TC-I-23
- **red / green / final profile**：`red:S-8:int` / `green:S-8:int` / `final:S-8:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-8-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-24 禁用/重置/删除用户使令牌、会话、授权码失效

- **覆盖**：AC-6、AC-9；AC-S6、AC-S23；FR-2、FR-5、FR-9；FS-2、FS-6；设计 §6.3/§6.5；Plan S-8
- **测试类型**：Integration Test
- **覆盖意图**：functional / regression
- **前置条件**：用户拥有有效 access token、SSO 会话与未使用授权码。
- **输入 / 操作步骤**：
  1. 禁用用户（PUT enabled=false），断言旧 access token 立即 401、会话被删除/撤销、未用授权码失效且不能登录。
  2. 重置密码，断言 TokenVersion 递增、旧令牌 401、会话与授权码失效。
  3. 删除用户，断言级联清理会话/授权码/撤销记录归属等，旧令牌 401。
  4. 重新启用用户，断言旧令牌仍 401（不复活旧版本），新登录可成功。
- **预期结果**：生命周期操作即时失效相关令牌/会话/授权码；重新启用不恢复旧令牌。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UsersApiTests.cs` / `Users_DisableResetDelete_InvalidatesTokensSessionsAndCodes_ReenableDoesNotRevive`
- **manifest case / check ID**：TC-I-24
- **red / green / final profile**：`red:S-8:int` / `green:S-8:int` / `final:S-8:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-8-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-25 用户 API 认证与访问控制

- **覆盖**：AC-10；AC-S15、AC-S16、AC-S23；FR-5、FR-9；FS-2、FS-6；设计 §6.5；Plan S-8
- **测试类型**：Integration Test
- **覆盖意图**：negative / functional
- **前置条件**：可获取任意普通已登录用户的 Bearer 令牌。
- **输入 / 操作步骤**：
  1. 无 Bearer、无效/过期/撤销令牌调用 `/api/users*`，断言 401 `invalid_token`（GET/POST/PUT/DELETE/密码重置）。
  2. 使用任意已认证普通用户令牌执行用户 CRUD，断言允许（无角色/`iam_apps` 门控）。
  3. 断言 API 响应/模型无角色字段。
- **预期结果**：所有 `/api/users*` 要求 Bearer；任意已登录用户均可管理；无角色限制。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UsersApiTests.cs` / `Users_RequireBearer_AllowAnyAuthenticatedUser_WithoutRolesOrAppsGating`
- **manifest case / check ID**：TC-I-25
- **red / green / final profile**：`red:S-8:int` / `green:S-8:int` / `final:S-8:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-8-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-26 应用 CRUD、列表与详情

- **覆盖**：AC-7；AC-S17、AC-S24；FR-6；FS-7、FS-10；设计 §6.5；Plan S-9
- **测试类型**：Integration Test
- **覆盖意图**：functional / boundary
- **前置条件**：已认证 Bearer 令牌；种子默认应用存在。
- **输入 / 操作步骤**：
  1. GET `/api/apps` 校验分页、`keyword`（匹配 name 或 code，大小写不敏感）、排序 `createdAt desc, id asc`、响应结构 `{items,total,page,pageSize}`。
  2. POST 创建应用、GET `/api/apps/{id}`、PUT 更新（name/url/description，code 不可变或按设计）、DELETE 删除；404 场景。
  3. 断言字段 `{id,name,code,url,description,createdAt,updatedAt}`。
- **预期结果**：应用 CRUD/列表/详情/分页/排序符合契约。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Apps/AppsApiTests.cs` / `Apps_CrudListGetPaginationKeywordSort`
- **manifest case / check ID**：TC-I-26
- **red / green / final profile**：`red:S-9:int` / `green:S-9:int` / `final:S-9:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-9-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-27 应用非法输入、重复与缺失

- **覆盖**：AC-7；AC-S17、AC-S24；FR-6；FS-7；设计 §6.5；Plan S-9
- **测试类型**：Integration Test
- **覆盖意图**：negative / boundary
- **前置条件**：已认证 Bearer 令牌。
- **输入 / 操作步骤**：
  1. POST/PUT 应用传入非法 name（空/>64）、code（长度、字符集、空白/非法字符等）、url（相对、非 http/https、>512、含 userinfo）、description（>256）等，断言 400 字段错误。
  2. 创建重复 code 断言 409；GET/PUT/DELETE 不存在 id 断言 404。
  3. 断言失败请求无部分写入。
- **预期结果**：非法输入 400、重复 409、缺失 404，无部分写入。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Apps/AppsApiTests.cs` / `Apps_InvalidInputDuplicateOrMissing_ReturnsFieldErrorsConflictOrNotFoundWithoutPartialWrites`
- **manifest case / check ID**：TC-I-27
- **red / green / final profile**：`red:S-9:int` / `green:S-9:int` / `final:S-9:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-9-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-28 应用 API 认证与访问控制

- **覆盖**：AC-7、AC-10；AC-S16、AC-S24；FR-6、FR-9；FS-6、FS-7、FS-10；设计 §6.5；Plan S-9
- **测试类型**：Integration Test
- **覆盖意图**：negative / functional
- **前置条件**：任意已登录普通用户的 Bearer 令牌。
- **输入 / 操作步骤**：
  1. 无 Bearer/无效/过期/撤销令牌调用 `/api/apps*`，断言 401 `invalid_token`。
  2. 用任意已登录用户令牌执行应用 CRUD，断言允许（无角色门控）。
- **预期结果**：应用 API 要求 Bearer，任意已登录用户可管理，无角色限制。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Apps/AppsApiTests.cs` / `Apps_RequireBearer_AllowAnyAuthenticatedUser_WithoutRoles`
- **manifest case / check ID**：TC-I-28
- **red / green / final profile**：`red:S-9:int` / `green:S-9:int` / `final:S-9:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-9-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-I-29 应用 CRUD 与 OAuth 流程解耦

- **覆盖**：AC-4、AC-7、AC-8；AC-S9、AC-S18；FR-3、FR-4、FR-6；FS-4、FS-5、FS-7；设计 §6.4/§6.5/§6.6；Plan S-9
- **测试类型**：Integration Test
- **覆盖意图**：consistency / regression
- **前置条件**：合法 OAuth 客户端与白名单配置；已认证 Bearer 令牌。
- **输入 / 操作步骤**：
  1. 在应用管理 API 中新增/修改/删除名为 `iam-admin` 的应用记录，或修改 URL。
  2. 断言 OAuth 客户端注册、redirect_uri 白名单、authorize/token 流程不受影响（仍按配置的客户端与白名单工作）。
  3. 断言无 OAuth 客户端/白名单管理 API（如请求不存在路由返回 404）。
- **预期结果**：应用管理数据与 OAuth 配置/流程完全解耦，修改应用不影响登录授权。
- **预期初始结果**：FAIL
- **预期红测模式**：`assertion_failure`
- **执行载体**：Integration case（trx）
- **测试文件 / 测试名 / selector**：`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Apps/AppsApiTests.cs` / `Apps_Crud_DoesNotChangeOAuthClientsWhitelistOrAuthorizationFlow`
- **manifest case / check ID**：TC-I-29
- **red / green / final profile**：`red:S-9:int` / `green:S-9:int` / `final:S-9:int`
- **adapter / artifact**：`trx` / `{{evidence_dir}}/red-S-9-int.trx` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET 8 SDK；S-1 工程；测试源码已按映射编写。
- **证据要求**：result 快照、summary 状态、artifact SHA-256。

### TC-SA-1 S-1 后端工程布局与 SQLite 基础静态检查

- **覆盖**：AC-1、AC-12；AC-S1、AC-S2；FR-1、FR-10；FS-1；设计 §6.2/§6.3/§6.5/§6.9；Plan S-1
- **测试类型**：Static Analysis
- **覆盖意图**：consistency / functional
- **前置条件**：仓库根为 git 仓库且初始 commit 可解析；当前仓库初始基线无 `aspnet-core/modules/iam` 工程与解决方案；允许既有空顶层目录 `fast-api/`（AGENTS.md §2 列明，空目录不被 git 跟踪，不视为新增顶层目录）。
- **输入 / 操作步骤**：
  1. 检查 `aspnet-core/Nexus.Iam.sln` 存在且包含 5 个模块工程、Host、2 个测试工程的 `.csproj`；8 个 `.csproj` 均存在。
  2. 扫描全部 `aspnet-core` `.csproj`：包含 `Microsoft.EntityFrameworkCore.Sqlite`；不含 SQLite 之外数据库包引用（`npgsql/pomelo/mysql/sqlserver/sqlclient/oracle/mongodb`）。
  3. 比较当前顶层非隐藏目录与初始 commit 的顶层目录（排除既有 `node_modules`，并允许 AGENTS.md §2 列明、自初始基线前即存在且为空的 `fast-api/`；空目录不被 git 跟踪，故不在初始 commit 顶层目录中），确认未新增其他仓库顶层目录。
  4. 扫描 EF 工程 `.cs` 与 `Migrations/`，确认 `iam_users`、`iam_apps`、`iam_sessions`、`iam_authorization_codes`、`iam_revoked_tokens` 均存在；扫描后端 `.cs` 确认错误码 `40001/40101/40401/40901/50001` 出现。
- **预期结果**：S-1 工程骨架、SQLite 依赖、迁移表与错误码基础完整，除既有的空 `fast-api/` 外无新增仓库顶层目录，无禁用数据库。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-1
- **red / green / final profile**：`red:S-1:sa1` / `green:S-1:sa1` / `final:S-1:sa1`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-1-sa1.log`、`green-S-1-sa1.log`、`final-S-1-sa1.log`
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：git 仓库可用且 `git rev-list --max-parents=0 HEAD` 可解析；python3 可用。
- **证据要求**：result 快照退出码、stdout/stderr 日志、artifact SHA-256、summary 状态。

### TC-SA-2 S-1 Host 与配置骨架静态检查

- **覆盖**：AC-1、AC-2；AC-S1、AC-S28；FR-1、FR-10；FS-1、FS-12；设计 §6.6；Plan S-1
- **测试类型**：Static Analysis
- **覆盖意图**：consistency / negative
- **前置条件**：同 TC-SA-1。
- **输入 / 操作步骤**：
  1. 检查 Host 的 `Program.cs`、`appsettings.json`、`appsettings.Development.json` 存在；`Program.cs` 含 `partial class Program`、`Migrate`；Program 与基础配置合并文本含 `http://localhost:5000`。
  2. 解析 `appsettings.json` 为合法 JSON；原始文本包含配置键骨架：`Iam`、`Database`、`Auth`、`Jwt`、`OAuth`、`Issuer`、`SsoLoginUrl`、`Clients`、`RedirectWhitelist`、`Seed`、`ClockSkewSeconds`、`CookieName`、`SessionLifetimeMinutes`、`AccessTokenLifetimeMinutes`、`AuthorizationCodeLifetimeSeconds` 等；递归检查 `SigningKey` 无非空字符串值；不含 `Admin@123456` 与 `access_token_secret`。
  3. 解析 `appsettings.Development.json` 为合法 JSON；含非空 `SigningKey`（UTF-8 字节 ≥32）、非空初始用户密码、明确「仅开发使用」标注（如 `仅开发`/`仅用于开发`/`开发使用`/`仅本地开发`）。
- **预期结果**：S-1 Host/配置骨架存在且满足基础无密钥、Development 仅开发标注约束。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-2
- **red / green / final profile**：`red:S-1:sa2` / `green:S-1:sa2` / `final:S-1:sa2`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-1-sa2.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：python3 可用；S-1 目标文件尚未创建时为预期失败基线。
- **证据要求**：result 快照退出码、stdout/stderr 日志、artifact SHA-256、summary 状态。

### TC-SA-3 S-2 配置校验代码与密钥分离静态检查

- **覆盖**：AC-1；AC-S1、AC-S28；FR-1、FR-10；FS-1、FS-12；设计 §6.6/§6.9；Plan S-2
- **测试类型**：Static Analysis
- **覆盖意图**：consistency / negative
- **前置条件**：S-1 Host 配置存在；python3 可用。
- **输入 / 操作步骤**：
  1. 要求 `Application/Configuration/**` 与 `Application.Contracts/Configuration/**` 下存在 `.cs` 文件；合并其源码包含 `SigningKey`、`ClockSkewSeconds`、`Clients`、`RedirectWhitelist`、`SsoLoginUrl`、`Issuer`、`Validate`。
  2. 断言这些 `.cs` 中无硬编码 `Admin@123456`、`access_token_secret` 等开发密码/默认签名密钥字面量。
  3. 再次检查 Host 基础 `appsettings.json` 不含签名密钥/开发密码；Development 配置含仅开发标注。
- **预期结果**：配置校验实现存在，生产基础配置无密钥/开发密码，开发默认仅限 Development 并标注。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-3
- **red / green / final profile**：`red:S-2:sa3` / `green:S-2:sa3` / `final:S-2:sa3`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-2-sa3.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：python3 可用；S-2 配置校验源码尚未创建时为预期失败基线。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-SA-4 S-6 OAuth 禁止扩展与敏感日志静态检查

- **覆盖**：AC-9；AC-S14、AC-S28；FR-3、FR-8、FR-9；FS-5、FS-6；设计 §6.4/§6.9/§6.13；Plan S-6
- **测试类型**：Static Analysis
- **覆盖意图**：negative / consistency
- **前置条件**：S-6 OAuth 端点代码存在后通过；python3 可用。
- **输入 / 操作步骤**：
  1. 要求 `HttpApi/Controllers/OAuthController.cs` 存在；合并 OAuth 相关源码（`Application/OAuth/**`、`Application.Contracts/OAuth/**`、`HttpApi/Controllers/OAuthController.cs`、`HttpApi/OAuth/**`）包含 `grant_type`、`access_token`、`id_token`、`at_hash`、`token_use`、`userinfo`。
  2. 扫描 `aspnet-core` 下控制器路由特性（`[HttpGet/HttpPost/HttpPut/HttpDelete/HttpPatch/Route(...)]`）的参数文本，断言不含 `well-known`、`jwks`、`consent`、`refresh`、`revoke`、`introspect`（大小写不敏感）。
  3. 扫描后端 `.cs` 文件名/类声明，不得出现 `*Jwks*`、`*Discovery*`、`*Consent*`、`*RefreshToken*`、`*Slo*` 文件或对应类。
  4. 扫描后端 `.cs` 的日志调用行，不得在日志参数中直接记录 `PasswordHash`、`SigningKey`、`AccessToken`、`IdToken`、`RefreshToken`、`AuthorizationHeader`、`CookieValue` 等敏感标识符。
- **预期结果**：OAuth 核心端点源码存在；无 refresh/discovery/JWKS/consent/SLO 扩展端点或类型；日志不记录敏感值。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-4
- **red / green / final profile**：`red:S-6:sa4` / `green:S-6:sa4` / `final:S-6:sa4`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-6-sa4.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：python3 可用；S-6 代码尚未实现时为预期失败基线。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-SA-5 S-9 应用管理与 OAuth 配置解耦静态检查

- **覆盖**：AC-7、AC-8；AC-S9、AC-S16、AC-S18、AC-S24；FR-3、FR-4、FR-6、FR-9；FS-4、FS-6、FS-7；设计 §6.5/§6.6/§6.9/§6.13；Plan S-9
- **测试类型**：Static Analysis
- **覆盖意图**：consistency / negative
- **前置条件**：S-9 应用管理代码存在后通过；python3 可用。
- **输入 / 操作步骤**：
  1. 要求 `Application/Apps/**` 与 `HttpApi/Controllers/AppsController.cs` 存在；应用管理源码包含 `api`、`apps` 相关路由/服务。
  2. OAuth/白名单相关源码（`Application/OAuth/**`、`Application.Contracts/OAuth/**`、`HttpApi/Controllers/OAuthController.cs`、`HttpApi/OAuth/**`、`Application/Configuration/**`）不得引用 `IamApp`、`iam_apps`、`IAppRepository`、`IamAppRepository`、`AppsController` 或 `Nexus.Iam.Application.Apps`。
  3. 应用管理源码（`Application/Apps/**`、`Application.Contracts/Apps/**`、`HttpApi/Controllers/AppsController.cs`）不得引用 OAuth 配置/白名单/会话/令牌服务（`IamOAuthOptions`、`OAuthOptions`、`RedirectWhitelist`、`SsoSession`、`ISsoSession`、`AuthorizationCode`、`IAuthorizationCode`、`RevokedToken`、`IRecordRevokedToken`、`JwtTokenService`、`IJwtTokenService`、`TokenService`、`ITokenService`、`OAuthService`、`IOAuthService`、`Iam:OAuth`）。
  4. 控制器路由特性参数与控制器文件名不得出现 OAuth 客户端/白名单管理端点（正则 `oauth.*(client|redirect|whitelist|consent)`、`redirect[-_]?whitelist`、文件名 `*OAuthClient*`、`*Whitelist*`）。
- **预期结果**：应用管理与 OAuth 配置/流程解耦，无 OAuth 客户端/白名单管理 API。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-5
- **red / green / final profile**：`red:S-9:sa5` / `green:S-9:sa5` / `final:S-9:sa5`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-9-sa5.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：python3 可用；S-9 代码尚未实现时为预期失败基线。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-SA-6 S-10 `apps/sso` 真实登录页静态与改动范围检查

- **覆盖**：AC-3、AC-5、AC-12；AC-S8、AC-S20、AC-S22、AC-S28；FR-2、FR-3、FR-7；FS-9；设计 §6.7/§6.9；Plan S-10
- **测试类型**：Static Analysis
- **覆盖意图**：consistency / negative
- **前置条件**：git 初始基线可解析；`apps/sso/dist` 存在（基线产物；green/final 需在本步骤 build 之后执行本检查）；python3 可用。
- **输入 / 操作步骤**：
  1. 检查 `apps/sso/dev/sso-mock.ts` 不存在；`package.json` 无 `jsonwebtoken`/`@types/jsonwebtoken`；`pnpm-lock.yaml` 无 `jsonwebtoken`；`.env.development` 无 `SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST`、`access_token_secret`。
  2. 扫描 `apps/sso/src`：不得含 `sso-mock`、`jsonwebtoken`、`SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST`、`/api/sso/login`、`MOCK_USER`、`开发测试账号`、`admin / 123456`、`123456`、`（Mock）`、`access_token_secret`、`Admin@123456`；必须包含 `return_to`、`/api/auth/login`、`credentials`、`history.replaceState`、`location.replace`、`redirectUrl`、可选错误标记（`oauth_failed`）。
  3. 检查 `index.html` 保留 `no-referrer`；`vite.config.ts` 含 `IAM_BACKEND_URL`、`http://localhost:5000`、`/api`、`5668`、`strictPort`，不含 `ssoMockPlugin`、`SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST` 与 `rewrite` 配置。
  4. 扫描 `apps/sso/dist` 的 `.js/.html` 文件，不得含 `/api/sso/login`、`access_token_secret`、`开发测试账号`、`MOCK_USER`、`SSO_JWT_SECRET`、`jsonwebtoken`、`admin / 123456`。
  5. 检查 `apps/sso` 相对初始基线的已修改/未跟踪文件（排除忽略文件）均在 S-10 允许范围：`src/**`、`vite.config.ts`、`.env.development`、`package.json`、`pnpm-lock.yaml`、`dev/sso-mock.ts`；并允许 `README.MD`（对应 Plan S-14 文档同步所有权，不属于 S-10 范围外改动）。
- **预期结果**：mock 与开发密钥残留全部移除，真实登录接线、代理、端口与构建产物满足约束，改动范围限定在 S-10 所有权与 Plan S-14 的 `apps/sso/README.MD` 文档同步所有权内。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-6
- **red / green / final profile**：`red:S-10:sa6` / `green:S-10:sa6` / `final:S-10:sa6`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-10-sa6.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：git 仓库与初始基线 commit 可解析；`apps/sso/dist` 存在（green/final 先执行 `green/final:S-10:bv-build` 再执行本检查）；python3 可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-SA-7 S-11 `apps/iam-admin` 真实 OAuth 与 401/登出静态与改动范围检查

- **覆盖**：AC-3、AC-4、AC-11、AC-12；AC-S20、AC-S22、AC-S25、AC-S26、AC-S27、AC-S28；FR-2、FR-3、FR-7、FR-8；FS-9、FS-11；设计 §6.7/§6.9；Plan S-11
- **测试类型**：Static Analysis
- **覆盖意图**：consistency / negative
- **前置条件**：git 初始基线可解析；python3 可用。
- **输入 / 操作步骤**：
  1. 检查 `src/utils/oauth.ts` 存在且含 Web Crypto、`PKCE`/`S256`、`state`、`nonce`、待处理键 `nexus:iam-admin:oauth-pending`、`history.replaceState`、`/api/oauth/token`、`grant_type`、`authorization_code`、`access_token`、`id_token`、`iss`、`aud`、`exp`、`token_use`、`preferred_username`、`roles`、`beginAuthorization`、回调处理、`VITE_IAM_ISSUER`、`VITE_IAM_CLIENT_ID`、`VITE_IAM_REDIRECT_URI`、`at_hash`；不得在 URL 中使用 `access_token=`/`id_token=` 查询参数。
  2. 扫描 `apps/iam-admin/src`：不得含 `sso_token`、`MOCK_USER_OPTIONS`、`123456`；`api/core/auth.ts` 不含 mock `/auth/login`、`/auth/refresh`、`/auth/logout`、`/auth/codes`；`user.ts` 不含 `/user/info`；`menu.ts` 不含 `/menu/all`；`request.ts` 不含 `refreshTokenApi`；不得有 mock 刷新逻辑。
  3. 必须包含真实接线：路由守卫/认证引导调用 `beginAuthorization`/回调处理、请求层 `handleUnauthorized`/401 仅清理本地令牌并重新认证、`/api/auth/logout`（带 Bearer 与 `credentials`）、`VITE_SSO_LOGIN_URL`、`credentials`/`Authorization` `Bearer` 处理。
  4. 检查 `vite.config.ts` 含 `IAM_BACKEND_URL`、`http://localhost:5000`、`/api`、`5666`、`strictPort`，不含 Nitro mock、`5321`、`rewrite` 配置；检查 `.env.development` 与 `.env.production` 含 `VITE_PORT=5666`、`VITE_GLOB_API_URL=/api`、`VITE_ROUTER_HISTORY`、`VITE_NITRO_MOCK=false`、`VITE_SSO_LOGIN_URL`、`VITE_IAM_ISSUER=http://localhost:5000`、`VITE_IAM_CLIENT_ID=iam-admin`、`VITE_IAM_REDIRECT_URI=http://localhost:5666/`，无签名密钥/开发密码。
  5. 检查 `apps/iam-admin` 相对初始基线的已修改/未跟踪文件均在 S-11 与 S-13 允许范围（S-11 认证文件 + S-13 页面文件），不得修改 `vendor/vben`、`package.json`、`pnpm-lock.yaml`、业务路由/页面或范围外文件。
- **预期结果**：真实 OAuth/PKCE/401/登出接线完整，mock 残留移除，环境/Vite 代理正确，改动范围受限。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-7
- **red / green / final profile**：`red:S-11:sa7` / `green:S-11:sa7` / `final:S-11:sa7`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-11-sa7.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：git 仓库与初始基线 commit 可解析；python3 可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-SA-8 S-12 `apps/file-admin` 真实 OAuth 与 401/登出静态与改动范围检查

- **覆盖**：AC-3、AC-4、AC-11、AC-12；AC-S21、AC-S22、AC-S25、AC-S26、AC-S27、AC-S28；FR-2、FR-3、FR-7、FR-8；FS-9、FS-11；设计 §6.7/§6.9；Plan S-12
- **测试类型**：Static Analysis
- **覆盖意图**：consistency / negative
- **前置条件**：git 初始基线可解析；python3 可用。
- **输入 / 操作步骤**：
  1. 同 TC-SA-7 的认证接线检查，但针对 `apps/file-admin`：待处理键 `nexus:file-admin:oauth-pending`、`VITE_IAM_CLIENT_ID=file-admin`、`VITE_IAM_REDIRECT_URI=http://localhost:5667/`。
  2. 扫描 `apps/file-admin/src` 去除 mock 残留（`sso_token`、`MOCK_USER_OPTIONS`、`123456`、mock `/auth/*`、`/user/info`、`/menu/all`、`refreshTokenApi` 等）；必须含真实 OAuth/回调、401 重认证与登出接线。
  3. 检查 `vite.config.ts` 含 `IAM_BACKEND_URL`、`http://localhost:5000`、`/api`、`5667`、`strictPort`，不含 Nitro mock、`5322`、`rewrite`；检查 `.env.*` 含 `VITE_PORT=5667`、`VITE_GLOB_API_URL=/api`、`VITE_ROUTER_HISTORY`、`VITE_NITRO_MOCK=false`、`VITE_SSO_LOGIN_URL`、`VITE_IAM_ISSUER=http://localhost:5000`、`VITE_IAM_CLIENT_ID=file-admin`、`VITE_IAM_REDIRECT_URI=http://localhost:5667/`，无密钥。
  4. 检查 `apps/file-admin` 相对初始基线的改动/未跟踪文件均在 S-12 允许文件范围，不得修改 `vendor/vben`、`package.json`、`pnpm-lock.yaml` 与既有业务路由/页面。
- **预期结果**：`file-admin` 真实 OAuth/PKCE/401/登出接线完整、无 mock 残留、环境与代理正确、业务文件不受影响。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-8
- **red / green / final profile**：`red:S-12:sa8` / `green:S-12:sa8` / `final:S-12:sa8`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-12-sa8.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：git 仓库与初始基线 commit 可解析；python3 可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-SA-9 S-13 `iam-admin` 用户/应用管理页面静态检查

- **覆盖**：AC-6、AC-7、AC-10、AC-12；AC-S9、AC-S17、AC-S23、AC-S24、AC-S25；FR-5、FR-6、FR-7、FR-9；FS-10；设计 §6.5/§6.6/§6.7；Plan S-13
- **测试类型**：Static Analysis
- **覆盖意图**：consistency / functional
- **前置条件**：git 初始基线可解析；python3 可用。
- **输入 / 操作步骤**：
  1. 检查 `src/router/routes/modules/iam.ts` 存在，含 `/iam/users`、`/iam/apps`，不含 `roles`/`authority` 权限配置。
  2. 检查 `src/api/iam/users.ts`、`apps.ts` 存在且含 `requestClient`、`/users`、`/apps` 及契约字段（`username/displayName/enabled/newPassword`、`name/code/url/description`）。
  3. 检查 `src/views/iam/users/**`、`src/views/iam/apps/**` 存在 `.vue` 页面且引用对应 API，包含搜索/分页/新增/编辑/删除/确认/密码重置等调用与字段绑定；不得显示 `passwordHash`/`password_hash`；页面/路由/API 目录不得出现 OAuth 客户端/白名单配置界面（`oauth` 关键字不得出现在这些目录的路由/API/视图中，大小写不敏感）。
  4. 检查 locale `zh-CN/page.json`、`en-US/page.json` 为合法 JSON，zh-CN 含用户管理与应用管理文案，en-US 含对应用户/应用管理文案。
  5. 检查 `apps/iam-admin` 改动/未跟踪文件范围与 S-11+S-13 允许范围一致（无 `vendor/`、`package.json`/lock 改动）。
- **预期结果**：管理路由/API/页面/i18n 静态结构完整，无角色门控/OAuth 配置界面/密码回显，改动范围正确。
- **预期初始结果**：FAIL
- **预期红测模式**：`command_failure`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-9
- **red / green / final profile**：`red:S-13:sa9` / `green:S-13:sa9` / `final:S-13:sa9`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-13-sa9.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：git 仓库与初始基线 commit 可解析；python3 可用；S-13 页面文件尚未创建时为预期失败基线。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-SA-10 S-14 文档同步与保护文档静态检查

- **覆盖**：AC-13；AC-S28、AC-S29；FR-7、FR-10；FS-12；设计 §6.10/§6.13；Plan S-14
- **测试类型**：Static Analysis
- **覆盖意图**：consistency
- **前置条件**：git 初始基线可解析；python3 可用；S-14 文档尚未更新时为预期失败基线。
- **输入 / 操作步骤**：
  1. 检查 S-14 清单文档存在且非空：新增 `docs/modules/iam/design.md`、`aspnet-core/README.md`；更新 `docs/architecture/overview.md`、`docs/architecture/module-boundaries.md`、`docs/architecture/technology-stack.md`、`docs/modules/frontend/design.md`、`docs/modules/frontend/features/sso-login/{requirements.md,design.md,test-plan.md,api-contract.yaml}`、`README.md`、`apps/README.md`、`apps/sso/README.MD`。
  2. 合并文档内容包含真实端点与配置/运行说明：`/api/auth/login`、`/api/oauth/authorize`、`/api/oauth/token`、`/api/oauth/userinfo`、`/api/auth/logout`、`/api/users`、`/api/apps`、`IAM_BACKEND_URL`、端口 `5000/5666/5667/5668`、`http://localhost:5000`、`data/nexus-iam.db`、`appsettings.Development.json`、`dotnet build`、`dotnet test`、`pbkdf2-sha256`、`HS256`、`PKCE`/`S256`、`TokenVersion`、无刷新令牌/SLO/发现文档/同意页说明、开发默认值「仅开发」标注；含 `Admin@123456` 的文档必须同时含仅开发标注。
  3. 检查 S-14 归属文档不含旧 mock 残留：`admin / 123456`、`/api/sso/login`、`jsonwebtoken`、`SSO_JWT_SECRET`、`SSO_REDIRECT_WHITELIST`、`sso-mock`。
  4. 校验 S-14 归属文档中的 Markdown 相对链接指向仓库内存在文件（忽略 http/https/mailto/# 与锚点）。
  5. 检查历史变更记录/ADR/已批准上游文档（初始基线中 `docs/architecture/changes/**`、`docs/architecture/decisions/**` 以及既有模块 `changes/` 目录）相对初始 commit 未被修改（新增的 test-cases/manifest 为未跟踪文件，不属于已跟踪历史文档；State 由工作流合法修改，不在本检查范围）。
- **预期结果**：文档与真实实现一致、无 mock/生产密钥残留、相对链接有效、受保护历史文档未被改写。
- **预期初始结果**：FAIL
- **预期红测模式**：`doc_check`
- **执行载体**：Static Analysis check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-SA-10
- **red / green / final profile**：`red:S-14:sa10` / `green:S-14:sa10` / `final:S-14:sa10`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-14-sa10.log` 等
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：git 仓库与初始基线 commit 可解析；python3 可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-BV-1 S-1 后端解决方案构建

- **覆盖**：AC-1、AC-12；AC-S1；FR-1；FS-1；设计 §6.2；Plan S-1
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：无（red 基线不要求解决方案存在；cwd 仓库根存在即可）。
- **输入 / 操作步骤**：
  1. 在仓库根执行 `dotnet build aspnet-core/Nexus.Iam.sln`（argv 见 manifest）。
  2. 记录退出码与构建输出；red 基线为解决方案/工程尚未创建的失败。
- **预期结果**：S-1 完成后构建退出码 0；red 基线如实失败（缺少 `.sln`/工程），不得伪造成功。
- **预期初始结果**：FAIL
- **预期红测模式**：`build_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-1
- **red / green / final profile**：`red:S-1:bv` / `green:S-1:bv` / `final:S-1:bv`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-1-bv.log`、`green-S-1-bv.log`、`final-S-1-bv.log`
- **预期状态（red / green / final）**：fail / pass / pass
- **前置环境（Integration check 适用）**：.NET SDK 可用（构建工具存在；不要求解决方案预先存在）。
- **证据要求**：result 快照退出码、stdout/stderr 日志、artifact SHA-256、summary 状态。

### TC-BV-2 S-10 `apps/sso` 类型检查

- **覆盖**：AC-3、AC-12；AC-S12、AC-S22；FR-7；FS-9；设计 §6.7；Plan S-10
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：`apps/sso` 依赖已安装（`node_modules`/pnpm 可用）。
- **输入 / 操作步骤**：在 `apps/sso` 目录执行 `corepack pnpm typecheck`，记录退出码与输出。
- **预期结果**：类型检查退出码 0（red 为基线回归，预期通过）。
- **预期初始结果**：PASS
- **预期红测模式**：`typecheck_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-2
- **red / green / final profile**：`red:S-10:bv-typecheck` / `green:S-10:bv-typecheck` / `final:S-10:bv-typecheck`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-10-bv-typecheck.log` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：Node.js/corepack/pnpm 与 `apps/sso` 依赖可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-BV-3 S-10 `apps/sso` 构建

- **覆盖**：AC-3、AC-12；AC-S12、AC-S22；FR-7；FS-9；设计 §6.7；Plan S-10
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：`apps/sso` 依赖已安装。
- **输入 / 操作步骤**：在 `apps/sso` 目录执行 `corepack pnpm build`，记录退出码、产物 `dist/`；green/final 须先于本步骤 `sa6` 执行以刷新 `dist/`。
- **预期结果**：构建退出码 0 且产出 `apps/sso/dist`（red 为基线回归，预期通过）。
- **预期初始结果**：PASS
- **预期红测模式**：`build_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-3
- **red / green / final profile**：`red:S-10:bv-build` / `green:S-10:bv-build` / `final:S-10:bv-build`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-10-bv-build.log` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：Node.js/corepack/pnpm 与 `apps/sso` 依赖可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-BV-4 S-11 `apps/iam-admin` 类型检查

- **覆盖**：AC-12；AC-S12、AC-S20、AC-S22；FR-7；FS-9；设计 §6.7；Plan S-11
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：`apps/iam-admin` 依赖已安装。
- **输入 / 操作步骤**：在 `apps/iam-admin` 目录执行 `corepack pnpm typecheck`，记录退出码与输出。
- **预期结果**：类型检查退出码 0（red 为基线回归，预期通过）。
- **预期初始结果**：PASS
- **预期红测模式**：`typecheck_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-4
- **red / green / final profile**：`red:S-11:bv-typecheck` / `green:S-11:bv-typecheck` / `final:S-11:bv-typecheck`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-11-bv-typecheck.log` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：Node.js/corepack/pnpm 与 `apps/iam-admin` 依赖可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-BV-5 S-11 `apps/iam-admin` 构建

- **覆盖**：AC-12；AC-S12、AC-S20、AC-S22；FR-7；FS-9；设计 §6.7；Plan S-11
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：`apps/iam-admin` 依赖已安装。
- **输入 / 操作步骤**：在 `apps/iam-admin` 目录执行 `corepack pnpm build`，记录退出码与产物。
- **预期结果**：构建退出码 0 且产出构建产物（red 为基线回归，预期通过）。
- **预期初始结果**：PASS
- **预期红测模式**：`build_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-5
- **red / green / final profile**：`red:S-11:bv-build` / `green:S-11:bv-build` / `final:S-11:bv-build`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-11-bv-build.log` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：Node.js/corepack/pnpm 与 `apps/iam-admin` 依赖可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-BV-6 S-12 `apps/file-admin` 类型检查

- **覆盖**：AC-12；AC-S12、AC-S21、AC-S22；FR-7；FS-9；设计 §6.7；Plan S-12
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：`apps/file-admin` 依赖已安装。
- **输入 / 操作步骤**：在 `apps/file-admin` 目录执行 `corepack pnpm typecheck`，记录退出码与输出。
- **预期结果**：类型检查退出码 0（red 为基线回归，预期通过）。
- **预期初始结果**：PASS
- **预期红测模式**：`typecheck_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-6
- **red / green / final profile**：`red:S-12:bv-typecheck` / `green:S-12:bv-typecheck` / `final:S-12:bv-typecheck`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-12-bv-typecheck.log` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：Node.js/corepack/pnpm 与 `apps/file-admin` 依赖可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-BV-7 S-12 `apps/file-admin` 构建

- **覆盖**：AC-12；AC-S12、AC-S21、AC-S22；FR-7；FS-9；设计 §6.7；Plan S-12
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：`apps/file-admin` 依赖已安装。
- **输入 / 操作步骤**：在 `apps/file-admin` 目录执行 `corepack pnpm build`，记录退出码与产物。
- **预期结果**：构建退出码 0 且产出构建产物（red 为基线回归，预期通过）。
- **预期初始结果**：PASS
- **预期红测模式**：`build_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-7
- **red / green / final profile**：`red:S-12:bv-build` / `green:S-12:bv-build` / `final:S-12:bv-build`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-12-bv-build.log` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：Node.js/corepack/pnpm 与 `apps/file-admin` 依赖可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-BV-8 S-13 `apps/iam-admin` 管理页面类型检查

- **覆盖**：AC-6、AC-7、AC-12；AC-S12、AC-S22、AC-S23、AC-S24；FR-5、FR-6、FR-7；FS-10；设计 §6.7；Plan S-13
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：`apps/iam-admin` 依赖已安装；S-13 页面代码已写入。
- **输入 / 操作步骤**：在 `apps/iam-admin` 目录执行 `corepack pnpm typecheck`，记录退出码与输出。
- **预期结果**：类型检查退出码 0（red 为基线回归，预期通过）。
- **预期初始结果**：PASS
- **预期红测模式**：`typecheck_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-8
- **red / green / final profile**：`red:S-13:bv-typecheck` / `green:S-13:bv-typecheck` / `final:S-13:bv-typecheck`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-13-bv-typecheck.log` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：Node.js/corepack/pnpm 与 `apps/iam-admin` 依赖可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

### TC-BV-9 S-13 `apps/iam-admin` 管理页面构建

- **覆盖**：AC-6、AC-7、AC-12；AC-S12、AC-S22、AC-S23、AC-S24；FR-5、FR-6、FR-7；FS-10；设计 §6.7；Plan S-13
- **测试类型**：Build Verification
- **覆盖意图**：regression
- **前置条件**：`apps/iam-admin` 依赖已安装；S-13 页面代码已写入。
- **输入 / 操作步骤**：在 `apps/iam-admin` 目录执行 `corepack pnpm build`，记录退出码与产物。
- **预期结果**：构建退出码 0 且产出构建产物（red 为基线回归，预期通过）。
- **预期初始结果**：PASS
- **预期红测模式**：`build_error`
- **执行载体**：Build Verification check（exit-code）
- **测试文件 / 测试名 / selector**：N/A
- **manifest case / check ID**：TC-BV-9
- **red / green / final profile**：`red:S-13:bv-build` / `green:S-13:bv-build` / `final:S-13:bv-build`
- **adapter / artifact**：`exit-code` / `{{evidence_dir}}/red-S-13-bv-build.log` 等
- **预期状态（red / green / final）**：pass / pass / pass
- **前置环境（Integration check 适用）**：Node.js/corepack/pnpm 与 `apps/iam-admin` 依赖可用。
- **证据要求**：result 快照退出码、日志、artifact SHA-256、summary 状态。

## 6. 执行顺序与串行安全

- 每个 Plan 步骤串行执行：
  - Unit/Integration cases：测试实现代理按映射写测试/夹具并运行 red profile → 产品实现代理写产品代码 → 执行代理运行 green profile，reducer 核对指纹。
  - Static Analysis / Build Verification：不写测试文件；测试实现代理仅通过 runner 执行 red 基线 profile → 产品/文档/页面实现 → 执行代理运行 green profile。
- 全部步骤完成后，执行代理独立运行全部已批准 final profile（覆盖全部 40 个 cases 与 19 个 checks），以 `evidence-summary.json` 的 `FINAL_PASS / FAIL / BLOCKED` 给出最终裁决。
- 推荐执行顺序：S-1 → S-2 → S-3 → S-4 → S-5 → S-6 → S-7 → S-8 → S-9 → S-10 → S-11 → S-12 → S-13 → S-14；每个步骤内 red → 产品实现 → green；全部步骤 green 通过后执行 final（按步骤顺序）。
- 同一 S-10～S-13 步骤内 green/final 的子顺序：`bv-typecheck` 与 `bv-build` 先于静态检查 `sa6`～`sa9`（保证 `dist/` 为当前实现构建产物，供构建产物静态扫描）；S-10 的 `sa6` 依赖 `dist` 刷新；`iam-admin` 的 `sa7`/`sa9` 依赖 S-11/S-13 文件就位。S-14 的 `sa10` 在 S-1～S-13 全部完成后执行。
- 可并行用例与前提：本版本不启用并行红绿循环；S-1～S-14 严格串行；并行组仅作依赖信息（见 Plan §6）。
- 串行原因（构建目录、端口、数据库、共享状态、测试指纹）：所有步骤共享仓库工作区与测试指纹；后端集成测试共用临时 SQLite 文件与端口/主机夹具，避免并发写指纹与文件；前端 `dist/` 构建产物与源码静态扫描顺序敏感；后端需 S-1 工程先完成后才能执行 S-2 测试。
- 失败时的复现方式（只通过已批准 profile）：使用对应步骤的 `red:/green:/final:S-N:*` profile 通过 `runner.py` 复跑；具体 argv/cwd/artifact 以 manifest 为准。例如 S-2 单元失败复跑 `red:S-2:unit`；S-9 静态失败复跑 `green:S-9:sa5`；S-14 文档静态失败复跑 `green:S-14:sa10`。

## 7. 四类无法覆盖项（阻塞）

当前无 `needs_input` 阻塞项。唯一剩余的覆盖边界是已接受的前端真实浏览器 UI 行为边界；上一轮的工具缺陷与 JUnit 夹具问题已关闭，静态检查基线已确认，均不阻塞 Gate 5。

| 验收项 / Plan 步骤 | 无法覆盖原因 | 需要的决策（扩范围 / 新增测试基础设施 / 调整验收） | 结论 |
| --- | --- | --- | --- |
| AC-S20、AC-S21、AC-S23、AC-S24、AC-S25、AC-S26、AC-S27 中前端真实浏览器用户可见行为（SSO 登录页真实渲染与提交、深层链接跳转、管理页面渲染/点击/表单校验/确认删除、浏览器 401 重定向无白屏/无循环、登出跳转）；对应 S-10、S-11、S-12、S-13 的浏览器行为部分 | 前端三个应用均无单元/集成/E2E 测试框架且本次不新增；四类现有设施无法驱动真实浏览器或断言渲染/DOM/路由交互。现有映射仅覆盖后端语义（Integration，`trx` cases）、静态源码/构建产物（Static Analysis）与构建/类型检查（Build Verification），不新增前端测试框架 | Gate 4 已披露该缺口；2026-12-15 人工确认接受该边界，不要求补充前端测试设施或调整验收范围；不以人工项或 `UNVERIFIED` 替代 | 已接受边界（2026-12-15 人工确认；不阻塞 Gate 5） |
| 所有含 cases 的 manifest 在 Gate 5 freeze/lint 阶段因 `cases[].test_file` 尚未在磁盘存在而失败（历史阻塞项） | 原 `manifest.py` 的 `_fingerprint_covered`（freeze/lint 路径）要求每个 `cases[].test_file` 已在磁盘存在并可被 glob 匹配；测试源码只能由 `test-case-impl-agent` 在 Gate 5 后编写 | 已由独立变更 ARCH-CHG-0010 修复：指纹覆盖改为纯路径模式匹配（不要求文件在 Gate 5 前存在），并补充工具自测 | 已关闭（ARCH-CHG-0010，2026-12-15；不阻塞 Gate 5） |
| S-1 的 checks-only profiles（`red:S-1:*`、`green:S-1:*`、`final:S-1:*`）在含 cases 的 manifest 中被 reducer 判 `BLOCKED`（历史阻塞项） | 原 `reducer.py` 当 manifest 含 `cases` 且 profile 的 `test_file_hashes` 为空时报错 `no test file fingerprints recorded`；S-1 执行时测试源码尚未编写（S-1 仅创建 `.csproj` 骨架），指纹为空是正常情形 | 已由独立变更 ARCH-CHG-0010 修复：混合 manifest 中 checks-only profile 允许空指纹并记 `N/A`；S-1 无需调整步骤/指纹安排 | 已关闭（ARCH-CHG-0010，2026-12-15；不阻塞 Gate 5） |
| .NET 测试结果接入方式（S-2～S-9 cases）：原计划使用 `junit-xml` adapter + 测试根内 JUnit 转换夹具（历史阻塞项） | 原已注册 adapter 仅有 `junit-xml`/`exit-code` 且无 .NET JUnit logger 包；JUnit 转换夹具方案已被 2026-12-15 人工裁决否决 | 已由 ARCH-CHG-0010 交付并注册 `trx` adapter；本 manifest 的 27 个 S-2～S-9 case profile 改用 `trx` adapter，直接运行 `dotnet test --logger "trx;LogFileName=<artifact>.trx" --results-directory {{evidence_dir}}` 原生产出 TRX，零额外依赖；测试夹具与所有相关引用已删除 | 已关闭（ARCH-CHG-0010，2026-12-15；不阻塞 Gate 5） |
| 受保护历史文档/State/基线 commit 检查的范围限制（原风险确认项） | 静态检查基于 git 初始 commit 与工作树差异；State 文件由工作流合法修改、测试用例/manifest 本身为新增未跟踪文件，无法用「工作树未变」机械断言；`apps/*/dist` 属 `.gitignore` 产物，red 依赖已有基线产物 | 2026-12-15 人工确认：以初始 commit `18bdb6e` 为工作树差异基线；合法的工作流 State 文件修改不纳入静态不可变检查；`apps/*/dist` 属 `.gitignore` 构建产物，red 使用已有基线产物，green/final 先执行本步骤 `bv-build` 再执行静态检查 | 已确认（2026-12-15；不阻塞 Gate 5） |

> 测试只包含 Unit Test、Integration Test、Static Analysis、Build Verification 四类；不存在手工用例或 `UNVERIFIED` 测试结论。若某项必需验收标准、`FS-*` 或 Plan 步骤无法由四类覆盖（例如行为验收缺少可用测试设施且需要新增测试框架/工程），测试设计代理必须返回 `needs_input`，不得进入 Gate 5 批准；Gate 5 批准不能豁免阻塞。实现或最终验证阶段发现覆盖缺口时，由执行代理记为 `BLOCKED` 并路由回测试设计或上游。本文档与 manifest 已完成修订，无 `needs_input` 阻塞项（仅保留上表已接受的前端浏览器 UI 边界），`test_implementation_ready` 为是；Skill 可执行 freeze/lint/hash 并提交 Gate 5 批准。

## 8. 人工确认记录

- 审批结果、时间、审批人与意见以 State `.claude/workflow/state/ARCH-CHG-0009/test-cases.state.md` 的「审批记录」区为准，本文档不重复抄写。
- 确认内容至少包括：四类测试覆盖、测试范围与用例清单（含类型与覆盖意图）、**测试实现映射（测试根/测试文件/夹具/profile/预期结果/runner 指纹范围）**、test-manifest 及其规范 `manifest_sha256`、四类无法覆盖项与测试基础设施限制。
- 批准后用例的覆盖范围、类型、命令/profile、预期结果、测试文件范围或 manifest 发生实质变化，必须重新 freeze/lint/hash 并重新审批；不得在编码中静默修改本文档或 manifest。
- 2026-12-15 Gate 5 前人工裁决（修订依据，供审批参考；审批结果本身以 State 为准）：
  - 前端真实浏览器 UI 用户可见行为边界（AC-S20/AC-S21/AC-S23/AC-S24/AC-S25/AC-S26/AC-S27 部分）已接受：Gate 4 已披露、Gate 5 前再次确认；已映射用例仅覆盖后端语义、静态源码/构建产物与 typecheck/build 正确性，不新增前端单测/E2E 框架，该边界不阻塞 Gate 5（见 §7）。
  - test-evidence 工具缺陷已通过独立变更 ARCH-CHG-0010 修复并验证：`manifest.py` 指纹覆盖改为纯路径模式匹配（Gate 5 前不要求测试文件已存在）；`reducer.py` 允许混合 manifest 中 checks-only profile 空指纹；新增并注册 `trx` adapter（registry、parser、runner 接线与 85 个工具自测通过）。
  - 否决 JUnit 转换测试夹具方案：该夹具不引入，所有相关引用已删除；S-2～S-9 的 .NET case profile 改用 `trx` adapter，直接运行内置 `dotnet test <csproj> --logger "trx;LogFileName=<artifact>.trx" --results-directory {{evidence_dir}}`（cwd 为仓库根 `.`），主 artifact 为 `{{evidence_dir}}/<artifact>.trx`，selector 与 `required_ids` 保持不变。
  - 静态检查基线确认：以仓库初始 commit `18bdb6e` 为工作树差异基线；合法的工作流 State 文件修改不纳入静态不可变检查；`apps/*/dist` 属 `.gitignore` 构建产物，red 使用已有基线产物，green/final 先执行本步骤 `bv-build` 再执行静态检查。

## 9. 不涉及范围

- 不验证或修复：角色/权限/RBAC、刷新令牌/令牌轮换、SLO 全局登出、OIDC Discovery/JWKS、同意页、外部 IdP、非 SQLite 数据库、`fast-api/`、File 业务功能、新顶层目录、生产部署与 TLS/反向代理配置、旧 mock 数据迁移。
- 不新增前端单测/E2E/浏览器/视觉/可访问性/安全渗透等四类之外测试；不新增测试框架、NuGet 包或前端依赖；不修改 `vendor/vben`、历史变更记录、ADR 或已批准上游文档（S-14 仅更新其所有权内当前有效文档）。
- 不通过测试扩大产品实现范围（如补充刷新令牌、OAuth 客户端/白名单管理界面、角色权限等）。
- `trx` adapter 与 test-evidence 工具链修复（含 `manifest.py`/`reducer.py` 修改与工具自测）属于 ARCH-CHG-0010 的工具范围，本变更不修改工具代码，仅在测试契约中使用已交付能力。

## 10. 关联文档

| 关系 | 路径 |
| --- | --- |
| 需求 / Spec | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §2～§4；`docs/architecture/changes/0009-iam-sso-login-and-management.spec.md` |
| 功能拆分（Full） | `docs/architecture/changes/0009-iam-sso-login-and-management.features.md` |
| 技术设计 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` §6.1～§6.13；`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md` |
| Plan | `docs/architecture/changes/0009-iam-sso-login-and-management.plan.md` |
| 变更记录 | `docs/architecture/changes/0009-iam-sso-login-and-management.md` |
| 工具修复与 `trx` adapter | `docs/architecture/changes/0010-test-evidence-gate5-fixes-and-trx-adapter.md` |
| 测试 manifest | `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json` |
| 测试计划 / API 契约 | `docs/architecture/changes/0009-iam-sso-login-and-management.test-plan.md`；`docs/architecture/changes/0009-iam-sso-login-and-management.api-contract.yaml` |
| State | `.claude/workflow/state/ARCH-CHG-0009/test-cases.state.md`（待 Skill 创建/审批记录） |
| 证据 summary（运行态） | `.claude/workflow/evidence/ARCH-CHG-0009/evidence-summary.json` |
| 相关 ADR | `docs/architecture/decisions/0001-per-app-vben-vendoring.md`、`docs/architecture/decisions/0002-iam-oauth-pkce-jwt-tokens.md` |

