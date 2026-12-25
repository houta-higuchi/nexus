# 0136 有效权限解释

## 变更背景

依据[实施批准](0002-implementation.md)和[工单 36](../../../../.scratch/iam-authorization/issues/36-effective-permissions.md)，管理员需要判断同一行可以查看却不能编辑的原因。

## 变更内容与范围

IAM 提供只读解释协议和管理页面，基于当前授权、角色来源、组织限制、强制策略与逐行字段决策解释特定操作。由业务模块在受控边界内解析记录，隔离商品用于验收。同步公开契约和功能文档。

## 不涉及范围

不修改授权，不签发许可，不实现候选变更模拟、通用审计检索或生产商品服务，不连接共享数据库。缺失业务关系不能降级为允许。

## 影响分析

复用 IAM 管理与审计资格、管理委派和真实执行计算。对超出管理或记录访问范围的查询统一隐藏详情。解释结果不能代替新请求鉴权。跨模块只使用契约，不引入业务表依赖。隔离商品的架构规则只允许使用框架协议和受限宿主适配。将本地受信记录解析接口和最小属性放入已有 Nexus.Application.Contracts 授权目录，不增加项目引用。

同步工单 25 后，为字段掩码描述传递与读取投影相同的项目和成员资格，避免项目成员实际得到掩码却被解释成明文。用公开 FieldPlan 接口补测同项目成员与非成员的掩码级别，实际授权仍以网关响应验证。

工单 40 接管后，管理与审计查询会收窄到细分操作。解释服务随真实列表操作重新判断用户、角色和审计访问资格，页面复用已接管的菜单权限。补测只有旧权限但细分操作已被撤销的情况。

## 已确认测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T18 通过隔离库、WebGateway 商品 HTTP、解释协议与受限审计查询比对行、字段与操作，验证越界、未知关系、撤权与无副作用。浏览器测试核对管理页面输入和结果，不代替后端授权验证。T21 执行受影响构建、架构检查、专项测试和前端类型检查。

## 最终实施结果

已完成工单 36 的 T18、T21。生产适配覆盖已登记的 IAM 用户资料列表、详情与编辑，隔离商品通过真实项目成员查询核对关系。新增[有效权限解释](../effective-permissions.md)和管理页面，两个入口复用同一当前授权决策。未增加授权、修改凭据或执行任何目标操作。依赖无法确认时返回无法确定。

### 实施范围与红绿记录

- 从 `4bf094e` 建树，按[工单](../../../../.scratch/iam-authorization/issues/36-effective-permissions.md)先写隔离商品 HTTP 对照。Roslyn 首次编译报 CS0234，缺少 Explanations。加入解释契约、服务、控制器、来源标记与受信行解析后，解释服务和测试源码独立编译通过。
- [用户资料网关用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UserFieldTests.cs)新增可写字段预期，首次编译报 CS1061，补齐 WritableFields 后通过。由用户目录投影主组织，无需提取联系方式。按声明字段逐个调用实际更新校验，禁止提交数据。审计只记录查询事件、结果与版本，不记录原值或路径。
- 反序列化专项最初接受伪造 projectMember。拒绝未声明的 JSON 属性后，原输入触发 JsonException，协议测试得到 400。权限分析路由静态检查最初找不到 `/explanations`，登记路由后通过。
- 同步 `b0386be` 的项目关系。字段掩码专项最初报 CS1501，增加项目参数后，同项目成员标为脱敏、非成员无掩码。业务方在单条查询中分别核对管理员和被解释者的关系。角色、组织、策略和强制限制来自当前决策路径。同一 IAM 查询使用可重复读。未增加表、对外服务或凭据。
- [商品协议用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/PermissionExplanationTests.cs)与用户资料、宿主装配首轮 6/7。项目关系条件须位于条件组中，修正测试输入后商品专项在新隔离库复测 1/1，通过查看与编辑对照、字段、角色裁剪、越界、关系失效和依赖中断场景。通用架构首轮 175/176，接口只读属性也需显式访问器，改用方法并重新构建。

