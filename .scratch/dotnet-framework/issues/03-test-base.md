Status: ready-for-agent
Blocked by: 02

# 03 提取通用测试装配和容器

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q66 · [前置 02](02-architecture.md)

## Nexus.TestBase 及按需拆分的测试支持库

**现有入口**　Nexus.Iam.TestBase/Fixtures/ModuleFixture.cs，AdminFixture、BrowserFixture、GatewayTests。

复用泛型模块启动、配置替换、作用域和 finally 关闭。按使用方隔离 PostgreSQL、Redis 容器及宿主辅助，接入至少一个 IAM 模块测试和一个真实宿主测试。保留独立测试时钟替换入口。

**验收示例**　ModuleFixture.RunAsync<TModule> 在回调失败后仍释放资源。

## 技术约束与不涉及范围

按测试实例隔离外部资源，销毁顺序与创建顺序相反。

**不涉及范围**　共享业务测试数据、让纯单元测试依赖 Docker。

## 验收条件

- [x] Unit Test 覆盖异常和取消后的清理及配置隔离。
- [x] Integration Test 两次隔离运行不串数据库或 Redis 数据，IAM 登录夹具仍按原业务流程启动。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0004](../../../docs/dotnet/framework/changes/0004-test-base.md) 以 02 集成提交 `1607911` 建树，核对 01 `a05f404`、结构收口 `b067117` 与 main `ac45f34`。四个 IAM 测试模块直接引用 [Nexus.TestBase](../../../aspnet-core/framework/test/Nexus.TestBase/README.md)。仅集成测试引用 [Nexus.Integration.TestBase](../../../aspnet-core/framework/test/Nexus.Integration.TestBase/README.md)，IAM 业务数据和登录流程仍在 IAM。
- 在 aspnet-core 下使用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-03.XXXXXXXX)`。下文目录后缀均相对于 `/private/tmp/nexus-fw-03.`，测试统一追加 `-m:1 --logger trx --results-directory "$out"`。
- `dotnet test framework/test/Nexus.TestBase.Tests --no-restore` 先复现遗漏关闭与共享配置串写，再验证异常、取消、配置隔离与时钟替换，4 通过（`fzMhya4u`）。`dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests` 2 通过（`34N3aT8b`）。`dotnet test framework/test/Nexus.Integration.TestBase.Tests --no-restore` 两个实例读写同名表和键 1 通过（`1aIVhYuB`），增加宿主辅助后追加 `--filter FullyQualifiedName~CancellationStopsHosts` 验证 HTTP 与逆序关闭 1 通过（`MqnAW70u`）。以上通过轮均为 0 失败、0 跳过。
- `dotnet restore Nexus.slnx -m:1`（`AawleOFp`）、`dotnet build Nexus.slnx --no-restore -m:1`（`VF7J2c0a`）成功，20 个项目 0 警告、0 错误。分别运行 `dotnet test test/Nexus.Architecture.Tests --no-build`、`dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-build`、`dotnet test modules/iam/test/Nexus.Iam.Application.Tests --no-build`，依次通过 115、10、20 项，0 失败、0 跳过（`2RVaX1Qp`）。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Admin_must_replace_bootstrap|FullyQualifiedName~Success_clears_failures|FullyQualifiedName~GatewayTests|FullyQualifiedName~Only_registered_callbacks|FullyQualifiedName~Third_site_accepts|FullyQualifiedName~Empty_environment_supports'` 覆盖管理员首次改密、锁定、授权码、网关、第三站点及重复初始化，8 通过、0 失败、0 跳过（`KZsNcDVJ`）。浏览器专项与全量回归由 19 统一执行，本轮未选择。
- 移除旧时钟后再次运行 `dotnet build Nexus.slnx --no-restore -m:1`，0 警告、0 错误（`2NcHfD0n`）。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture'` 4 通过、0 失败、0 跳过（`WOlTZbiD`）。
- 实施提交 `d4256ee`，同步 04 `f128dc2` 得到 `4b4f23f`。合并两个 framework/test 虚拟目录，保留双方项目与文档，将 SessionCreationTests 改用 TestClock。再次运行上述还原、构建命令，22 个项目 0 警告、0 错误。运行 `dotnet test test/Nexus.Architecture.Tests --no-build --filter 'FullyQualifiedName~Solution.ArchitectureTests'`、`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~SessionCreationTests'`，依次通过 3、1 项，均为 0 失败、0 跳过。产物在 `/private/tmp/nexus-fw-03.pqxJKC4a`。
- 本单集成提交 `bd1d82d` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
