Status: ready-for-agent
Blocked by: 08, 10, 12

# 13 HTTP 发布、错误与契约边界

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q12、27、33、36–37 · [前置 08](08-ef-persistence.md) · [前置 10](10-authorization.md) · [前置 12](12-web-pipeline.md)

## Nexus.HttpApi

**现有入口**　NexusIamHttpApiModule、Controllers、AdminFilter、ProfileFilter，ApplicationContractsTests，ArchitectureTests。

统一显式控制器装配，新增 CRUD 仅显式选择约定发布。保留 IAM 例外，处理业务码与技术异常的协议映射。架构检查针对两种发布方式分别验证。

**验收示例**　产品只读服务只有读取路由，本地服务没有远程描述。

## 技术约束与不涉及范围

以实际 API 描述及端点清单验证发布边界。

**不涉及范围**　对 IAM 批量开启自动控制器、包装成功响应、改变 OAuth。

## 验收条件

- [x] Integration Test API 描述中每个公开动作唯一，四类本地契约和 DbContext 不可见，遗漏发布声明不暴露。
- [x] Integration Test 验证参数绑定、授权与 204、400、401、403、404、409、412 以及标准 500 脱敏响应。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0014](../../../docs/dotnet/framework/changes/0014-http-api.md)。从 39e9e0f 建树，使用 git merge-base 核对 b067117、ac45f34、08 5ae3eaf、10 39e9e0f、12 90d76d3 均已合入。
- 在 aspnet-core 以 SDK 10.0.107、`DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning` 执行。每轮 `out=$(mktemp -d /private/tmp/nexus-fw-13.XXXXXXXX)`，括号为日志和 TRX 所在目录后缀。测试统一追加 `-m:1 --logger trx --results-directory "$out"`。以下数字依次为通过、失败、跳过。
- `dotnet test framework/test/Nexus.HttpApi.Tests`，接入前（sylbwmkF）及只配置约定（Xsk51ZCW）均 0/1/0。检查完整端点（IsHDswwt）0/1/0。后续追加 `--no-restore`，仅测试变更时加 `-p:BuildProjectReferences=false`。加入目标程序集（tXldsIUF）和逐项检查描述、端点（DnQ2eMk9）各 1/0/0。写请求与空 204（lMxftpoA）2/0/0。
- 同工程验证冲突和依赖不可用（TY9WXh1s）7/2/0，默认状态分别为 403、500。使用模块业务码映射和技术异常分类后（wZVTv4mV）9/0/0。未提供认证方案时（PS41dcQM）和提供方案但 Challenge、Forbid 缺少错误体时（mGP265W0）均 10/2/0。沿用认证处理并补充 ABP 结构后（vo7Ud6WL）12/0/0。
- 同工程 `--filter 'FullyQualifiedName~Only_declared|FullyQualifiedName~Crud_binds'`（Pbo8Ppbc）2/0/0，覆盖继承操作、端点与 API 描述一致、写入校验和无权限删除。加入无具名契约反例 `--filter FullyQualifiedName~Only_declared`（NGMRQttu）0/1/0，发现多出两个读端点。限制到具名应用服务接口的标准方法后全工程（yXy8TbkY）12/0/0。
- 接入 IAM 前 `dotnet restore Nexus.slnx -m:1` 和 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1`（Xj9Gqxg1）零警告、零错误。随后 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -p:BuildProjectReferences=false --filter FullyQualifiedName~Api_description_exposes`（RU864fX8）1/0/0。`dotnet test test/Nexus.Architecture.Tests --no-restore --filter FullyQualifiedName~PublicationRuleTests`（fqRCNAhp）10/1/0，发现静态检查将继承的标记视作显式声明。
- 显式接入 IAM 并修正发布检查后，`dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`（3vdpwdVO）43 项目，零警告、零错误。按 `dotnet test <项目> --no-build` 执行 test/Nexus.Architecture.Tests（gbZcf0bR）122/0/0，framework/test/Nexus.HttpApi.Tests（bcHiDdeT）12/0/0，modules/iam/test/Nexus.Iam.Application.Tests（QEL61yaJ）20/0/0。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~Architecture`（QW06fzWG）5/0/0，实测 IAM 远程动作与控制器、描述和端点逐一对应，保留四项本地契约和 DbContext 隔离。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~ConcurrencyProtocolTests|FullyQualifiedName~Creation_checks_permission|FullyQualifiedName~List_requires_current_permission|FullyQualifiedName~Create_and_edit_validate|FullyQualifiedName~Register_and_edit_business_application|FullyQualifiedName~Assignment_requires_both'`（KPpfy4Mt）7/0/0。默认隔离 PostgreSQL 容器验证 IAM 授权、绑定、联合权限、管理 409 与个人资料空 412。未执行全量和浏览器回归，留给 19。
- 本单集成提交 `e5dde5a` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
