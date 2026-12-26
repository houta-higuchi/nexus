# 0003 统一授权审查修复

## 变更背景
[批准实施范围](0002-implementation.md)内，基线 228d5361 的审查发现最后管理员、用户披露和筛选缺口，以及查询、契约和页面规范问题。

## 变更内容与范围
修复 IAM 管理员保护、用户用途、模拟查询、分页、校验、映射、历史列表及空值告警。收拢框架决策请求、IAM 任务上下文、角色模拟变更及权限常量。

[工单 44](0144-retire-legacy.md)的全量回归补充发现 File 退役标记的父目录不存在时，存储漂移请求在进入存储校验前返回 500。仅调整标记探测，将无法确认磁盘目录的情况按现有存储不可用错误拒绝，禁止降级为未退役。验证原存储漂移和 Worker 不执行无证明任务。

全量后续发现缩略图重试测试移走整个根目录，期间需要读取任务状态。保留此公开用例。仅当宿主启动时未退役、可信站点会话复核也未退役且主体一致时，允许离线读取缩略图任务列表。禁止对直调、Worker、已退役入口或其他操作放宽。

## 不涉及范围
不操作生产，不调整已批准规则，不增加 File 或 Python 接入。

## 影响分析
用户字段与查询收紧，分页返回与 IAM Admin 同步升级。仅使用既有依赖。按已批准测试边界通过隔离 HTTP 检查实际响应和管理员交接，领域和契约检查输入约束，前端检查消费与交互，架构测试检查边界。

## 最终实施结果
审查修复及受影响专项验证通过。全仓验收由集成工作树另行记录。

### 审查项处理

