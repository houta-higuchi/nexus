# 0140 IAM 存量授权迁移

## 变更背景

按[工单 40](../../../../.scratch/iam-authorization/issues/40-iam-migration.md)和[实施批准](0002-implementation.md)，IAM 原管理操作共用大类权限，切换前要确认候选清单与原资格的差异，切换后要保留管理员恢复途径并防止回退扩大许可。

## 变更内容与范围

在隔离环境核对用户、角色、应用、客户端、会话与审计操作清单，接入 IAM 的实际授权入口，分批验证切换和回退，更新现行文档、测试与工单。

## 不涉及范围

不切换 File，不操作生产数据，不删除兼容路径或改动历史授权及审计，不扩大管理员数据范围，不提前执行 44 的退役。

## 影响分析

沿用 IAM 清单、角色、用户资料字段与比对能力。已接管操作须独立验证当前资格。无法证明兼容时关闭受影响入口。保持角色来源、管理委派、自我提权限制、最后管理员保护和离线恢复。无新增跨模块实现依赖。

## 已确认测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T20 通过隔离库与真实 WebGateway 验证公开管理请求及目标到达情况，补测直接调用和网关无法代表的离线比对、切换、回退及恢复。T21 构建受影响工程并运行架构与专项测试。

## 最终实施结果

已在隔离环境验证[管理操作和用户资料两批迁移](../iam-migration.md)。候选保留原行为，逐用户核验后由 IAM 服务和网关共同实施，页面按会话和记录资格展示。相容回退沿用当前角色及撤权，未获确认的操作继续关闭。保留管理员恢复入口、清单历史和安全审计。未变更生产授权，未切换 File。

沿用 39 的旧操作矩阵、43 的逐项切换判定和 21 的用户资料清单。新增资料详情不随查看功能自动放行。演练命令仅支持 Testing 环境，每批在同一隔离副本执行一次候选、接管、相容回退。操作人需自行保管外部评审依据，命令按主体、模块、修订和操作匹配。

### 基线与逐项记录

- 在工单工作树从 `b8e34d9` 起步，合并 `958c0a2`，复用 [GrantReport.CanSwitch](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Authorization/Results/GrantReport.cs)。检查 21、29、39 的管理入口、字段、委派、比对与恢复。未变更已批准架构。
- 按原操作和当前 HTTP 契约检查 23 个入口，首个缺少操作声明的为 IAM.User.Create。补齐 20 个声明，复用已有用户列表、更新、角色分配，按方法、路径、操作与清单对照 23/23 通过。网关目录的用户列表原返回 IAM.User.GetList。用真实控制器与路由编码独立编译复现后改为读取契约声明，复测返回 IAM.User.List。
- 隔离命令 `migrate-iam stage IamManagement 0` 在修改前的 DbMigrator 报 Expected recover-admin。此处用旧构建产物和不存在的套接字，未连接数据库。加入专用迁移命令和两个批次，沿用清单历史。独立编译首次 IamProfiles 支持检查返回 false，增加资料清单、独立详情门槛、范围和主组织确认后返回 true。回退版本检查先报 CS0117，再返回 1.0.1。实际迁移、页面和回退以集成结果为准。
- [菜单与操作](../../../../apps/iam-admin/tests/migration.test.mjs)单测首轮 ERR_MODULE_NOT_FOUND，引入会话菜单和按钮的判断后使用 Node 24.19.0 执行 `node --test tests/migration.test.mjs`，1/1 通过。用户模板静态检查首次缺少 User.Create，按项加入后七个受控操作均具备条件。浏览器通过模拟网关会话验证显示，真实网关和服务由后端专项验证。
- 首次编译独立检查未找到 IamMigration.Reserved。添加发布边界后，普通清单不能抢占原操作，既有分配角色试点仍可使用。同步至集成 `452a5f4` 后，IAM 集成工程 `dotnet build --no-restore -m:1` 成功，既有 PositionApiTests.cs:67 的 CS8604 保留。Domain.Tests 25/25、Application.Tests 21/21。
- 首轮 [网关演练](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/IamMigrationTests.cs)、网关协议及 IAM 集成架构 9/10。已核验管理员锁死、权限扩大、离线恢复、失败关闭、回退后撤权和 File 会话不变。资料切换后首个列表请求 503。用相同编译器独立复现数组 Contains 解析成 ReadOnlySpan 重载，预览表达式解释器无法构造该类型。改为 Enumerable.Contains 后相同输入返回 true。
- 通用架构 `dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 159/159。继续核查范围时，独立检查发现全局角色填组织范围却没有对应的来源组织也能通过原有检查。组织及子树范围改为必须具备组织来源后，原输入由 true 变为 false。补充在真实迁移命令中即使有审批也要拒绝的断言。
- 前端在应用根目录使用 Node 24.19.0 和 `corepack pnpm install --offline --frozen-lockfile`、`corepack pnpm typecheck`、`corepack pnpm build` 均成功。浏览器专项首次用相对路径触发 Sass NodePackageImporter 初始化错误，未执行页面断言。改为应用脚本使用的绝对路径。
- 同步 `4bf094e` 后构建期间合入 `b0386be`，旧编译任务未包含新增 ProductOptions，报 CS0246。随后按合并结果重新构建。解决 RowGrants 重叠部分时保留项目表达式，同时对资料行增加组织归属条件。新增业务选项是工单 25 的新能力，不纳入 39 冻结的旧版授权矩阵，再次核对存量 23/23。
- 合并后在 `apps/iam-admin` 执行 `corepack pnpm exec node --test --test-isolation=none --test-concurrency=1 '--test-name-pattern=迁移|试点用户|角色业务功能|接管后|没有用户管理权限|读取角色被拒|启停、解锁' "$PWD"/tests/users.test.mjs "$PWD"/tests/role-features.test.mjs "$PWD"/tests/migration.test.mjs`，7/7 通过。覆盖菜单资格、角色配置、角色分配、无权限路由、用户启停和解锁、资料字段及迁移后按钮。
- 同步 `b0386be` 后在 `aspnet-core/` 执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1`，0 错误，保留上述既有警告。执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~Profiles_need_ownership|FullyQualifiedName~Published_profiles|FullyQualifiedName~Assignment_retains|FullyQualifiedName~IntegrationTests.Architecture'`，8/8 通过。新资料切换、未绑定组织的范围拒绝、撤去归属后的列表和详情、原字段保护和双权限分配均验证。首轮 503 已消除。
- 合并后再次执行 `dotnet test test/Nexus.Architecture.Tests --no-restore -p:BuildProjectReferences=false -m:1`，通用架构 176/176。仓库隔离库、网关、浏览器用例分别运行，未执行全仓全量测试。
- 合入 25 后在 IAM Admin 应用根目录复跑 `corepack pnpm typecheck` 和 `corepack pnpm build` 均通过。核对 7 份新增或修改文档的 88 个相对链接、锚点和迁移步骤中的 JSON 示例，`git diff --cached --check` 通过。
