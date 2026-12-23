Status: ready-for-agent
Blocked by: 03, 04

# 14 Redis 连接与 BFF 接入

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q51、53、61 · [前置 03](03-test-base.md) · [前置 04](04-core.md)

## Nexus.Redis 与 Nexus.Bff

**现有入口**　Nexus.Bff/Authentication/BffAuthentication.cs、TicketCache.cs，GatewayTests。

统一连接生命周期、配置校验、可选健康探测与观测。BFF 注入同一连接，保持票据保护、Key、TTL、索引、租约持有者及旧票据条件写入。

**验收示例**　同一站点并发刷新只让持有者交换令牌。

## 技术约束与不涉及范围

保留原子续期与现有票据读写兼容性。

**不涉及范围**　更改既有 Key、增加通用锁、Redis 故障时回退本地会话。

## 验收条件

- [x] Integration Test 真实 Redis 覆盖并发刷新、过期、撤销、持有者改变及两站点隔离。
- [x] Integration Test Redis 不可用仍返回 503，未启用 Redis 的服务可独立启动。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0015](../../../docs/dotnet/framework/changes/0015-redis.md)。从 03、04 集成复验 `bd1d82d` 建树，核对 `b067117`、`ac45f34` 和前置验收。保留原始键、票据保护、索引与条件续期。通过网关 HTTP 和宿主公开的 ITicketStore 验证，测试的令牌 HTTP 端点在交换中暂停，以便准确控制竞争时序。
- 在 aspnet-core 目录使用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-14.XXXXXXXX)`，下文目录为该前缀后的随机后缀。每条测试命令追加 `-m:1 --logger trx --results-directory "$out"`。
- 接入前 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter FullyQualifiedName~GatewayTests`，3 通过、0 失败、0 跳过（`cveT8lc3`）。`dotnet test framework/test/Nexus.Redis.Tests` 首次缺少模块编译失败（`ATEyRQ3v`），增加模块后测试宿主缺少 Web 装配，0 通过、4 失败、0 跳过（`3q05vlUe`）。测试模块补充 AbpAspNetCoreModule 后加 `--no-restore` 重跑，配置和无 Redis 宿主 5 通过、探测未注册 2 失败、0 跳过（`jLEEmX6g`）。
- 接入前 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -p:BuildProjectReferences=false --filter 'FullyQualifiedName~TicketRenewalTests|FullyQualifiedName~Gateway_rejects_an_invalid_cache_configuration'`。原始 BFF 通过 5 个票据兼容场景，未能在启动时拒绝错误连接串，1 失败、0 跳过（`71WRnHLe`）。此轮只新增集成测试，引用项目沿用同配置的基线构建。
- `dotnet test framework/test/Nexus.Redis.Tests --no-restore` 启用健康检查后发现注册时过早读取 Redis 选项使非法配置宿主在关闭时抛出异常，4 通过、4 失败、0 跳过（`NpfJoSIh`）。改为按配置显式注册探测后重跑，8 通过、0 失败、0 跳过（`P7z1XxsE`）。覆盖启动校验与脱敏、代码覆盖、未加载模块的 HTTP 宿主、作用域复用与释放、数据库隔离、真实 PING 和冷启动不可用响应。
- 接入后执行 `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`，24 个项目构建成功，0 警告、0 错误（`CC7TQhjo`）。`dotnet test test/Nexus.Architecture.Tests --no-build`，115 通过、0 失败、0 跳过（`DZbok9jq`）。`dotnet publish gateways/src/Nexus.WebGateway/Nexus.WebGateway.csproj -m:1 --no-restore -c Release -o "$out/publish"` 成功，核对网关 DLL、deps.json、runtimeconfig.json 和 Nexus.Redis、Nexus.Bff、StackExchange.Redis 三个 DLL 均非空（`HrqJUBia`）。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~GatewayTests|FullyQualifiedName~TicketRenewalTests'`，9 通过、0 失败、0 跳过（`xnggYSHn`）。验证无效配置启动时拒绝且不回显，Redis 不可用时 HTTP 503 和 no-store，双实例只交换一次令牌、两站点索引隔离、TTL 兼容，撤销、覆盖、持有者变更和到期后拒绝迟到写入。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture'`，4 通过、0 失败、0 跳过（`gHwayQ6K`）。已核对本次改动文档的 128 个相对链接。此单未选择浏览器和全量回归，由 19 统一执行。
- 实施提交 `36f6824`，同步集成分支 `e882f48` 得到 `7dd2e92`。仅 Nexus.slnx 和两处 README 同位置新增条目，保留 05、11 和 14 的项目和文档入口，未修改其他工单的实现。重跑上述解决方案还原、构建，28 个项目 0 警告、0 错误（`aFEQGdtz`）。`dotnet test test/Nexus.Architecture.Tests --no-build` 121 通过（`1d0JRwg5`），`dotnet test framework/test/Nexus.Redis.Tests --no-build` 8 通过（`1Lcjrpni`），均为 0 失败、0 跳过。合并后检查 135 个相对链接有效。
- 本单集成提交 `f9c0de6` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
