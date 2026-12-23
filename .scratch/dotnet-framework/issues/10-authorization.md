Status: ready-for-agent
Blocked by: 09

# 10 统一授权元数据与操作审计

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q33–35、43 · [前置 09](09-application.md)

## 应用授权机制、IAM 权限元数据与操作审计

**现有入口**　UserController、UserAppService、AdminFilter、IAdminAccess、AdminDevicesTests、RoleTests。

基于结构工单 07 的权限定义建立单一操作要求，供入口与应用服务执行。保留多权限、资源归属、默认拒绝及安全审计提交。通用审计与业务事件分工，避免重复。

**验收示例**　AssignRoles 同时要求 IAM.Users 和 IAM.Roles。

## 技术约束与不涉及范围

只维护一份权限要求，入口拒绝和直接调用拒绝均应可审计。

**不涉及范围**　重命名权限、将 IAM 的准入逻辑写入 Framework。

## 验收条件

- [x] Integration Test HTTP 与直接调用分别覆盖缺权限、缺任一联合权限、完整授权和跨用户访问。
- [x] Integration Test 强制退出成功及拒绝各自仅一条预期安全事件，失败事务无错误成功记录，敏感参数未写入。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [0011 授权与审计](../../../docs/dotnet/framework/changes/0011-authorization.md) · [操作权限](../../../aspnet-core/framework/src/Nexus.Application.Contracts/README.md#操作权限) · [IAM 安全日志](../../../aspnet-core/modules/iam/src/Nexus.Iam.Application/README.md#操作审计与安全事件)。从 09 集成 `ecd1e1c` 建树，确认结构收口 `b067117`、main `ac45f34` 均在先。
- 在 aspnet-core 使用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-10.XXXXXXXX)`，下文目录省略前缀 `/private/tmp/nexus-fw-10.`，命令输出见 log。dotnet test 命令均另带 `-m:1 --logger trx --results-directory "$out"`。真实库使用原始 Testcontainers 夹具和 Docker PostgreSQL，未使用临时适配。未启用浏览器。
- `dotnet restore Nexus.slnx -m:1 && dotnet build Nexus.slnx --no-restore -m:1` 基线（uUg6Ikn1）和接入后（5hOP4iZ0）均 0 警告、0 错误。
- `dotnet test framework/test/Nexus.Application.Contracts.Tests --no-restore` 先因缺少权限特性编译失败（pQOYRRzg），补齐联合校验后 19 通过（ki5gPIIi）。再因缺少拒绝事件定义编译失败（6sIZ8DTo），补齐接口映射与事件名后 20 通过（rsIyM9j8）。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --filter FullyQualifiedName~Every_management_endpoint` 迁移前缺少契约声明，1 失败（k37aVvCN）。补上契约声明、重新 restore 后 1 通过（tsQi0gIS）。用 python3 将 git show ecd1e1c 中每个管理控制器的方法名、权限和拒绝事件与当前方法声明对照，23 个操作完全相同（dEVCCHkD）。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~DirectLogoutTests` 接入前 1 失败，未找到 ForceLogoutDenied（yoLiTVRU）。
- 对 test/Nexus.Architecture.Tests、framework/test/Nexus.Application.Contracts.Tests、modules/iam/test/Nexus.Iam.Application.Tests 依次执行 `dotnet test <项目> --no-build`，121、20、20 通过（XUQs6z0H）。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Direct_calls_reject_invalid_pagination|FullyQualifiedName~Remote_interfaces_resolve_from_the_container'`，2 通过（oVN69qYN）。以上通过轮次均 0 失败、0 跳过，失败轮次均 0 通过、0 跳过。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~DirectLogoutTests|FullyQualifiedName~Password_is_excluded|FullyQualifiedName~Assignment_requires_both|FullyQualifiedName~Personal_device_requests|FullyQualifiedName~AdminDevicesTests'`，6 通过、0 失败、0 跳过（Uf5GMOZS）。HTTP 与直接调用联合权限、跨用户设备、审计去重、事务回滚与真实密码输入未泄漏均通过。
- 独立提交 `6f9273f`，在工单分支合并 `90d76d3` 得 `9ea39b3`。同步保留 08 持久化和 12 Web 管道改动，复查 AdminFixture、编码规范和集成测试说明。重复解决方案 restore 和 build，0 警告、0 错误。复跑通用架构、契约和 IAM 应用项目，121、20、20 通过，均 0 失败、0 跳过（swZY3SPX）。
- 在 `9ea39b3` 依次执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~Architecture` 和 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~DirectLogoutTests|FullyQualifiedName~ConcurrencyProtocolTests|FullyQualifiedName~Gateway_replaces_external_id|FullyQualifiedName~Concurrent_membership_removals|FullyQualifiedName~Register_and_edit_business_application'`（C4o3qLUa）。两轮各 5 通过、0 失败、0 跳过。含 API 描述、网关与 IAM 拒绝事件关联、HTTP 并发冲突与个人资料协议差异、成员并发变更和业务应用注册。
- 最后同步 16 集成 `0ad5535` 得 `443fb2d`，复核集成测试说明保留清理场景。重复解决方案 restore 和 build，0 警告、0 错误。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~DirectLogoutTests|FullyQualifiedName~AuditCleanupTests'`，2 通过、0 失败、0 跳过（HtulDMK7）。各轮最终通过用例按 TRX testName 去重 178 项。未跑全量及浏览器，留待[最终验收](19-acceptance.md)。
- 本单集成提交 `39e9e0f` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
