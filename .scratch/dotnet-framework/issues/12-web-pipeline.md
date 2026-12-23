Status: ready-for-agent
Blocked by: 05, 11

# 12 宿主启动与默认请求管道

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q2、8–15 · [前置 05](05-domain.md) · [前置 11](11-http-client.md)

## Nexus.AspNetCore

**现有入口**　IAM Host/Program.cs、IamCorrelationMiddleware，AuthServer/Program.cs、AuthCorrelationMiddleware、AuthTransactionMiddleware，GatewayRequestMiddleware。

实现普通启动器与独立管道模块，接入三个宿主，去除重复关联中间件。保留构建替换入口、宿主扩展点和协议例外。只向可信内部目标传播关联值，验证网关到下游往返。按规格启用基础健康检查与开发期文档。

**验收示例**　普通 Host 只调用 NexusApplication.RunAsync<TModule>(args)。

## 技术约束与不涉及范围

特殊宿主能够自行构建，保证中间件顺序及单次挂载。

**不涉及范围**　强制所有宿主统一认证方案、事务或异常响应体。

## 验收条件

- [x] Integration Test 正常、拒绝及异常均返回唯一关联头，内部日志与审计可关联，伪造输入被替换，敏感内容不落日志。
- [x] Integration Test 事务外捕获异常、登录失败提交、拒绝记录、静态资源入口校验、503 no-store、生产环境文档开关均符合预期。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0013](../../../docs/dotnet/framework/changes/0013-web-pipeline.md)。从集成 `e882f48` 建树，已核对结构收口 `b067117`、基线 `ac45f34`、05 `e1ab50f` 和 11 `612b653` 均为祖先。
- 在 aspnet-core 下使用 SDK 10.0.107 和 `DOTNET_PROCESSOR_COUNT=2`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-12.XXXXXXXX)`，以下用目录后缀定位日志和 TRX。测试统一追加 `-m:1 --logger trx --results-directory "$out"`，IAM 测试设置 `Logging__LogLevel__Default=Warning`。下文三项数字按通过、失败、跳过排列。
- `dotnet test framework/test/Nexus.AspNetCore.Tests` 首次构建缺少启动器与模块（`HqtCUkK0`，CS0234、CS0246，测试未启动）。随后追加 `--no-restore`，健康和文档 `gXhemhKf` 2/0/0。响应未替换错误值 `2q2docdg` 2/1/0，接入请求上下文、日志和审计后 `zdym7Uqa` 3/0/0。未捕获异常 `RcsdKeGp` 4/1/0，加入外层异常处理与默认管道后 `sQEe6dae` 5/0/0。可信来源未沿用关联值 `U9QGVw6U` 5/1/0，增加证书及头格式校验后 `JxB3iLop` 6/0/0。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter 'FullyQualifiedName~GatewayTests.Gateway_rejects|FullyQualifiedName~AdminLoginTests.Admin_must'` 在接入前 `Ae7FZar2` 0/2/0，复现事务写入后异常直接传给 TestServer 和网关静态文件缺少关联头。
- 在上轮过滤器内追加 `|FullyQualifiedName~CorrelationTests`。接入三个宿主外层后 `S5SBAsZo` 1/2/0。网关静态文件与来源检查通过。首次登录用例释放 PostgreSQL 时 Docker 返回 500，跨服务用例在启动 Redis 时 Docker 请求超时，未进入 TLS 断言。修正登录票据测试中的 CS8601 后，继续单进程构建，错峰复验。
- `dotnet restore Nexus.slnx -m:1`，`dotnet build Nexus.slnx --no-restore -m:1`，`EL9wjiyq` 28 个项目，0 警告、0 错误。`dotnet test framework/test/Nexus.AspNetCore.Tests --no-build`，`O3tUX5wn` 6/0/0。`dotnet test test/Nexus.Architecture.Tests --no-build`，`UifFogf2` 121/0/0。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~GatewayTests.Cache_outage'`，`dgHDM55L` 1/0/0。无需启动 Docker，已验证缓存无法连接时仍返回 503、no-store 和单个关联头。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --filter 'FullyQualifiedName~CorrelationTests.Proxy_uses'` 在无容器的网关转发探针上首次 `yFfCQx8c` 0/1/0，测试路由仍触发依赖 Redis 的 OIDC 事件，收到 503。仅在探针上关闭认证默认方案和 OIDC 事件，保留带真实票据与数据库的 IAM 场景。使用同一命令追加 `-p:BuildProjectReferences=false`（仅修改测试项目）后 `N13irtcG` 1/0/0。真实回环 Kestrel 强制匹配网关证书，校验转发值与单一响应头一致。
- Docker 异常后使用协调人提供的 `NEXUS_LOCAL_REUSE=1 /private/tmp/nexus-fw-localdb/run modules/iam/test/Nexus.Iam.IntegrationTests`，追加下列过滤器及 TRX 参数，入口内部固定 `-m:1`。运行器按当前工作树建立独立副本，校验本树 Debug 依赖时间与测试基座版本，重编译测试项目。只替换夹具的 PostgreSQL 和 Redis 启动与 Redis 句柄，不改迁移、请求、宿主或断言。使用临时本机回环 PostgreSQL 16.16（每环境独立数据库）和 Redis 7.4.7，未覆盖 Docker、Alpine、Testcontainers 生命周期及镜像网络，常规容器与浏览器回归留 19。
- `pT1vcNFv` 其他套件持锁，未启动。释放后本机隔离库 `--filter 'FullyQualifiedName~Architecture|FullyQualifiedName~CorrelationTests|FullyQualifiedName~GatewayTests|FullyQualifiedName~AdminLoginTests.Admin_must|FullyQualifiedName~ProtectionTests.Success_clears|FullyQualifiedName~AdminDevicesTests'`，`khg1eo6E` 11/1/0。真实登录签发令牌、Redis 票据、双向 TLS、两端日志、IAM 拒绝审计与架构通过。新回滚探针误将 IdentitySecurityLogManager 独立保存的安全日志当作普通事务写入。调整为同一次请求中先写应用并刷新后查询，随后保存安全日志并抛出异常，对照新工作单元中的应用回滚和唯一安全日志保留及关联值。
- 按协调顺序先执行 `git merge --ff-only --autostash nexus-framework-integration` 同步至 `8a09e36` 再全量复验。逐项保留 06、07、14、15 的项目、文档、网关 Redis 校验、两处 AddNexusDataProtection、原 OpenIddict 签名和加密配置，保留管道与代理接入，删除两份停用的关联中间件。
- `dotnet restore Nexus.slnx -m:1`，`dotnet build Nexus.slnx --no-restore --no-incremental -m:1`，`ymbNrnZs` 37 个项目，0 警告、0 错误。复验阶段均设置 `Logging__LogLevel__Default=Warning`。初跑 `dotnet test framework/test/Nexus.AspNetCore.Tests --no-build`，`FoBKkqT1` 3/3/0，外部配置抑制了测试期的 Information 日志。`dotnet test test/Nexus.Architecture.Tests --no-build`，`fin6Pae9` 121/0/0。
- 只在捕获日志的测试中显式设置 Information 后，`dotnet test framework/test/Nexus.AspNetCore.Tests --no-restore`，`yqjZX3ud` 6/0/0。`dotnet test framework/test/Nexus.HttpClients.Tests --no-build`，`C0Z3Zbfi` 12/0/0。`dotnet test test/Nexus.Architecture.Tests --no-build`，`kRV4thl0` 121/0/0。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~DataProtectionTests|FullyQualifiedName~CorrelationTests.Proxy_uses|FullyQualifiedName~GatewayTests.Cache_outage|FullyQualifiedName~GatewayTests.Gateway_rejects_an_invalid_cache'`，`szMOYS1D` 5/0/0。先前 `cKWlFvWc` 末项只指定 `GatewayTests.Gateway_rejects`，包含 Redis 夹具，已取消且无有效结果。本轮无需容器，覆盖生产和测试密钥、回环双向 TLS、503 与 Redis 配置。
- 同步后检查 23 个测试与传递依赖项目，依赖源码和项目配置无晚于本树 Debug 构建的改动。按上文 `NEXUS_LOCAL_REUSE=1 /private/tmp/nexus-fw-localdb/run` 方式执行 `modules/iam/test/Nexus.Iam.IntegrationTests --filter 'FullyQualifiedName~Architecture|FullyQualifiedName~CorrelationTests|FullyQualifiedName~GatewayTests|FullyQualifiedName~AdminLoginTests.Admin_must|FullyQualifiedName~ProtectionTests.Success_clears|FullyQualifiedName~AdminDevicesTests|FullyQualifiedName~RegistrationTests.Register_and_edit_business_application' --logger trx --results-directory "$out"`，`Vbrsa6pN` 14/0/0。证实普通业务写入回滚、独立安全事件保留并与响应关联、网关和 IAM 日志与拒绝审计一致、来源检查、授权与注册协议、登录计数及架构断言通过。运行器确认 PostgreSQL 和 Redis 端口已关闭，数据目录已删除。
- `git diff --check`、`git diff --cached --check` 通过，相对链接检查 184 处均存在。以上日志和 TRX 均在 `/private/tmp/nexus-fw-12.<后缀>/`。本轮未执行浏览器和发布，大规模宿主与常规 Docker 复验由集成阶段集中完成。
- 独立提交 `f284363` 后执行 `git merge --no-edit nexus-framework-integration`，同步 `5ae3eaf`，本单分支合并提交 `4b5f8cf`。仅 Nexus.slnx 两处并列条目冲突，保留 Nexus.Application、Nexus.AspNetCore 及各自测试，用 XML 解析核对 39 个项目恰为双方并集。无生产代码冲突。对比 `5ae3eaf`，`git diff --check` 及变更文档的 189 处相对链接均通过。
- 合并后 `dotnet restore Nexus.slnx -m:1` 和 `dotnet build Nexus.slnx --no-restore -m:1`，`m7Z7myTA` 39 个项目，0 警告、0 错误。沿用上述测试参数执行 `dotnet test framework/test/Nexus.AspNetCore.Tests --no-build`，`MjW8fr2Z` 6/0/0。`dotnet test test/Nexus.Architecture.Tests --no-build`，`M1Fdykui` 121/0/0。合并后未重跑 IAM 联合宿主，按协调安排留 17、19 集中复验 Docker 与完整宿主。
- 本单集成提交 `90d76d3` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