- 角色分配、功能保存、角色删除、账号停用和删除、管理 API 覆盖沿用同一事务锁。切换后在事务内读取拟保存的直接永久角色合计功能，逐项应用实际管理规则，缺少可登录管理员则回滚。离线回退契约已关闭的操作保持关闭。新增双实例交接覆盖。
- 用户列表与详情的状态、时间、角色进入[用途清单](../user-profiles.json)和字段投影。集合先检查标记，避免经标量投影传递嵌套对象。用户名改为受控，明文和筛选分别判断。授权谓词下推到分页和总数计算之前，返回行再检查 CanQuery。原未登记列表保留现有输出。
- [模拟](../effective-permissions.md)按 256 条分批读取角色和成员。数据库查询计算平台身份、委派与资料可见性。基线增量覆盖全部条目，角色与成员各展示最多 1000 条，截断明确标记不完整。
- [六个列表](../../../../aspnet-core/README.md#组织与人员)使用 PageInput、PageResultDto，按授权后的查询统计总数。IAM Admin 选项、隔离 HTTP 和浏览器消费方同步更新。可代授角色和委派策略使用模块映射器。历史列表空页保持真实总数并终止加载。
- 解释、模拟、委派、强制策略、机器和批量覆盖输入补齐契约校验。管理委派实体自行拒绝单边、倒置和超精度时间。框架复用决策请求构造和状态校验，任务请求使用具名上下文，角色页复用完整 change，IAM 准入复用权限常量。PositionApiTests 反序列化结果按非空约定断言。
- 保留原审批边界。未使用生产环境，未改变既有 OpenAPI 路径、功能授权规则、旧审计列表和真实 Python 接入状态。

### 验证记录

- 基线隔离 HTTP 三项均失败。撤销唯一管理员核心功能返回 204，资料响应额外出现 isActive，组织返回数组而非分页对象。
- 新委派时间和输入契约断言分别先失败 1 项。修复后 IAM Domain.Tests 31/31、Application.Tests 24/24。通用架构 183/183，IAM 集成工程构建无警告和错误。管理端离线锁文件安装与类型检查通过。
- IAM 隔离 HTTP 首轮 9/10，管理员能力撤销、交接竞态、资料切换、组织分页、共享策略模拟及集成架构通过。用户名筛选出现 500，调整共用行参数的组合表达式，增加应用服务直调断言。重测 Published_profiles 1/1，直调与网关均在缺筛选许可时返回零项及零总数，补授后搜索成功，列表和详情不再包含隐藏管理字段。补验管理切换、回退后角色维护、原用户列表及委派 6/6。
- File 全量中 Original_disk_rejects 首次返回 500。Worker 缺失磁盘目录的新断言抛 DirectoryNotFoundException。将标记路径不可判定映射为现有 DefaultStorageUnavailable，保留根目录存在且无标记的原有行为。重测 Worker 1/1、存储漂移 1/1，普通和分片上传均为 503 且错误码正确，未创建错误目录。File 集成工程构建 0 警告 0 错误，通用架构复测 183/183。
- IAM Admin 使用 Node 24.19.0，Chrome 机器身份、工厂、角色功能、临时代理、委派和用户资料专项 6/6，生产构建成功。
- 缩略图离线回归保留原用例和完整磁盘撤下步骤。受信 HTTP 适配器按启动及当前会话双重确认旧站点任务列表资格，拦截器只在同一用户查询 Thumbnail 状态且磁盘目录缺失时允许继续，在数据库中按原权限查询。File 集成工程与 IAM 集成工程最新构建均为 0 警告 0 错误。复跑原始磁盘漂移和缩略图恢复用例 2/2，架构 183/183。
- 在 apps/iam-admin 执行 `corepack pnpm test` 全量 59/59，0 跳过，最终 `corepack pnpm typecheck` 通过。
- 最新退役发布和 Worker 复验 2/2。核对变更文档中 161 处相对路径，目标均存在。核对用户资料清单 11 个字段及用途引用，暂存差异空白检查通过。

## Standards

以下为修复前的审查报告，路径和行号对应审查时的版本。处理结果见[审查项处理](#审查项处理)和[验证记录](#验证记录)。

在 `iam-authorization` 以 `5448426` 为基线核对到 `228d5361`，共 620 个文件，无未跟踪文件。下文 IAM 后端路径以 `aspnet-core/modules/iam/src/Nexus.Iam.` 为共同前缀，编码约定指 `aspnet-core/docs/coding-conventions.md`。

### 规范问题（6 项，按同一根因合并）

1. **授权模拟循环查库且无界加载。** `Application/Explanations/ExplanationAppService.cs:107–126` 对每个关联角色执行 `await assignments.RoleNameAsync(id, ct)`，又对委派范围内每条符合前置条件的成员关系执行 `await references.IsPlatformAsync(member.Subject, ct)`。两者分别落到 `EntityFrameworkCore/Repositories/Roles/EfCoreScopedRoleRepository.cs:24–28` 和同目录 `EfCoreDelegationRepository.cs:28–31` 的数据库查询。前者第 102–125 行还把所有成员关系物化后才在应用层排序、过滤。20 条样本上限没有限制角色和成员数量。按 `aspnet-core/AGENTS.md` §6 和编码约定第 53 行，列表应在数据库过滤、投影和排序，避免循环查询与无界加载。建议批量查询角色、平台成员并在库内计算可见范围，基线和完整性标记需要的全量信息单独按稳定顺序分批处理。
2. **六个新列表未采用分页契约。** `Application.Contracts/Organizations/IOrganizationAppService.cs:10,28`、`Machines/IMachineAppService.cs:12`、`Roles/IDelegationAppService.cs:10`、`Roles/IRoleAppService.cs:10`、`Roles/IScopedRoleAppService.cs:11` 使用 `int? page` 与 `Task<List<…>>`。编码约定第 71 行要求按页码查询的新列表使用 `PageInput` 和 `PageResultDto`。同步更新控制器、应用服务和消费方，保留已有审计等旧接口的格式。
3. **基础输入校验放在契约层之外。** 编码约定第 72 行要求 Contracts 校验必填、长度、范围和基本字段关系。按 `Application.Contracts/<功能>/Inputs/` 核查，`Explanations/{CommitSimulationInput,SimulationInput,ExplainPermissionInput}.cs` 的基线必填、样本上限、记录长度等到 `Application/Explanations/ExplanationAppService.cs:86,94–96,175–180` 才检查。`Roles/UpdateMandatoryPolicyInput.cs` 的必填检查在 `Application/Roles/MandatoryPolicyAppService.cs:58–60`，`Roles/SetDelegationInput.cs` 的版本范围和时间配对检查在同目录 `DelegationAppService.cs:58–62`。`Machines/{CreateMachineInput,UpdateMachineInput}.cs` 角色数组上限在 `Domain/Machines/DomainServices/MachineManager.cs:59`，`Manifests/BatchOverrideInput.cs` 编码数组大小在 `Domain/Manifests/Entities/PermissionManifest.cs:119`。建议在契约中补校验，领域层保留业务不变量。
4. **管理委派实体未自行保护有效期。** `Domain/Roles/Entities/AdminDelegation.cs:16–31` 直接保存起止时间，构造者可传入单边或倒置的时间段。`Application/Roles/DelegationAppService.cs:58–64` 是当前的保护点。按 `aspnet-core/AGENTS.md` §2.1 第 1 条，单个聚合可维护的约束由自身维护。建议在实体构造或领域值对象中保护有效期，避免新调用路径漏检。
5. **普通 DTO 映射绕过 Mapperly。** `Application/Roles/RoleAppService.cs:62` 的 `new RoleDetailDto(r.Id, r.Name)`、同目录 `DelegationAppService.cs:39` 的 `new DelegationPolicyDto(p.Id, p.Application, p.Name)` 均为直接字段投影。按编码约定第 82–88 行，普通映射应使用 Mapperly 和模块级映射器。保留涉及字段脱敏、授权裁剪和敏感信息的显式映射。
6. **空页用本地数量改写服务端总数。** `apps/iam-admin/src/views/users/index.vue:481,649` 用 `historyTotal.value = result.items.length ? result.total : current.length` 控制加载按钮。并发变化时本地已加载数可能偏离真实总数。`apps/AGENTS.md:9` 禁止模拟总数。建议保持 `result.total`，用独立的末页状态或重新读取处理空页。

### 可能的代码异味（4 项，均为判断建议）

- **Duplicated Code** — `aspnet-core/framework/src/Nexus.Application/Authorization/DelegatedRead.cs:91–106` 和同目录 `TaskAuthorization.cs:79–93` 都有 `new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/decisions")`，并重复 HTTPS、凭据长度、认证头及 `Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.Conflict` 处理。可在该项目内复用请求构造和响应分类，保留不同的证明及计划检查。
- **Data Clumps** — `HttpApi/Controllers/Authorization/UserTaskDecision.cs:33–47,87–102`、`HttpApi/Controllers/Machines/MachineDecision.cs:113–127` 反复传递 `application, api, operation, stage, revision`。可在解析后构造一个具名请求上下文，减少同类型参数错位。
- **Data Clumps** — `apps/iam-admin/src/views/roles/index.vue:190–196,228–229` 将 `change` 拆成 `change.revision, change.features, change.scopes, …`，`apps/iam-admin/src/api/role-features.ts:71–74` 又组装为 `{ features, revision, scopes, machineSubjects, reads, policy, writes, exports, queries }`。可复用同文件的 `SimulationRequest['change']` 传入完整变更。
- **Primitive Obsession** — `Application/Authorization/AdminAccess.cs:194`、同目录 `AdminDecision.cs:57` 和 `Application/Explanations/ExplanationTrace.cs:35` 重复 `grants.Contains("IAM.Access")`。已有 `Application.Contracts/Permissions/IamPermissions.cs:7` 的 `IamAccess`，可直接复用。

**覆盖限制**　按文件清单分组扫描 .scratch 工单与规格 45、根文档 2、apps 79、aspnet-core 421、docs 73，重点复读授权、委派、分页、EF 查询、网关、File 和 Vue 表单相关片段。检查了变更 Markdown 中常规相对路径的目标，未校验所有锚点。没有逐行复核所有测试、生成迁移和快照，没有重跑构建或自动化测试，已由架构测试和格式工具覆盖的事项不重复列入。没有 fast-api 源码变更。

共 6 项规范问题、4 项判断建议。首要风险是权限模拟的查询次数和内存占用随受影响成员增长，预览和提交复核都会承担该成本。

## Spec

以下为修复前的审查报告，路径和行号对应审查时的版本。处理结果见[审查项处理](#审查项处理)和[验证记录](#验证记录)。

基线 5448426580303343b51b7086b591d0ce103d4dff，目标 228d5361。按 git diff --merge-base 5448426、git ls-files --others --exclude-standard 和 git log 5448426..228d5361 --oneline 核对，620 个变更文件，无未跟踪项。以 docs/iam/authorization/changes/0002-implementation.md 的批准范围解释 .scratch/iam-authorization/spec.md 及 issues 下工单。下列源码路径除特别说明外相对 aspnet-core/modules/iam/src。

### 实现与要求不一致

1. **高 · 切换后可以撤掉最后一名管理员的实际管理能力。** spec.md:51「始终保留有效的永久平台管理员及离线恢复途径」，工单 14:16「尝试禁用、删除、移除最后管理员或删除内置角色及核心权限均被拒」。Nexus.Iam.Domain/Roles/DomainServices/RoleManager.cs:47–49 仅在请求移除系统管理员角色时检查最后管理员。Nexus.Iam.Domain/Roles/Entities/RoleFeatures.cs:185 禁止给该内置角色配置动态功能，Nexus.Iam.Application/Authorization/AdminDecision.cs:127–130 切换后还需直接角色的功能。沿用 IamMigrationTests.cs:88–97、115–121 的唯一管理员持有系统管理员和 Recovery 的场景，切换后将其角色更新为仅系统管理员，CanRemoveAsync 不会运行，后续缺少管理功能。Nexus.Iam.EntityFrameworkCore/Repositories/Users/EfCoreUserDirectoryRepository.cs:36–47 也只检查内置成员、口令及锁定情况。应在同一事务核验变更后的有效管理能力，并覆盖移除附加角色、撤其功能及并发交接。
2. **高 · 用户列表与详情在字段投影后追加了未获准字段。** spec.md:192「未列出的字段不得由该用途披露或写入」，0002-implementation.md:13「未列入该用途的字段不得披露或写入」。docs/iam/authorization/user-profiles.json:16–30 的 List、Detail 仅声明用户名、姓名、邮箱及电话。Nexus.Iam.Application/Users/UserAppService.cs:182–196 只对四个字段投影，随后直接填入账号启用与锁定状态、创建和修改时间、最后登录时间及非委派账号可见的角色集合。仅获用户资料读取的主体无需额外字段许可即可读取这些值。应显式声明并检查业务字段，补测收窄字段上限后 HTTP 响应不含这些数据。
3. **中 · 用户名查询未检查筛选权限。** spec.md:136「写入、筛选、排序、统计和导出分别计算，服从强制上限」。Nexus.Iam.Application.Contracts/Users/IUserAppService.cs:10–14 没有声明 FilterFields，Nexus.Iam.Application/Authorization/RowGrants.cs:101–107 因此不生成此筛选能力。即便清单允许 filter，用途声明和实际分配仍需同时生效。Nexus.Iam.Application/Users/UserAppService.cs:175–178 将筛选项直接传到 Nexus.Iam.EntityFrameworkCore/Repositories/Users/EfCoreUserDirectoryRepository.cs:77–81 执行 Contains，未检查 CanQuery。应补测能看用户名但不能以其筛选的角色，检查结果及总数。

### 部分接通与验收限制

- 工单 43:8「授权后的浏览、上传、下载和批量操作保持预期」，0002 批准范围明确「未获规则支持的路径保持关闭」。aspnet-core/modules/file/src 下 FileEntry.cs:60–65 及 BatchAuthorization.cs:55–66 要求恰好一个读取或批量授权适配器。IFileReadGrants 和 IFileBatchGrants 仅在 FileMigrationTests.cs:216、FileBatchAuthorizationTests.cs:192 有测试实现。隔离验收可以运行，现有宿主在切换后无法直接提供上述读取及批量执行能力。0143-file-migration.md:27 已披露，属批准的部署限制，不能计为生产接通，也不应默认放开。
- spec.md:177「真实 Python 工程缺失时，相关集成验收记为 BLOCKED」。0142-retrieval-scope.md:43 已单列 BLOCKED，工单 42 只验证隔离契约，本次不将真实服务计入缺陷。

### 额外范围与核查局限

未确认存在越过批准范围的新增行为。按 P1–P3 清单、网关与组织，P4–P6 行字段执行与委派，P7–P8 任务与解释，P9 比对迁移及退役分组筛查文件与工单。重点静态追踪 IAM 用户、角色、管理切换、File 读取及任务，未逐行复核全部生成文件、前端、44 项工单的每条自动化证据或全部 OpenAPI 路径。未运行构建、数据库、迁移或集成测试，以上为源码推断。

修复前，Standards 共 6 项规范问题和 4 项判断建议，首要风险是授权模拟随成员规模增长出现大量查询和无界加载。Spec 共 3 项偏差（高 2、中 1），另列 2 项接入限制，首要风险是切换后可能撤销最后一位管理员的实际管理能力。
