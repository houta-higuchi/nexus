Status: ready-for-agent
Blocked by: 03, 04

# 11 统一出站 HTTP 客户端

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q11、54、61 · [前置 03](03-test-base.md) · [前置 04](04-core.md)

## Nexus.HttpClient

**现有入口**　IAM Host/Program.cs，AuthServer/Authentication/LoginEndpoints.cs、Logout/BackchannelLogout.cs。

复用 IHttpClientFactory 管理命名或强类型客户端、超时、禁用跳转和 Cookie、脱敏及可信传播入口。保留 Issuer 和 logout 配置及提交后发送顺序。

**验收示例**　Issuer 10 秒，logout 4 秒，失败的通知只记录警告。

## 技术约束与不涉及范围

只向明确受信的目标传递允许的请求上下文。

**不涉及范围**　默认重试写请求、自动转发凭证、改成可靠消息。

## 验收条件

- [x] Unit Test 伪处理器确认配置覆盖、取消、敏感头隔离及无重复 POST。
- [x] Integration Test 真实会话验证与登出通知兼容，远端失败不撤销已提交结果。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0012](../../../docs/dotnet/framework/changes/0012-http-client.md)。核对结构收口 `b067117`、基线 `ac45f34`、01 `a05f404`、02 `1607911`、03 `bd1d82d` 和 04 `f128dc2`，从集成 `bd1d82d` 建树。原定单数名称会遮蔽 `System.Net.Http.HttpClient`，独立测试编译复现 CS0118 后与集成负责人确认使用 [Nexus.HttpClients](../../../aspnet-core/framework/src/Nexus.HttpClients/README.md) 及 [Nexus.HttpClients.Tests](../../../aspnet-core/framework/test/Nexus.HttpClients.Tests/README.md)。
- 在 aspnet-core 下使用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2` 与 `Logging__LogLevel__Default=Warning`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-11.XXXXXXXX)`，下文列出目录后缀。测试统一追加 `-m:1 --logger trx --results-directory "$out"`。
- 先运行 `dotnet test framework/test/Nexus.HttpClients.Tests` 复现注册超时未按命名配置覆盖（`B15bdSxD`，0 通过、1 失败、0 跳过）。追加 `--no-restore` 复验通过 1 项（`zJQAQh91`）。随后复现未受信远端收到预设 Bearer（`AfsI8nIR`，1 通过、1 失败、0 跳过）。
- `dotnet test framework/test/Nexus.HttpClients.Tests --no-restore` 复验未受信远端和单次 POST 共 2 项通过（`RlpU5bSE`），增加受信与非受信目标矩阵后 7 通过、1 失败（`o5rJo05E`）。按源校验并逐次读取关联值后 8 通过（`MtccDdSX`）。以上通过轮均为 0 失败，所有轮次均为 0 跳过。
- 相同独测命令以 Trace 日志复现取消请求暴露路径（`HU3BWlgx`，8 通过、1 失败、0 跳过）。仅保留命名客户端类别与方法后，取消信号与脱敏验证在内 9 项通过（`KslAjJOu`，0 失败、0 跳过）。
- 相同独测先展示零、负、超范围超时未被启动验证拒绝（`ODmZ0gXH`，9 通过、3 失败、0 跳过）。补齐命名选项启动验证后 12 通过、0 失败、0 跳过（`PC4ePEyG`）。独测通过后接入两个宿主。新增项目只用 .NET 共享框架与已有测试包。未变更 ABP 模块、包版本或工作单元。
- `dotnet restore Nexus.slnx -m:1` 与 `dotnet build Nexus.slnx --no-restore -m:1` 构建 24 个项目，0 警告、0 错误（`to95bO44`）。`dotnet test test/Nexus.Architecture.Tests --no-build` 115 通过、0 失败、0 跳过（`twJAZGBc`）。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture'` 4 通过、0 失败、0 跳过（`qoKdHW4m`）。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~AuthorizationTests|FullyQualifiedName~AdminDevicesTests'` 2 通过、0 失败、0 跳过（`qoKdHW4m`）。真实登录校验会话、权限与审计。模拟登出通知返回 503，回调时重新检查会话已失效，登出仍返回 204，后续刷新被拒。未选择浏览器与全量业务回归。
- 以 `612b653` 独立提交，随后 `git merge nexus-framework-integration` 同步 05 集成 `e1ab50f`，保留双方项目与文档入口，得到 `65cd736`。交叉文件仅有 Nexus.slnx、aspnet-core/README.md 和 aspnet-core/docs/framework/README.md。原命令重新还原和构建 26 个项目，0 警告、0 错误（`5OFlCRYk`）。合并后复验通用架构和客户端独测，IAM 两组宿主结果取自合并前，后续联合回归由 12、17、19 覆盖。
- `dotnet test test/Nexus.Architecture.Tests --no-build` 和 `dotnet test framework/test/Nexus.HttpClients.Tests --no-build` 分别 121、12 通过，0 失败、0 跳过（`Y8tPCS8k`）。已核对文档相对链接、暂存范围和 `git diff --check`。
- 本单集成提交 `e882f48` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
