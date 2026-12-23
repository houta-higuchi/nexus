Status: ready-for-agent
Blocked by: 03, 04

# 15 统一 Data Protection 装配

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q58、61 · [前置 03](03-test-base.md) · [前置 04](04-core.md)

## Nexus.DataProtection

**现有入口**　AuthServer/Program.cs、WebGateway/Program.cs、TestKeyProvider。

提取配置绑定、应用名称、证书及持久化加载，保留测试环境临时提供程序和各站点隔离。启动失败诊断不得含密码。

**验收示例**　同站点共享配置可跨实例读取，另一站点拒绝。

## 技术约束与不涉及范围

应用名与密钥共享边界由宿主确定，保持每个站点隔离。

**不涉及范围**　调整 OIDC 签名或加密证书、合并站点隔离域。

## 验收条件

- [x] Unit Test 配置缺失、错误证书和测试替换路径可验证，日志不含敏感配置。
- [x] Integration Test 旧票据在相同配置下可读，跨站点和跨应用不可读，测试密钥不污染生产目录。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0016](../../../docs/dotnet/framework/changes/0016-data-protection.md) 已核对结构 b067117、main ac45f34、03 d4256ee、04 f128dc2、集成 4b4f23f 及复验 bd1d82d，基于 89fc3cd 建树。新增 [Nexus.DataProtection](../../../aspnet-core/framework/src/Nexus.DataProtection/README.md) 和独立测试。两宿主直接引用，沿用共享框架、xUnit 和 SDK，无新增 NuGet 版本及 ABP 模块依赖。
- 在 aspnet-core 使用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-15.XXXXXXXX)`，以下目录后缀均相对于 `/private/tmp/nexus-fw-15.`，测试统一追加 `-m:1 --logger trx --results-directory "$out"`。
- 首次 `dotnet restore Nexus.slnx -m:1` 成功。执行 `dotnet build Nexus.slnx --no-restore -m:1` 时，架构工程自动引用还原后才创建的新库，缺少资产文件（NETSDK1004，7zKcROn3）。已构建的原宿主与 IAM 集成项目执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~DataProtectionTests'`，基线 1 通过、0 失败、0 跳过（ukE6EGIl）。
- `dotnet test framework/test/Nexus.DataProtection.Tests` 先复现缺失配置 3 项失败（XpnNkukB），后续追加 `--no-restore`。接入校验后 3 通过、损坏证书 1 失败（ZpVmM3GM）。加载证书后 4 通过、Testing 仍要求证书 1 失败（Jmqx2gPg）。补齐临时密钥替换，含错误密码、真实加密文件、重建宿主与日志验证共 6 通过、0 失败（kT4GAGKw）。各轮均 0 跳过。
- 接入宿主后再次运行上述还原和构建命令，33 个项目 0 警告、0 错误。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~DataProtectionTests|FullyQualifiedName~Gateway_rejects_an_invalid_cache_configuration_at_startup|FullyQualifiedName~Cache_outage_is_distinct_from_a_permission_denial'` 验证实际宿主旧票据、Testing 副本与站点隔离、Redis 配置与故障响应，4 通过、0 失败、0 跳过（xq7BQxPu）。本轮真实宿主测试不依赖 Docker。浏览器与全量回归由 19 统一执行。
- 移除旧网关 TestKeyProvider 后，`dotnet build Nexus.slnx --no-restore -m:1` 再次 0 警告、0 错误，`dotnet test test/Nexus.Architecture.Tests --no-build` 121 通过、0 失败、0 跳过（tC1k7VbK）。`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture'` 包含 AdminFixture 依赖 Docker 和 PostgreSQL 的 API 描述测试，等待两分钟后按协调范围取消，未形成 TRX，不计入通过数。该场景留至 19 复验。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~DataProtectionTests|(FullyQualifiedName~Architecture&FullyQualifiedName!~Api_description)'` 验证 3 项非容器 IAM 架构约束与 2 项真实宿主票据行为，5 通过、0 失败、0 跳过（h6Nt99md）。核对 TRX、151 个文档相对链接及 `git diff --check`。
- 本单集成提交 `ea059b0` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
