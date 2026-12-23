Status: ready-for-agent
Blocked by: 13, 14, 15, 16

# 17 IAM 与宿主联合兼容性复验

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q7、14、23、33、35、75–76 · [前置 13](13-http-api.md) · [前置 14](14-redis.md) · [前置 15](15-data-protection.md) · [前置 16](16-workers.md)

## IAM、认证中心、迁移器与网关

**现有入口**　IAM IntegrationTests，AuthServer、WebGateway、IAM Host、DbMigrator，基线工单 01。

合并验证各工单已接入的行为，对照基线列出差异，清除遗漏的重复装配。修复受影响 README 和运行脚本，保留数据库模型和站点配置。

**验收示例**　拒绝访问时可按响应关联 ID 查到相应审计。

## 技术约束与不涉及范围

按 01 的基线逐项解释差异并保留可回退提交。

**不涉及范围**　新增业务功能、调整已发布契约或部署拓扑。

## 验收条件

- [x] Integration Test 登录、刷新、权限撤销、并发会话、强制退出、客户端轮换、协议状态、两站点隔离与审计次数通过。
- [x] Static Analysis 检查框架无 IAM 引用和无重复装配，Build Verification 发布全部受影响宿主。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0018](../../../docs/dotnet/framework/changes/0018-iam-integration.md) · [基线差异与复验](../../../aspnet-core/docs/framework/baseline.md#框架接入后的差异)。已用 `git merge-base --is-ancestor` 核对 b067117、ac45f34、13 e5dde5a、14 f9c0de6、15 ea059b0、16 0ad5535。从 e5dde5a 建树。
- 在 aspnet-core 使用 SDK 10.0.107 和默认 Testcontainers，设置 `DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning`。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-17.XXXXXXXX)`，下列括号为日志或 TRX 目录后缀。测试命令均带 `-m:1 --logger trx --results-directory "$out"`，数字按通过、失败、跳过排列。`iam=modules/iam/test/Nexus.Iam.IntegrationTests`。
- `dotnet restore Nexus.slnx -m:1` 和 `dotnet build Nexus.slnx --no-restore -m:1` 完成，43 项目，零警告、零错误（n4gTQQ6t）。构建结束前提前运行下述单用例命令（YYVDxaSB），依赖程序集未生成，报 CS0006，未运行测试。全量构建完成后 `dotnet test "$iam" --no-build --filter FullyQualifiedName~Gateway_replaces_external` 1/0/0（uawiR6VD），验证原链路的精确查询与追踪。
- 改用真实 OIDC 回调后 `dotnet test "$iam" --no-restore -p:BuildProjectReferences=false --filter FullyQualifiedName~Gateway_replaces_external` 1/0/0（vyRMMcm7）。同命令改用 `--filter 'FullyQualifiedName~Gateway_replaces_external|FullyQualifiedName~SiteSessionTests'` 做负对照，证书指纹错配时无法用网关 ID 找到事件，缺少 File.Access 时收到 403，预期 0/2/0（HjRNEdJC）。已恢复正确配置。
- `dotnet test <项目> --no-build` 对 test/Nexus.Architecture.Tests、modules/iam/test 下的 Nexus.Iam.Domain.Tests、Nexus.Iam.Application.Tests、Nexus.Iam.EntityFrameworkCore.Tests 分别得到 122/0/0、13/0/0、20/0/0、5/0/0，`dotnet test "$iam" --no-build --filter FullyQualifiedName~Architecture` 5/0/0（wF3cIY0e）。
- `git diff --exit-code ac45f34 -- modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/`、`git rev-parse` 验证迁移与快照。用 `git grep` 核对各宿主专用管道及共享组件注册（KeDGZYjY）。Python 比对 `git show ac45f34:<路径>` 与当前源码，确认五个控制器仅移除 23 个权限标记及对应 using，输入输出定义一致，框架源码及引用无 IAM 依赖，无旧关联、密钥环、HTTP 客户端、Redis 连接、DbContext 和清理服务重复装配（nTW7xNAg）。
- 对 `services/src/*/*.csproj` 和 `gateways/src/*/*.csproj` 逐一执行 `dotnet publish "$csproj" -m:1 --no-restore -c Release -o "$out/$name"`，name 为程序集名。四个宿主均生成非空 DLL、deps.json、runtimeconfig.json（pDcR33jl）。发布入口及运行脚本无需改动。未执行浏览器或发布产物独立启动，留给工单 19。
- 最终 `dotnet build Nexus.slnx --no-restore -m:1` 零警告、零错误，`dotnet test "$iam" --no-build --filter 'FullyQualifiedName~Architecture|FullyQualifiedName~AdminLoginTests|FullyQualifiedName~Success_clears_failures|FullyQualifiedName~AuthorizationTests|FullyQualifiedName~Another_instance_observes|FullyQualifiedName~AdminDevicesTests|FullyQualifiedName~Rotate_then_disable|FullyQualifiedName~ConcurrencyProtocolTests|FullyQualifiedName~BootstrapTests|FullyQualifiedName~DirectLogoutTests|FullyQualifiedName~TicketRenewalTests|FullyQualifiedName~GatewayTests|FullyQualifiedName~CorrelationTests|FullyQualifiedName~SiteSessionTests|FullyQualifiedName~DataProtectionTests|FullyQualifiedName~PaginationTests|FullyQualifiedName~Assignment_requires_both|FullyQualifiedName~AuditCleanupTests|FullyQualifiedName~Direct_service_calls|FullyQualifiedName~DatabaseConstraintTests' --logger 'console;verbosity=normal'` 39/0/1（OucQS5n1）。仅默认跳过浏览器用例 Administrator_enters_IAM_with_password_alone_after_first_change。另以最终代码执行 `dotnet test test/Nexus.Architecture.Tests --no-build` 122/0/0（0ChjjAbE）。
- 实施提交 `4c2a41e`，同步 18 集成版本 `59ad7bf` 后为 `5cfd713`。增量涉及独立示例与架构规则，生产宿主和 IAM 工程未改。合并后重跑 `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`，44 项目，零警告、零错误。重跑 `dotnet test test/Nexus.Architecture.Tests --no-build` 127/0/0（IXesf4Qz）。`git diff --check 59ad7bf` 及 77 个相对链接和锚点核对通过。
- 本单集成提交 `f7db432` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
