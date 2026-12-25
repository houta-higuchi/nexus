# 0128 分级管理员与授权委派

已完成。按[已批准范围](0002-implementation.md)执行[工单 28](../../../../.scratch/iam-authorization/issues/28-delegated-admin.md)。

## 变更背景

分厂需要在集团指定的人、组织、角色、应用、数据策略与期限内代授业务角色。代授资格与业务访问资格独立。

## 变更内容

在 IAM 管理入口保存并复核委派，管理端按范围展示对象。限制越级、越期、越界与直接自授，复验管理员保底。

## 变更范围

IAM 六层、隔离迁移与集成测试、IAM Admin 页面及相关文档。

## 不涉及范围

不实现审批流程、工单 29 的复杂间接提权或跨应用代表调用，不操作真实库。

## 影响分析

沿用已有管理操作权限、组织角色、平台管理员保护与授权查询。委派不得向业务角色查询添加来源，不增加模块依赖。使用隔离库验证。

## 测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。真实管理页面和网关 HTTP 验证可见对象与代授。管理 API、业务授权协议和多实例请求补测直接提交、数据隔离、并发保底与审计。仅断言公开响应和可读取的结果。T21 覆盖架构、专项测试、类型检查和构建。

## 最终实施结果

已实现版本化管理委派、管理 API 校验、列表过滤与 IAM Admin 操作入口。未设过委派的人员沿用原管理权限，已有委派清空或到期后仍保留限制。系统管理员与受委派管理员不能兼任。工单 29 继续处理复杂间接提权。未操作真实数据库。

### 模型验证

基线 `a4eab11`。首个 T08 HTTP 测试编译缺少 SetDelegationInput（CS0246）。补齐契约并在 RowPolicies 后生成增量迁移 20261225094326_AdminDelegations，只增加管理委派表及管理员外键。EF CLI 10.0.10 提示运行时为 10.0.11。DbMigrator 构建 0 警告、0 错误，IAM EntityFrameworkCore.Tests 通过 5/5。迁移保留有记录时的降级保护，未演练降级。

### 首次委派

`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~DelegatedAdminTests` 首次补全契约与委派保存后通过 1/1。验证平台管理员保存及重读、受委派者拒绝覆盖、过期版本冲突与用户列表先过滤再分页。另有存量 PositionApiTests 第 67 行可空警告。

### 对象和期限上限

继续扩展同一测试，首轮组织列表多出二厂，Assert.Single 失败。分别限制组织、应用、角色、可代授角色、用户写入、组织任职、历史及撤销。复跑通过 1/1，包含跨厂人员、越级角色、永久或超出临时窗口的分配、全局分配与本人分配拒绝。明确允许窗口两端相等的子区间，提前撤销他厂的记录被拒。可控时钟移至结束点后首次请求被拒，拒绝审计可读。

### 代授与业务隔离

ProductFixture 真实网关商品读取及 IAM 管理测试初次编译缺少 DelegationPolicyDto（CS0246）。补齐平台管理员可用的策略选择器、代授前复核 IAM 管理权限、直接自授限制。首次将比较用作条件根节点返回 400，按已发布协议修正测试输入为条件组。复跑 `--filter FullyQualifiedName~Granting_business` 通过 1/1。员工此前查询返回 403，一厂代授后经网关仅读到 A、D。代授管理员本人读商品仍返回 403，不能自行新增系统管理员角色。共享策略未获准时不可见且直接引用被拒，授权后可引用，同时收回的代授资格即时生效。存量 RoleTests 的联合权限用例改由独立管理员建立初始授权，保留本人撤权与跨实例校验。

### 管理页面

新工作树默认 Node 20 首次安装无法生成 Vben stub，按应用 README 切换 Node 24.19.0、pnpm 10.33.4 后冻结安装通过，SSO 预构建通过。在 apps/iam-admin 下运行 `node --test --test-name-pattern=管理委派 tests/users.test.mjs`，首次找不到「管理委派」按钮（0 !== 1）。增加具名 API、表单、弹窗后重跑通过 1/1，校验加载失败禁用保存、起止配对和六组名单不串用。

### 浏览器与管理员保护

- 网关 Chrome 用例初次编译缺少 UserSummaryDto.CanDelegate（CS1061）。补齐平台管理员的入口标识、受委派者的角色选择器并完成 IAM Admin 构建。首次浏览器自动化在多选字段按 Escape 时连同弹窗一起关闭，改用实际选项和弹窗标题切换焦点。
- 并发用例首轮在提升有期限委派的人员为系统管理员时返回 204，预期 403。现沿用管理员事务锁，排斥同时保留委派记录和系统管理员身份。原有临时和岗位角色继续不计入保底。
- 合入集成分支 `1340c61` 后保留工单 34 的任务审计和本单的管理委派变更、拒绝分类。

### T21 前端验证

apps/iam-admin 采用 Node 24.19.0 和 pnpm 10.33.4。先后执行 `corepack pnpm build`、`corepack pnpm typecheck` 与 `corepack pnpm test`，构建和类型检查通过，测试 45/45，无失败、无跳过。受影响文档的本地相对链接均存在。

### 合入工单 26 的复验

在工单 26 集成版本 `a3ebea0` 上验证。于 aspnet-core 运行以下命令。只使用隔离测试容器。集成测试工程构建成功，0 错误，存量 PositionApiTests.cs 第 67 行 CS8604 警告 1 条。真实 WebGateway、Chrome 和两组独立会话验证了管理委派表单、受限用户列表、组织和可代授角色选项、写入后的分配历史与实际操作者。平台管理员在页面选择一厂及工厂主管，分厂在用户页无法看到二厂人员、组织、总部主管或全局分配入口。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1
dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1
NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~DelegatedAdmin|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Another_instance_observes_union_and_revocation_without_redis|FullyQualifiedName~Concurrent_membership_removals|FullyQualifiedName~Concurrent_disable_and_delete' --logger 'console;verbosity=normal'
dotnet test test/Nexus.Architecture.Tests --no-restore -m:1
dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-restore -m:1
dotnet test modules/iam/test/Nexus.Iam.Application.Tests --no-restore -m:1
dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore -m:1
```

专项首轮通过 11/12，包括浏览器与并发保底。高负载下商品用例第一次经网关读取时，后台请求取消，14.85 秒后收到 503，预期 403。未改代码、用例与超时设置，待同机其他任务暂停后执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter FullyQualifiedName~Granting_business`，新建隔离容器复测通过 1/1。架构 159/159，领域 23/23，应用 20/20，持久化 5/5，无跳过。
