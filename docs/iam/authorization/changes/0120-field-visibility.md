# 0120 逐行字段读取与脱敏

## 背景

按[实施批准](0002-implementation.md)和[工单 20](../../../../.scratch/iam-authorization/issues/20-field-visibility.md)，在[商品行过滤](0115-product-scope.md)基础上按命中分支保护输出，避免同页记录跨组织泄露。

## 变更内容与范围

在通用授权框架实现读取合并与内置掩码。IAM 校验角色用途字段配置，沿用原有版本、审计与执行快照。隔离商品列表、详情和 IAM Admin 角色页及测试页面验证返回值与行操作。

## 不涉及范围

不部署商品模块或开放生产入口，不改真实业务库，不把操作提示用作授权。字段写入、筛选统计、派生、导出和用户表单由后续工单实施。

## 影响分析

沿用已序列化的角色用途配置和现有模块边界，不增加表或模块引用。旧角色对普通字段继承用途上限，其余字段默认关闭。只写字段不可通过普通授权开启。

## 已确认测试边界

按[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)及工单，T12 通过公开字段决策与输出验证分类、逐行合并和掩码，不测内部调用。T13 通过角色管理 HTTP、真实网关隔离商品响应、直接提交与审计查询、管理端浏览器验证配置、列、详情和按钮。T21 构建受影响工程、执行专项与架构测试及前端类型检查。

## 最终实施结果

已按批准范围实施并通过专项验证。沿用角色用途配置和审计，不新增表。隔离商品使用独立字段列表与详情接口，保留原行过滤用例的名称列表契约。未部署商品模块或写入共享环境。

### 红绿记录

1. T12 横跨两厂的两份授权。首次运行 [FieldReadTests](../../../../aspnet-core/framework/test/Nexus.Application.Tests/Authorization/FieldReadTests.cs) 缺少 FieldPlan（CS0246）。加入按记录命中条件及字段分类、白名单处理后 1/1 通过。验证组织外的明文成本不能贡献许可，普通未声明字段及系统保护字段隐藏。
2. T12 合并、交集及脱敏。首次缺少掩码参数与 Intersect（CS1501、CS1061）。支持 Phone、Email、IdCard、BankCard、Name、Fixed，冲突隐藏，未知掩码及数值类型不能输出掩码字符串。复测 2/2 通过，含可见 null 及掩码上限。命令为 aspnet-core 下 `dotnet test framework/test/Nexus.Application.Tests -m:1 --no-restore --filter FullyQualifiedName~FieldReadTests`。
3. T13 [商品 HTTP 专项](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductFieldTests.cs)首次在角色响应读取 `readOptions` 时失败。接入角色读写、授权快照和隔离商品投影后，修正分页类型命名空间冲突。角色保存与回读已生效，首次 GET 列表仍收到 503，使用同一 DLL 重跑复现。隔离宿主错误定位到决策阶段表达式解释器的泛型校验，改用 `Enumerable.Contains` 并移除临时跟踪。

   `dotnet build modules/iam/src/Nexus.Iam.Application -m:1 --no-restore --no-dependencies` 后 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore -p:BuildProjectReferences=false --filter FullyQualifiedName~ProductFieldTests` 通过 1/1。两厂共四行，主管可见 3000 和 null，员工字段省略，号码返回 138****5678，详情无许可时隐藏，直接加载编辑 B 返回 403、D 成功。撤销后下一次 GET 即隐藏成本，审计存在 RoleFeaturesChanged 且不含手机号原值。

4. T13 角色配置浏览器用例修改后，原页面未显示已选「脱敏」。从角色响应生成每个字段的选项，按用途回填与选择，保存时移除未配置范围的字段。iam-admin 下 Node 24.19.0 配合 corepack pnpm 10.33.4 冻结离线安装，`corepack pnpm exec node --test tests/role-features.test.mjs` 复测 1/1 通过，包含版本冲突重试。

5. T13 [商品浏览器用例](../../../../apps/iam-admin/tests/product-fields.test.mjs)首次等待 A 行的 3000 超时。在 iam-admin 的 tests 目录添加独立 Vben 表格宿主，以 `corepack pnpm exec node --test tests/product-fields.test.mjs` 复测 1/1 通过。使用与网关验收相同的字段语义拦截请求，验证列消失、可见空值、详情不复用列表值和编辑加载再次拒绝。生产路由没有商品页。

### 集成验证

同步工单 16 和集成基线 `b1d2a4a`，保留商品写入的默认归属、写入字段白名单和并发控制，合并三个授权类的构造及决策参数。没有新增数据表。

同步工单 31 后以 `66ceca1` 为基线，合并同一角色表单、读写契约、领域校验及浏览器测试。保留机器种类、本人范围限制和审计。首次类型检查指出测试宿主的分页参数缺少类型（TS7031），补充页码、页长类型后通过。工单 31 合入时停止旧基线的前端回归，重新在合并后代码上执行类型检查、测试与构建。

- 在 apps/iam-admin 下按顺序执行 `corepack pnpm typecheck`、`corepack pnpm test` 和 `corepack pnpm build`。类型检查通过，浏览器 43/43 通过、无跳过，Vite 生产构建通过。角色页测试覆盖同时提交机器种类和读取级别，机器种类与本人范围冲突时零写入。
- 在 aspnet-core 下设置 `DOTNET_PROCESSOR_COUNT=2` 并清除 `Audit__RetentionDays`。先执行 `dotnet restore Nexus.slnx -m:1`，随后按工程运行 `dotnet build <工程> -m:1 --no-restore`。IAM 集成、通用架构、框架应用测试和 File 集成四个工程及依赖全部构建通过，只有既有 `Organizations/PositionApiTests.cs:67` 的 CS8604 警告。
- 对本次构建的 DLL 执行 `dotnet vstest`。Nexus.Architecture.Tests 159/159 通过，含普通商品方法不得直接引用当前主体、租户、组织与权限的限制。Nexus.Application.Tests 筛选 `FieldReadTests` 2/2 通过。
- IAM 集成 DLL 筛选 `FullyQualifiedName~IntegrationTests.Products|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~MetadataDiscoveryTests|FullyQualifiedName~List_requires_current_permission_and_exposes_only_profile_and_status|FullyQualifiedName~Create_and_edit_validate_required_fields_and_unique_contacts|FullyQualifiedName~Gateway.FeatureGrantTests`，40/40 通过、无跳过。包括原行过滤、写入及并发、用户列表不返回密码、创建密码不进审计、清单发现、角色网关与模块装配。
- File 集成 DLL 筛选 `StorageCredentialsTests`，1/1 通过。清除 `NEXUS_FILE_TEST_S3` 和外部 S3 连接配置，使用隔离 PostgreSQL 与回环地址，验证创建、列表、错误和记录日志无原始只写凭据。未执行真实 S3 写入、轮换或解决方案全量回归。
- 检查本次变更 Markdown 的本地链接、章节锚点、功能目录及 `git diff --check`。
