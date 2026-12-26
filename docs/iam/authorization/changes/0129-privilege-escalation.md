# 0129 跨配置防自我提权

按[已批准实施范围](0002-implementation.md)执行[工单 29](../../../../.scratch/iam-authorization/issues/29-privilege-escalation.md)。

## 变更背景

直接自授已受限制，但管理员仍可能通过任职、共享授权和 API 映射扩大自己的有效资格。

## 变更内容

在管理配置写入前检查操作者的直接和间接受益情况。一次提交按整体判定，拆分操作逐次复核，失败保留受限审计。允许非受益且具备资格的独立管理员办理。

## 变更范围

IAM 配置写入与授权查询、集成测试、现行文档和工单证据。

## 不涉及范围

不建设审批引擎、模拟页面或迁移工具，不变更离线恢复流程，不操作真实库。

## 影响分析

复用管理委派和现有事务、审计，保持模块边界。共享配置变动若无法证明在范围内则拒绝。未增加跨模块依赖。

## 测试边界

遵循[已确认测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，逐项红绿。T08 从真实 IAM Admin、WebGateway 和直接管理 API 提交，核对公开响应、配置重读、权限结果及可读取的审计。页面覆盖交互，直接调用补测批量和拆分提交。T21 构建受影响工程，执行专项测试和架构检查。仅用隔离库。

## 最终实施结果

已按批准范围实现并通过专项验证。沿用现有 IAM Admin 和管理接口，拒绝发生在应用服务，页面与直接调用一致。新增检查覆盖直接角色、组织和岗位来源、共享策略、强制策略、API 批量与拆分覆盖。复用受限拒绝审计，未改离线恢复和管理员保底逻辑。未增加数据库表、迁移或跨模块依赖。

无法证明收窄的行范围改写、编辑本人引用的共享条件以及改变本人已能使用的 API 功能组合均保守拒绝。独立管理员仍要通过原管理权限和委派范围校验。没有引入模拟或审批流程。本工单只执行相关专项，未重复整套回归。

### 基线与测试准备

- 以集成分支 `0db2b49` 为基线，已包含 07、27、28。核对管理委派、岗位、组织角色、目录和强制策略。已有成员调动及岗位编辑能拒绝本人新增岗位与本人岗位新增角色，但拒绝路径未复用委派审计。现有全局分配允许本人撤权，继续保留这条路径。
- 在 aspnet-core 下执行 `DOTNET_PROCESSOR_COUNT=2 dotnet restore Nexus.slnx -m:1` 通过。后续测试均清除 `Audit__RetentionDays`，仅使用测试夹具启动的隔离服务和数据库。
- Node 24.19.0、pnpm 10.33.4，在 apps/sso、apps/iam-admin 分别执行 `corepack pnpm install --frozen-lockfile` 通过，Vben stub 文件存在。首个 T08 用例随集成工程编译通过，存量 PositionApiTests.cs 第 67 行 CS8604 警告。因主机负载过高，编译后曾暂停测试进程，负载回落后继续。

### T08 本人角色

- 负载回落后继续运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~PrivilegeEscalationTests`。首轮 Reader 加入 IAM.Users 预期 403，实际 204。增加直接、未撤销未结束的组织分配（含待生效）及启用岗位来源检查，仅当新增权限时限制本人编辑。
- 同一筛选复跑 1/1。拒绝后角色配置保持不变，平台管理员可读到 DelegationDenied，随后由其提交相同内容，原操作者可立即访问用户列表。

### T08 商品可见范围

在同一隔离商品环境中，配置一厂主管、二厂员工和单独授予的强制策略管理资格。先确认读者只见商品 D。通过真实网关和另一台 IAM API 分别提交调岗、主组织、移动组织、借其他角色修改共享策略、本人组织角色范围和强制策略。核对各项状态、版本、可见范围，再由非受益管理员提交相应变更。

- `--filter FullyQualifiedName~Cross_configuration_edits` 首次返回 403、204、204、204、409 等，主组织、组织树与共享策略实际已改变，导致随后提交的本人角色版本冲突。已将管理事务锁扩大到任职、组织移动与强制策略保存。共享策略保存前用应用与完整策略值读取引用角色，检查是否涉及本人的角色或委派名单外的角色。
- 同一商品筛选复测 1/1，六项请求均返回 403，任职与角色版本不变。独立管理员调整共享条件及强制策略后可见商品由 D 变为 A、D，组织调整也能正常提交。

### T08 API、委派与批量保存

- `--filter FullyQualifiedName~Catalog_changes_check` 首次批量重映射含一项本人可受益的入口，预期 403 实际 200。单个、批量覆盖统一在管理员事务锁和目录锁内比较前后生效规则。以调整前后的关联功能和强制功能定位受影响角色，委派不能覆盖时拒绝。复用 FeatureRule 的功能表达式判断。
- 同步集成分支 `8dfc502`，包含 33、39。为 Chrome 准备资源，在 apps/sso、apps/iam-admin 各自根目录执行 `corepack pnpm build` 通过。未修改前端源码。

### T21 与 Chrome

- `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 成功，0 错误、1 条原有 CS8604。随后 `NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~Catalog_changes_check|FullyQualifiedName~RoleBrowserTests.Access_only'` 通过 1/2。批量覆盖拒绝后版本仍为 r1，无任何已写覆盖。停用时写入新关联后，本人不能重新启用，第二位管理员可恢复。委派缺少受影响角色时禁止编辑，保留受限拒绝审计。
- Chrome 首轮在原新增角色断言等待 BrowserViewer 时达到默认 5 秒上限，网关 POST 204 约 3.45 秒，列表尚未刷新。将相关异步页面断言等待上限调整到与原登录等待相同的 30 秒，新增本人角色授权场景同时断言实际 PUT 403、页面错误提示及重读结果。
- 单独复测 `NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 -p:BuildProjectReferences=false --filter FullyQualifiedName~RoleBrowserTests.Access_only` 通过 1/1。Chrome 通过 IAM Admin 角色管理页向本人新增 IAM.Users，实际 PUT 为 403，弹窗提示无权操作，刷新后 IAM.Users 仍未授予。本人主动撤权返回 204。
- `dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 通过 159/159，`dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-restore -m:1` 通过 25/25，`dotnet test modules/iam/test/Nexus.Iam.Application.Tests --no-restore -m:1` 通过 21/21。

- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 -p:BuildProjectReferences=false --filter 'FullyQualifiedName~Cross_configuration_edits|FullyQualifiedName~IntegrationTests.Architecture'` 在生产依赖已构建且未再变化的条件下通过 6/6。包括 IAM 六层依赖、权限、容器解析、API 描述和商品场景。补测显式委派管理员仅有一个引用角色时被拒，商品仍可见 A、D。补齐第二个引用角色后原请求成功，仅见 D。
- `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore -m:1` 通过 5/5。测试使用独立资源，未连接真实环境。变更记录、工单和领域文档本地链接检查通过，Git 空白检查通过。
