# 0137 授权变更影响模拟

## 变更背景

按[已批准范围](0002-implementation.md)和[工单 37](../../../../.scratch/iam-authorization/issues/37-change-simulation.md)，管理员保存前需要识别跨角色、组织和成员的授权变化。

## 变更内容与范围

IAM 角色功能和共享策略编辑增加候选模拟，复用已登记行解析、解释和授权决策，对照相同主体与记录的前后结果，分列无法确认的范围。IAM Admin 展示影响，按预览基线和候选内容校验提交。同步维护契约、现行文档和验收证据。

## 不涉及范围

不增加审批流、模拟凭据、生产商品宿主或真实数据库操作，不调整现有授权语义。

## 影响分析

模拟独立于生效授权、版本和决策缓存。沿用原提交权限、管理委派、并发校验和防自我提权。业务数据仅经已有公开契约解析，无新增跨模块依赖。

## 已确认测试边界

从提交基线 `a5653f9` 按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T18 通过隔离商品和真实 WebGateway 访问，比较预览、读取的授权版本、真实行与字段、越界拒绝、冲突及合法提交。管理页用浏览器交互测试，后端校验由独立 HTTP 请求覆盖。T21 运行受影响工程构建、专项与架构测试、管理端测试和类型检查。

## 最终实施结果

已完成 T18 和 T21 专项验证。IAM Admin 角色业务功能编辑增加[按样本模拟和确认提交](../effective-permissions.md#保存前模拟角色和共享策略)。服务在独立事务使用候选副本和受信记录，复用真实授权、字段和提权校验。按角色、组织、人员和样本返回差异。提交在原有锁内复核，旧预览不能覆盖新状态。只记录模拟审计，无授权或缓存写入。未增加项目引用或表。

接口最多比较 20 个样本，页面一次录入一个主体与操作的多个记录。未抽样、机器身份和无法确认的记录不能推定为许可。没有解释资格的角色维护者继续走原版本保存流程。本工单未扩大生产业务适配范围。

### 红绿记录

- 以隔离商品跨组织共享条件为例，先写 `PermissionExplanationTests.Simulation_compares_one_shared_policy_for_both_assignments_without_changing_live_access`。轻量 Roslyn 编译报告缺少 `SimulationDto`（CS0246），补齐契约后单独编译契约通过。测试源码独立检查不包含测试夹具，同时报告缺少 ProductFixture，最终以完整工程执行为准。
- 增加引用角色变化、提交与重放断言后，Roslyn 报告缺少 `CommitSimulationInput`（CS0246）。加入提交契约和写锁内复算后契约编译通过。网关用户资料用例补测字段收窄、缺少权限时业务请求数和更换候选自授的拒绝。
- 管理端先写 `role-simulation.test.mjs`，角色页面入口静态检查首轮找不到模拟和提交动作。接入表单、结果与基线后入口检查通过。该静态检查仅用于定位，浏览器和后端验收另记。
- 主机串行队列等待期间，低优先级执行 `dotnet restore Nexus.slnx --disable-parallel -m:1 -p:NuGetAudit=false` 通过。公开模拟路径复用解释的输入输出结构，运行 `uv run --offline --with openapi-spec-validator --with openapi-schema-validator --with pyyaml aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py` 通过。

### 同步与专项准备

- 管理端使用 Node 24.19.0 和 pnpm 10.33.4 完成离线冻结安装。模板静态编译通过。首次集成工程构建报告普通角色保存仍使用提取时遗漏的审计依赖（CS0103、CS0246）。恢复依赖后应用、IAM API 宿主和 AuthServer 增量构建零警告，集成测试工程通过。新用例的可空名称类型导致 CS8631，随后收紧样本类型。此前基线下角色和授权单元测试通过 10/10、7/7。
- 已合入 `ad82890`（工单 23）。角色页与保存服务均保留导出选项、导出授权与防自我提权检查。模拟和受控提交沿用相同字段，浏览器专项核对候选请求携带导出权限。解释主体的初始授权直接从数据库读取，基线与候选均不回填目标主体的 Redis 授权缓存。

### T18、T21 验证

在 `ad82890` 上验证。后端位于 `aspnet-core`，设置 `DOTNET_PROCESSOR_COUNT=2`，清除 `Audit__RetentionDays`。重型任务走主机串行队列。只使用测试夹具的隔离库。

- `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore` 通过，0 错误，仅保留原有 PositionApiTests.cs 第 67 行 CS8604。
- `dotnet test test/Nexus.Architecture.Tests -m:1 --no-restore -p:BuildProjectReferences=false` 通过 176/176。IAM Domain 和 Application 测试工程按 `FullyQualifiedName~.Roles.|FullyQualifiedName~.Authorization.` 过滤，分别通过 10/10 和 7/7。
- `dotnet vstest modules/iam/test/Nexus.Iam.IntegrationTests/bin/Debug/net10.0/Nexus.Iam.IntegrationTests.dll`，使用 `FullyQualifiedName~PermissionExplanationTests|FullyQualifiedName~Published_profiles|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Cross_configuration_edits` 筛选，通过 9/9，无跳过。
- [共享策略用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/PermissionExplanationTests.cs)模拟主管和员工两个角色、一厂和二厂两次分配。预热后真实商品仍为 C、D，编辑版本不变，候选为 A、B，未登记操作无法确认。员工角色单独发生变化时主管编辑版本仍相同，旧基线提交返回 409。刷新后合法提交成功，真实网关结果与同条件预览一致，重放返回 409。越界引用返回 403，不可见商品返回 404。
- [IAM 用户资料用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UserFieldTests.cs)未授审计权限时，管理端模拟和提交都在 WebGateway 返回 403，业务请求数为零。预览本人字段从脱敏收窄到隐藏不改变真实字段。替换候选为自授写权限，预览和提交均为 403。
- 在 `apps/iam-admin` 执行 `corepack pnpm typecheck`、`corepack pnpm build` 均通过。首次浏览器命令使用相对路径，Sass 加载配置时提示 ERR_INVALID_ARG_VALUE。按项目脚本换用绝对路径后重跑。
- Chrome 解释与既有角色编辑回归 5/5 通过。新增模拟场景首轮同时选中 API 和操作两个输入框，Playwright 严格匹配报错。改为精确定位 API 的占位文字，等待角色功能表单回填后填写样本。
- 后续快进 `b6ba3731`（工单 30）。新的协议读取计划不参与模拟的本地行计算，未改变前端。再次执行 IAM 集成测试工程增量构建通过，保留上述既有警告。角色及授权专项单测复跑 11/11、8/8，架构测试 176/176。扩展后的 OpenAPI 验证通过，涵盖清单和决策协议。隔离库 9 项结果取自 `ad82890`，未重复运行全量集成。
- 最新基线的 [Chrome 模拟用例](../../../../apps/iam-admin/tests/role-simulation.test.mjs)用 `corepack pnpm exec node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/role-simulation.test.mjs` 单独复测通过 1/1，无跳过。通过浏览器请求替身验证增减、未确认、导出字段保留、编辑后重新模拟、基线冲突与成功提交。真实服务端行为由上述隔离库 HTTP 测试覆盖。