### 验证

- `aspnet-core` 下清除 `Audit__RetentionDays`，设置 `DOTNET_PROCESSOR_COUNT=2`。通过主机串行队列执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 -p:NuGetAudit=false`，适配器接口修正后以 `--no-restore` 再次构建。两次均通过，既有 PositionApiTests.cs 第 67 行 CS8604 警告保留。
- `dotnet test test/Nexus.Architecture.Tests --no-restore -p:BuildProjectReferences=false -m:1` 复测通过 176/176。IAM 领域 ScopedRoleTests 和 MandatoryPolicyTests 通过 4/4，框架 FieldReadTests 通过 3/3。均为专项，无跳过。
- 在最终构建上执行 `dotnet vstest modules/iam/test/Nexus.Iam.IntegrationTests/bin/Debug/net10.0/Nexus.Iam.IntegrationTests.dll --TestCaseFilter:'FullyQualifiedName~PermissionExplanationTests|FullyQualifiedName~Published_profiles|FullyQualifiedName~IntegrationTests.Architecture'`，通过 7/7，无跳过。通过 WebGateway 验证缺少审计权限时请求没有到达业务端。资料变更后的解释版本与字段同步变化，商品真实查询和解释一致，未生成可用凭据。仅使用隔离库。
- `apps/iam-admin` 下使用 Node 24.19.0 和 corepack pnpm 10.33.4，离线冻结安装、`corepack pnpm typecheck` 和 `corepack pnpm build` 通过。浏览器入口使用 `corepack pnpm exec node --test --test-isolation=none --test-concurrency=1`，覆盖 explanations、mandatory-policies 和 role-features。首轮 4/5，搜索结果已渲染，但第一次点击时选项从页面消失，改为先操作已有按钮，显式聚焦并用键盘确认选项。
- 同步 `401a9af`，保留管理操作接管、候选排除和资料主组织限制。权限解释浏览器复测仍看不到搜索结果，下拉候选已挂载但持续隐藏。改为独立查询表单，选中结果后写入主体。接管测试未获审计列表权限时依然显示解释表单，改用已接管菜单的用户、角色和审计列表资格。
- [接管撤权用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/IamMigrationTests.cs)首次返回 200，预期 403。原始 IAM.Audit 授权仍有效但 IAM.Audit.List 已撤销。两处解释入口都通过同一 AdminDecision 核对用户、角色和审计列表资格，保留原有管理权限检查。分别仅保留角色列表或审计列表时，检查协议、网关和下游请求计数。
- IAM Admin 在接管版本上复测 explanations 浏览器用例 2/2 通过，无跳过。搜索选中具体用户、同一记录查看与编辑、拒绝或未知后旧字段清理、撤销审计权限后阻止进入页面均通过。浏览器用请求替身检验交互，服务端另行通过隔离库验证。再次执行 `corepack pnpm typecheck` 和 `corepack pnpm build` 均通过。
- `dotnet build modules/iam/src/Nexus.Iam.Application -m:1 --no-restore -p:BuildProjectReferences=false` 通过，零警告。随后同步 `98c8a12` 的隔离检索适配，确认商品解释注册保留，未改动检索逻辑。该合入无前端文件。
- 在 `98c8a12` 上重新构建 IAM 集成工程（`--no-restore -m:1`）通过，保留 PositionApiTests.cs 第 67 行既有 CS8604。用上述 vstest 过滤器追加 `|FullyQualifiedName~Management_switch_tracks_revocations`，隔离库复测 8/8。架构复测通过 176/176。均无跳过。分别撤销角色列表或审计列表权限后，直连返回 403，WebGateway 返回 403 且业务请求计数未增加。验证范围为受影响专项，未重复运行仓库全量回归。
