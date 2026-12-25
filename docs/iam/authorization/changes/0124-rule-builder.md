# 0124 可视化条件与动态变量

## 变更背景

按[已批准范围](0002-implementation.md)和[工单 24](../../../../.scratch/iam-authorization/issues/24-rule-builder.md)实施 P6。现有角色功能范围只能指定单一预设。

## 变更内容与范围

在 IAM 角色功能设置中按应用保存、修改与复用具名条件组。每次分配独立绑定当前用户、主组织、授权组织及祖先工厂，按业务日期计算时效。结果与原组织上限相交，供既有行权限入口使用。

## 不涉及范围

不接受脚本、SQL、服务地址，不假定项目关系已接入。不改动生产部署或共享数据，不代办业务选项、强制规则、解释等后继工单。

## 影响分析

沿用角色管理权限、应用锁、审计和事务，增加共享策略的持久化、版本与变更通知。策略引用独立于角色，授权时从权威库批量读取，避免跨实例复用旧结果。新增迁移只在隔离库验证，不增加模块依赖。

## 已确认测试边界

依据[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T14 通过领域规则公开入口验证多分配和可控时钟，不能代替数据库执行验证。T15 通过角色页面与管理 HTTP 验证配置、复用和非法输入，以网关商品查询验证执行效果。T03 通过第二服务实例验证共享策略变更后首次请求及独立角色。T21 串行构建、专项、架构及前端测试和类型检查。

## 最终实施结果

已完成本工单的开发与专项验收。角色范围引用同应用策略，支持树形编辑、当前用户和组织变量、业务日判断、按分配约束和跨实例即时收窄。取 Asia/Shanghai 作为本阶段业务时区，授权组织本身为「工厂」时作为最近工厂。编辑输入限制为六层、共 64 个节点，以限制表达式规模。多次分配在同一快照内复用模板并独立绑定。未接入项目关系或通用脚本。仅在隔离库验证，未修改共享环境。

### T14 领域测试

在 aspnet-core 中执行 `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests -m:1 --no-restore --filter FullyQualifiedName~RowConditionTests`。

1. 第一次构建报告 CS0246，缺少条件组与绑定上下文。补齐后 1/1 通过。一厂按主组织匹配，二厂只命中本人，独立部门缺少祖先工厂时无结果。
2. 第二次构建报告 CS1729，尚不接受可控时钟。按 Asia/Shanghai 在上下文创建时读取一次日期后 2/2 通过。UTC 15:59:59 到 16:00:00 跨业务日，两个主体的绑定互不污染。

### T15 角色功能与网关

`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~ProductPolicyTests` 首次运行在合法条件组写入时返回 400。工作树自 b1d2a4a 建立，生成迁移前同步至 66ceca1，包含机器身份的两条迁移。DbMigrator 构建 0 错误、0 警告。EF 工具 10.0.10 提示运行时为 10.0.11。核对新增迁移与快照，只增加策略表、索引、关联和版本通知触发器。

补齐持久化和角色功能契约、接入每次分配的条件计算后，同一命令 1/1 通过。空组、owner 的组织变量、未知变量、数字日期及额外 sql 字段均返回 400。角色管理接口为主管保存组合策略，员工回读并通过名称复用。真实网关只返回 A、C、D。

### T03 双实例收窄

首轮使用集成工程的 `dotnet build --no-dependencies --no-restore -m:1` 后 `dotnet vstest` 筛选 Shared_changes。另一实例无需通知即从 A、B、C、D 收窄至 C、D，旧策略版本返回 409。但未引用共享策略的 Reader 角色版本从 r1.1.1 变为 r1.1.2，导致独立编辑也会冲突。将角色版本改为只计算已引用策略，运行时按授权来源批量读取关联策略，缺失引用时拒绝。

`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~Shared_changes` 重建并复测，1/1 通过，两个角色的收窄、独立导出、引用者版本及独立版本都符合预期。

### T15 角色页

在 apps/iam-admin 使用 Node 24.19.0 和 pnpm 10.33.4，`corepack pnpm install --frozen-lockfile --offline` 成功。用 `corepack pnpm exec node --test --test-name-pattern='共享条件组' tests/role-features.test.mjs` 验证页面。首次缺少「编辑共享策略」入口，实际 0，预期 1。把条件树作为独立的递归字段接入原有 useForm 及 useModal 后 1/1 通过。浏览器拦截管理请求验证同一结构的组合策略、另一角色仅引用与修改时提交策略版本。真实 API、数据库执行与第二实例由上述 HTTP 专项覆盖。

### T21 构建与专项回归

- 基线 66ceca1 下，iam-admin 的 `corepack pnpm typecheck` 通过。在 aspnet-core 设置 `DOTNET_PROCESSOR_COUNT=2` 并清除 `Audit__RetentionDays`。以 `dotnet test <工程> -m:1 --no-restore` 串行运行 Nexus.Iam.Domain.Tests 23/23、Nexus.Iam.Application.Tests 20/20、Nexus.Iam.EntityFrameworkCore.Tests 5/5 和 Nexus.Architecture.Tests 159/159。已有集成工程 PositionApiTests.cs:67 的 CS8604 警告仍存在。
- 补测与工单 20 的联用。通过角色管理 HTTP 引用同一个策略，主管角色同时拥有商品卡片成本的明文读取权，员工角色没有。合并前 Role_editor_can_share 专项在字段授权 PUT 返回 400，先前的网关列表通过。
- 同步集成基线 `963fbc2`，沿用字段、机器及共享策略配置和商品夹具。按每次分配绑定条件后用于行权限和字段匹配，保留对清单、授权组织与选中组织的限制。用 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore` 构建，0 错误、1 条上述既有警告。随后对集成 DLL 使用 `dotnet vstest` 筛选 ProductPolicyTests、ProductFieldTests、ProductScopeTests、Machine_roles_require、IntegrationTests.Architecture 及 One_list_limits，11/11 通过。两角色复用组合，商品卡片 A、C、D 可见。主管来源的 A 返回成本 3000，员工来源的 C 不含成本字段。
- 合并工单 20 后，在 apps/iam-admin 执行 `corepack pnpm typecheck`、`corepack pnpm test`、`corepack pnpm build`。类型检查、生产构建成功，44/44 通过、无跳过，含原角色与共享策略用例。
- 同步工单 08 至 `23a8e5f`，重新 `dotnet restore Nexus.slnx -m:1 --disable-parallel`，架构工程重建并复测 159/159。对集成工程执行 `dotnet build --no-restore --no-dependencies -m:1`，核对测试目录的 Nexus.Bff 和 Nexus.HttpClients 程序集与当前构建一致，`dotnet vstest` 再次筛选 ProductPolicyTests，2/2 通过。未重复解决方案全量回归。
- 核对新增记录的功能目录、变更涉及 Markdown 的相对路径和 `git diff --check`。
