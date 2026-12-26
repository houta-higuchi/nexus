# 0132 工厂网关身份授权

[工单 32](../../../../.scratch/iam-authorization/issues/32-factory-gateway.md)功能变更，基线 `b047e7f1`。依照[实施批准](0002-implementation.md)和[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)实施。

## 变更背景

已登记的机器能够凭角色独立调用。工厂网关和独立设备还需要在正式上报时限制工厂，区分凭据主体与设备来源。

## 变更内容与范围

IAM 和 IAM Admin 在登记网关、独立设备时绑定工厂组织。沿用 AuthServer、机器角色、WebGateway 和服务决策，为受控上报目标提供来源校验和可追溯的授权结果。在隔离目标验证检测数据及文件上报。

## 不涉及范围

不部署现场网关，不实现应急、重放或要求上位机持有凭据。不改变 File 匿名联调、文件存储、目录与标签规则，不接入生产库或发布示例。

## 影响分析

IAM 机器表新增可空组织外键，旧网关和独立设备无合法绑定时拒绝上报，普通服务与外部应用沿用原行为。组织与机器资格在权威端复核，来源关系由目标业务服务持有。仅通过现有公开协议协作。

## 验证边界

T16 通过管理 API 登记机器与角色，再经真实 WebGateway、AuthServer 和目标服务观察触达、写入与审计。直连复核另从目标入口验证。管理页面通过浏览器验收登记数据。T21 构建受影响工程，检查架构、EF 快照与前端类型。

## 最终实施结果

已完成工单验证。登记时绑定单个启用的工厂组织，独立设备以台账编号作为专用客户端编号。授权阶段结合目标的受信设备台账复核工厂。审计分别记录机器主体、目标操作、工厂和设备来源。回归保留了原有服务同步及匿名联调边界。现场设备台账、真实附件和检测系统接入由业务目标负责，此次只接通公开协议与隔离验证目标。

### 登记契约

公开契约测试 `Factory_organization_is_accepted_only_during_machine_registration` 首次构建 CS1061，创建输入缺少 OrganizationId。只在创建输入接收可空标识后，IAM Application.Tests 的该项 1/1 通过。修改输入继续拒绝改绑。

### 来源约束

- 机器来源规则初次缺少组织参数及判定入口，出现 CS1729、CS1061。加入组织和网关条件后，FactorySourceTests 1/1 通过，覆盖跨厂、空来源、控制字符和无工厂存量身份。
- 独立设备以本机编号上报最初返回 false。要求组织匹配并与专用客户端编号完全相同后，FactorySourceTests 2/2 通过，仍拒绝同厂另一台设备。

### 持久化与目标复核

- EF 快照测试初次报告不能绑定 organizationId。映射可空外键后使用离线工厂生成 `20261225174804_MachineFactory`，检查迁移及快照仅增加该列、索引和限制删除的外键。工具 10.0.10 提示比运行时 10.0.11 早一个补丁版本。IAM EF Tests 5/5 通过。
- 公开目标客户端测试首次 CS0117，缺少 AuthorizeReportAsync。补充受信设备台账查询并要求服务决策确认本次工厂和来源，HttpClients.Tests 对应测试 1/1 通过。缺设备和归属不符拒绝，原普通同步的成功响应不能代替上报决策。

### 真实入口

- `Only_factory_machines_bind_to_an_existing_factory_at_registration` 首次隔离库请求未指定工厂，预期 400，实际 200。补齐登记、读取以及新调用复核。
- `DiskUploadTests.Anonymous_upload_requires_explicit_opt_in_and_a_test_environment` 2/2 通过。生产配置显式打开测试开关、测试环境未打开开关两种情况下，File 普通上传与分片会话均返回 401。
- 登记复测通过，同次另两项首次失败。受委派管理员登记二厂网关本应返回 403，实际 200。目标服务调用上报决策本应成功，实际 503。前者沿用已有管理委派，后者增加机器服务阶段的来源契约。
- 浏览器初次新增工厂网关时找不到组织选择器，实际 0，预期 1。登记弹窗接入已有组织列表，限定启用的工厂。
- 上报首次复测仍返回 503。测试目标把角色编辑用的 revision 传给了机器决策，未使用已发布目录版本。改为读取清单发布回执，服务端版本校验保持原样。
- 合入工单 38 和 35 后基线为 `a002455a`。IAM 集成工程构建通过，既有 PositionApiTests.cs 第 67 行 CS8604。IAM Domain.Tests 30/30、Application.Tests 23/23、EntityFrameworkCore.Tests 5/5、HttpClients.Tests 15/15 通过。IAM Admin 使用离线冻结锁文件安装，`corepack pnpm exec node --test tests/machines.test.mjs` 2/2、`corepack pnpm typecheck` 通过。

### T16 与 T21 验证

- 在 `aspnet-core` 使用 .NET 10，设置 `DOTNET_PROCESSOR_COUNT=2` 并清除 `Audit__RetentionDays`。以 `dotnet restore Nexus.slnx -m:1 --disable-parallel` 还原，`dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 构建。更正隔离服务的目录版本后增量构建该工程，未新增警告。
- `dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 176/176。使用 `dotnet vstest` 执行 IAM 集成项目生成的程序集，筛选 `FactoryGatewayTests`、`Gateway_and_target_verify_the_machine`、`IntegrationTests.Architecture`，9/9 通过。使用独立 PostgreSQL 和 Redis 容器、真实 AuthServer、IAM API 和 WebGateway 及受控上报目标。验证角色与工厂撤销、越厂授权、目标直连、伪造设备、无凭据、删除未触达、允许写入内容及审计。
- 按工单运行专项测试，未运行仓库全量回归。管理端浏览器测试使用本地 Vite、Chrome 和受控管理响应，服务端管理行为另由真实 HTTP 集成覆盖。
- 在 `apps/iam-admin` 执行 `corepack pnpm build`，生产构建通过。检查本次文档相对链接及 OpenAPI YAML 解析，均通过。
