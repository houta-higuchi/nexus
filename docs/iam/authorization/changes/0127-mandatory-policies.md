# 0127 强制策略与自定义扩展

## 变更背景

按[已批准范围](0002-implementation.md)和[工单 27](../../../../.scratch/iam-authorization/issues/27-mandatory-policies.md)实施 P6。工单 24 已能通过角色配置共享条件，仍需独立管理所有分支均须满足的公司与密级上限。

## 变更内容与范围

在 IAM 新增资源强制策略、独立管理资格、审计与版本通知。接入已登记的受控执行器和 Framework 行授权，使用隔离商品验证读写。在 iam-admin 增加策略管理。

## 不涉及范围

不引入普通角色显式拒绝、动态脚本、任意执行器加载或新的部署单元。不操作共享库和生产账号。分级管理、继承关系和通用间接提权防护分别由工单 28、26、29 处理。

## 影响分析

沿用应用锁、权限检查与策略变更通知。迁移基于 28 的 ccf929a 增量生成，新增策略表并保留已有数据。每个独立决策读取权威策略，本次快照用于旧值和拟写值。缺少执行能力时拒绝访问。无新增模块引用。

## 已确认测试边界

遵循[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T14 从公开行权限接口验证全量授权、无授权及扩展异常，不能代表持久化。T15 从 IAM 管理 HTTP、WebGateway 商品入口、允许查询的审计及浏览器表单验证治理、下一请求生效与越权失败。T21 在隔离环境执行受影响工程构建、架构、专项、前端类型检查与测试。

## 最终实施结果

工单树基线 1340c61，包含工单 24。已同步工单 26 和 28。按批准范围增加[资源强制策略](../policy-engine.md#资源强制策略)、独立管理资格、策略版本与审计，管理端通过资源编码读取并编辑公司 UUID、最高密级和已登记执行器。普通角色与执行器只能在强制条件内提供访问。隔离商品中的公司采用组织标识，密级使用服务端数据。未对现有应用自动创建策略，未给初始管理员自动授予专门权限。

策略存储独立于 API 覆盖和普通角色共享策略。清单仅发布执行器名称，已有清单协议仍拒绝内嵌 mandatory 与 mandatoryBindings。升级后若已绑定的执行器缺失或不再满足能力，授权时拒绝执行。平台管理员只能给他人授予专门角色，已设管理委派的账号不能维护全局上限。

### T14 策略版本与绑定参数

从 aspnet-core 运行 `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests -m:1 --no-restore --filter FullyQualifiedName~MandatoryPolicyTests`。首次报告 CS0246 缺少 MandatoryPolicy，补齐后 1/1 通过。冲突版本、空公司、无效密级不改变上一次成功保存的条件。

`dotnet build services/src/Nexus.DbMigrator -m:1 --no-restore` 通过，0 错误、0 警告。设计时生成 [MandatoryPolicies](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225095214_MandatoryPolicies.cs) 时 EF 工具 8.0.8 提示低于运行时 10.0.11。核对快照仅增加策略模型和应用外键，增量迁移含唯一索引与 DataPolicyChanged 事务触发器。

运行 `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests -m:1 --no-restore` 通过 5/5，含模型与迁移一致性。

### T14 行权限

`dotnet test framework/test/Nexus.Application.Tests -m:1 --no-restore --filter FullyQualifiedName~MandatoryRowTests` 首次编译报告 CS1739 和 CS1501，行授权缺少强制策略和可信字段。增加按资源取交集的数据库谓词与拟写校验后 1/1 通过。对全部范围列表和详情只保留同公司且满足密级的记录，缺失安全字段、旧值超限、目标超限和跨公司修改均拒绝，空授权分支不产生记录。

### T15 管理与执行

`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~Products.MandatoryPolicyTests` 初次在未获专门资格的请求得到 404，预期 403。补齐接口、强制策略和隔离商品映射后，读写限制、角色管理越权、旧版本冲突和下一请求生效的断言均已通过，审计查询仍返回操作者名称作为目标。将该事件加入受限详情允许列表后改用真实 IAM 管理接口为其他用户创建并授予独立角色，以专门管理员身份保存策略。

引入 IAM.MandatoryPolicies 资格时同步限制平台角色的新分配，防止普通角色管理员经平台角色取得代授资格。保留旧测试中对不可用候补和并发移除最后管理员的断言。候补平台角色由已有平台管理员授予，普通管理者代授返回 403。间接提权的完整检查仍由工单 29 负责。

同一 T15 命令重新构建后 1/1 通过。初始平台管理员、普通角色管理员不能直接修改，普通角色管理员无法新建含强制策略权限的角色。专门管理员通过 HTTP 创建、授予并登录，使用独立角色保存。实际网关列表先返回 A、B、C、D、F，配置后仅 D。超出密级的 A 与跨公司 B 均不能读取详情或更新。D 可编辑但不允许跨公司转移或跨公司新增。版本 2 放宽密级后下一次列表为 A、D。安全审计按身份、模块、资源和版本验证。

### T14 受控执行器

`dotnet test modules/iam/test/Nexus.Iam.Application.Tests -m:1 --no-restore --filter FullyQualifiedName~MandatoryPlanTests` 首轮因缺少参数的输入不可表达出现 CS1503。绑定入口改为显式拒绝空的公司、密级，管理端候选过滤未覆盖所属资源动作的执行器。复测 1/1 通过。模块附加偶数密级规则只能收窄结果，另一资源出现未知执行器、缺少参数或缺少 Edit 能力都会否决原本可执行的整份计划。

### T15 强制策略管理页

在 apps/iam-admin 使用 Node 24.19.0、pnpm 10.33.4。离线锁定安装后运行 `corepack pnpm exec node --test tests/mandatory-policies.test.mjs`，首次读取应用编码控件得到 0，预期 1。增加独立路由、表单与弹窗后 1/1 通过。浏览器使用拦截响应验证按资源读取、编辑回填、409 保留输入、放弃后重读与提交新版本。真实 HTTP 和隔离数据库由上面的管理与执行测试覆盖。

管理端 `corepack pnpm typecheck` 通过。首次 `corepack pnpm test` 与其他工作树的浏览器同时运行，宿主负载过高，主动停止本轮并等待空闲。该轮不计通过。

### T21 回归

`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore` 过滤 Products.MandatoryPolicyTests、Concurrent_membership_removals、Unavailable_substitute、IntegrationTests.Architecture 和 Role_editor_can_share。11/11 通过，无跳过。包含不可用候补、并发撤销最后管理员、共享条件、模块装配及真实接口描述。PositionApiTests.cs 第 67 行仍有既存 CS8604 警告。

在 1340c61 与 ccf929a 基础上运行 `dotnet test test/Nexus.Architecture.Tests -m:1 --no-restore`，159/159 通过。

### 工单 26 联合验证

同步 a3ebea0 后，新增强制策略与继承资源的交叉用例。首次执行 MandatoryRowTests 时，直接投影子项未提供主项公司与密级却能取得字段。修复后子项投影同时检验主项强制条件和主项用途范围，缺失映射时拒绝。对 `framework/test/Nexus.Application.Tests` 筛选 MandatoryRowTests 和 ResourceUseTests，4/4 通过。

商品网关首次请求超密级主项的明细得到 403，预期 404。继承查询未传递主项安全映射，导致该用途无法执行。补齐 FilterInherited 的主项公司和密级表达式，并将同一主项值用于子项字段校验。

同步 a3ebea0 后重新构建 IAM 集成工程，0 错误、既存 CS8604 警告 1 个。框架专项 4/4，网关 Products.MandatoryPolicyTests 和 Parent_and_direct_part 2/2 通过。读取密级过高的主项明细返回 404，放宽密级后同一请求成功，跨公司明细仍返回 404。普通角色管理员删除专门管理角色和给自己分配该角色均被拒绝。

### 管理资格与范围摘要

补充 Domain.Tests 的 MandatoryPolicyTests 和 ScopedRoleTests。首次检查岗位及组织来源时，摘要中出现了只允许直接全局角色提供的 IAM.MandatoryPolicies。实际管理操作原本只查直接全局角色。范围摘要同步限制后 4/4 通过，选择组织前后均不显示无效来源。

### 工单 28 联合验证

同步 3bedbc6，保留委派管理的角色分页、前置授权、分配检查、管理员锁和审计事件。分厂获准维护的共享策略没有资源强制策略的标识，不能据此查询或修改全局上限。扩展 HTTP 测试，验证原本已持有专门角色的用户进入分厂委派范围后的管理请求。

完整构建联合工程运行同一 T15 专项，新增管理委派后，原专门管理员查询全局强制策略返回 200，预期为 403。GET 和 PUT 都增加 DelegationAccess.RequireUnrestrictedAsync 检查。

利用已完成的依赖构建，串行运行 `dotnet build modules/iam/src/Nexus.Iam.Application -m:1 --no-restore --no-dependencies` 和同参数的 IAM 集成工程构建，0 错误，集成保留既存 CS8604。用 cmp 比较两处应用 DLL 相同后，重新执行 Products.MandatoryPolicyTests 和 IntegrationTests.Architecture。5 项架构检查通过。1 项网关测试在委派设置前查询策略遇到 503，未执行到新断言，该轮网关验证不计通过。

保持相同二进制、超时及断言，执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --no-build --filter FullyQualifiedName~Products.MandatoryPolicyTests` 单独重跑，1/1 通过。授予专门角色时可读取、修改策略，设置管理委派后同一账号 GET、PUT 都返回 403。

### 合并后的前端与回归检查

在 apps/iam-admin 设置 RAYON_NUM_THREADS=2、GOMAXPROCS=2，串行执行 `corepack pnpm typecheck`、`corepack pnpm test`、`corepack pnpm build`。类型检查、生产构建和全量自动化测试通过，46/46，无失败、跳过或取消。含强制策略冲突、管理委派和角色共享条件组。日志包含输入校验用例触发的提示和一次 ResizeObserver 未投递通知，测试未失败。

在集成基线 3bedbc6 上重新运行 `dotnet test test/Nexus.Architecture.Tests -m:1 --no-restore`，159/159 通过，未跳过。检查本工单涉及的 9 份 Markdown 文档相对路径和 `git diff --check` 通过。工单 27 的四项验收均完成。
