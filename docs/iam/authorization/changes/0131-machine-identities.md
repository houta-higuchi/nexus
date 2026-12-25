# 0131 机器身份独立调用

工单 31 已完成验证。基线 `3fe9696`，按[已批准范围](0002-implementation.md)和[工单 31](../../../../.scratch/iam-authorization/issues/31-machine-identities.md)实施功能变更。

## 变更背景

同步服务与外部集成需使用自身身份，客户端归属和允许访问的目标分别核验。

## 变更内容与范围

- IAM 登记机器及专用 OAuth 机密客户端，机器按角色获得目标准入和功能。角色按应用限制机器种类及适用变量。IAM Admin 维护绑定、角色和状态。
- AuthServer 沿用 OpenIddict 令牌端点，启用受限客户端凭据授权。独立机器站点网关与目标分别通过已批准的决策协议复核主体、受众和显式声明的操作。
- 继承工单 15 角色范围迁移后生成 IAM 增量，更新现行接入文档与验收记录。

## 不涉及范围

不改变浏览器登录和用户授权语义，不分配裸 API，不实施委派、工厂归属、任务身份或未适配的数据执行。不连接共享库、发布服务或更改真实凭据。

## 影响分析

沿用现有六层、宿主与协议。新增 IAM 存储需先迁移，存量角色未明确开放时拒绝机器。每次决策读取权威状态，机器不能沿用浏览器会话。客户端密钥仅创建时显示，审计不含凭据。

## 验证边界

按[规格 Testing Decisions](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与 T16、T21 逐项红绿。管理 HTTP 和 AuthServer 检查绑定、令牌及变更，真实 WebGateway 外部请求检查转发和拒绝，目标独立决策检查直连及撤权，审计查询检查主体。页面集成检查选项和保存，不替代后端复核。仅隔离 PostgreSQL、测试宿主。执行受影响 .NET 构建、专项集成测试、架构检查和 iam-admin 测试、类型检查、构建。

## 最终实施结果

完成机器身份、专用 OAuth 客户端、按应用和机器种类授予的角色、独立决策和两处管理页面。[接入说明](../machine-identities.md)列出表单字段、角色限制、凭据和部署配置。仅启用显式声明且不需资源计划的同步调用。需要行、字段或组织归属的操作继续拒绝，后续工单接入各自执行器。客户端在登记时创建并固定绑定，不能把 Web 客户端转成机器。未改变浏览器凭据流程。

按测试顺序分两条迁移，保留工单 15 的增量和快照。发布及回退注意事项见[持久化说明](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md#机器身份)。

### T16 逐项验证

1. 角色适用主体。新建隔离库和真实管理会话，提交带 `machineSubjects`、`all` 的合法请求，旧实现返回 400。补齐角色范围的主体约束，禁用与 `self` 的组合，改用按应用保存的机器种类数组。
   `Machine_roles_require_an_explicit_subject_and_cannot_bind_user_only_scopes` 回读 service 成功，self 保持 400。EF 10.0.10 工具对运行时 10.0.11 有补丁版本提示，检查生成的 MachineRoleSubjects 仅添加可空数组。
2. 专用客户端。新增 `Only_the_bound_client_can_request_tokens_for_approved_target_applications`。普通用户最初访问管理接口返回 404，预期 403。接入管理应用契约、MachineIdentities 迁移和 AuthServer 的 client_credentials 分支，客户端所属和目标应用分别读取。
   首次复测原有客户端列表返回 500，改为 EF 在分页前排除机器并投影 Web 客户端展示字段。令牌端点使用内建 audience 参数时返回 400，保留 OpenIddict 校验，动态目标改为专属表单字段 `target_application`，由 AuthServer 设置资源受众。一次新库初始化遇到 Npgsql SSLRequest 非预期响应，重建隔离库后 `Only_the_bound_client_can_request_tokens_for_approved_target_applications` 通过，覆盖 IAM 与 File 分别签发、错受众、无角色客户端、错密钥、浏览器客户端、停用和 Web 列表隔离。
3. 网关与目标。新增 `Gateway_and_target_verify_the_machine_again_for_every_independent_sync`，初始目标服务缺少 MachineAuthorization，构建 CS0234。接入受限机器站点与执行器后，WebGateway 检查发现隔离 Redis 配置缺失，复用 TestEnvironment 启动隔离 Redis。专项 1/1 通过。错受众、用户证明与未允许机器的入口均未触达目标。成功同步后撤销角色，网关与直连都拒绝，重新分配后恢复。停用后同一令牌无法继续调用。审计可见机器 ID 和操作，未出现访问令牌。
4. EF 模型。两个迁移均在隔离 PostgreSQL 应用，`dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore -m:1` 5/5 通过，含模型快照检查。先提交已验证的 EF 增量供后续工单生成迁移，剩余代码及验证单独提交。
5. 角色管理页。浏览器在角色业务功能中未找到内部服务选项（0，预期 1）。在工单 15 的范围表单上增加机器适用种类与提交前校验，`corepack pnpm exec node --test tests/role-features.test.mjs` 1/1 通过。勾选内部服务且选择本人时无写入，改选授权组织后可保存，版本冲突保留选择。
6. 机器身份页。浏览器首次未找到新增内部服务。接入分页、按种类筛选角色、保存和一次性密钥弹窗。首次复测发现输入早于弹窗初始化时会被重置，初始化完成前隐藏表单，`corepack pnpm exec node --test tests/machines.test.mjs` 1/1 通过。首次类型检查发现 Grid 回调缺少参数类型，改用应用适配器的 VxeTableGridOptions。

### T21 构建和回归

在 `d59aa7d` 合入集成基线 `f6c3275` 后继续验证。IAM Admin 在 `apps/iam-admin` 使用 Node 24.19.0 和 pnpm 10.33.4，`corepack pnpm install --offline --frozen-lockfile` 成功并生成 Vben stub，`corepack pnpm typecheck` 通过，`corepack pnpm test` 42/42 通过，`corepack pnpm build` 成功。浏览器使用本地 Vite、Chrome 和拦截的管理请求，网关与 AuthServer 测试使用独立真实 PostgreSQL 和 Redis 容器、TestServer HTTP 宿主。

首次合并后构建报告新角色选项接口引用的分页结果类型重名，改用 PageLimits 别名，保持使用框架标准分页契约。

在 `aspnet-core` 设置 `DOTNET_PROCESSOR_COUNT=2`，串行执行 `dotnet restore Nexus.slnx -m:1 --disable-parallel`、`dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1`，覆盖 IAM、AuthServer、WebGateway 和 DbMigrator。构建通过，既有 PositionApiTests.cs:67 出现 CS8604。运行 `dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 159/159 通过。IAM IntegrationTests 以 `--no-build -m:1` 筛选 MachineIdentityTests、GatewayAuthorizationTests、IntegrationTests.Architecture、Registration.RegistrationTests、Authentication.AuthorizationTests、ProductScopeTests，18/18 通过。

在 `868c64b` 合入工单 16 的 `b1d2a4a`，IAM Domain.Tests 21/21、Application.Tests 20/20 通过。重新构建受影响工程并复测架构 159/159、机器网关与目标同步 1/1，均通过。文档相对链接和 git diff 空白检查通过。未运行仓库全量回归。
