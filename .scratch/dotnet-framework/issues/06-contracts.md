Status: ready-for-agent
Blocked by: 05

# 06 通用分页契约与参数校验

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q27、29–30、32、47 · [前置 05](05-domain.md)

## Nexus.Application.Contracts

**现有入口**　Application.Contracts/Pagination/PageResultDto.cs，Application/Pagination/PageLimits.cs，UserAppService。

在 Nexus.Application.Contracts 提供新查询输入、分页结果及校验。旧接口通过适配复用规则，不改 HTTP 与公开 DTO。固定页大小和业务上限继续由模块设置。

**验收示例**　page=1、pageSize=20 输出 total 和 items。

## 技术约束与不涉及范围

新输入独立于 EF Core，旧有查询参数与结果类型仍可用。

**不涉及范围**　改造旧 HTTP 参数名、调整历史页大小。

## 验收条件

- [x] Unit Test 覆盖缺省、0、101、极大页码溢出及排序非法输入。
- [x] Integration Test 对比用户、应用和历史接口返回形状及错误状态，并验证直接调用校验。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0007](../../../docs/dotnet/framework/changes/0007-contracts.md) 从 `f9c0de6` 建树。已核对前置 05 集成 `e1ab50f`、结构收口 `b067117` 和 main `ac45f34`。09 和 18 的[分页接入示例](../../../aspnet-core/framework/src/Nexus.Application.Contracts/README.md) 展示派生输入、排序白名单与结果类型。
- 在 aspnet-core 使用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning`。每轮使用 `out=$(mktemp -d /private/tmp/nexus-fw-06.XXXXXXXX)`，下列后缀相对于 `/private/tmp/nexus-fw-06.`。测试命令均追加 `-m:1 --logger trx --results-directory "$out"`。
- 首次 `dotnet restore Nexus.slnx -m:1` 成功（`SXHeApAB`）。`dotnet test framework/test/Nexus.Application.Contracts.Tests` 首轮因缺少 PageInput 编译失败（`UVWcBpBU`），后续加 `--no-restore`。补齐缺省值后 1 通过（`1uqVfHNH`）。越界和乘积溢出 6 失败、3 通过（`paK8Zh0J`），补齐校验后 9 通过（`1XGK0t3z`）。未声明排序时 1 失败、9 通过（`288eOdNU`），默认拒绝后 10 通过（`8IF0UluO`）。结果类型缺失导致编译失败（`1S1OtMCB`），实现后 18 通过、0 失败、0 跳过（`ElGCaWKC`），覆盖具名排序查询和 JSON 往返。
- 接入前执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --filter FullyQualifiedName~PaginationTests`，旧版宿主 HTTP 与直接调用 2 通过、0 失败、0 跳过（`8Kerj3cx`）。该轮使用旧版构建，在运行期间完成了新契约独测与接入编辑，待旧进程结束后才重新构建。接入后 `dotnet restore Nexus.slnx -m:1` 成功（`zxp8vO2s`）。
- `dotnet build Nexus.slnx --no-restore -m:1` 成功，30 个项目、0 警告、0 错误。`dotnet test test/Nexus.Architecture.Tests --no-build` 和 `dotnet test modules/iam/test/Nexus.Iam.Application.Tests --no-build` 分别 121、20 通过，0 失败、0 跳过（`Do9Hx6FN`）。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Architecture|FullyQualifiedName~PaginationTests'` 4 通过、2 失败、0 跳过（`Do9Hx6FN`）。其中直接调用验证通过，API 描述用例在释放容器时 Docker 返回 500，HTTP 分页用例在启动 PostgreSQL 容器时请求被取消。未修改测试断言或超时。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~Api_description_exposes_the_Iam_contracts|FullyQualifiedName~Management_lists_keep_their_response_shapes'` 第一次复验 0 通过、2 失败、0 跳过（`nHb4gp9O`），Docker 检查 Ryuk 容器超时，随后同一测试进程创建同名容器冲突。两项均未启动 PostgreSQL。
- 在该复验命令前设置单进程 `TESTCONTAINERS_RYUK_DISABLED=true`，仍由 TestEnvironment.DisposeAsync 主动回收。0 通过、2 失败、0 跳过（`X7XafSa6`）。API 描述在释放 PostgreSQL 时 Docker 返回 500，分页测试创建 PostgreSQL 时 Docker 请求超时。本轮容器事件与清理记录同目录。
- 按本次测试唯一标签 org.testcontainers.session-id=13154f15-8284-4195-94ff-226137b1e123 和 PostgreSQL 镜像核对。Docker 强制删除 6bb6f6144177 再次返回 500，改用 `docker container stop --time 120` 后 `docker container rm --volumes` 成功。第二个容器 67824ed6cf65 在超时后才创建，确认处于 Created 后执行 `docker container rm --volumes`。两次 destroy 事件、回收命令结果与会话容器列表为空的证据见 `X7XafSa6` 下 containers-events.log、cleanup.log、cleanup-late.log 和 containers-final.log。未操作其他会话资源。
- 临时对照在 PostgreSQL 启动后先注册停止、再由原夹具释放，不吞异常。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --filter FullyQualifiedName~Management_lists_keep_their_response_shapes`，0 通过、1 失败、0 跳过（`VZJBtcbN`）。Docker 创建 Ryuk 时超时，尚未启动 PostgreSQL，无法判断先停止是否有效。已恢复夹具源文件并用 cmp 与 git diff 核实。
- Docker 未恢复时改用临时运行器。执行 `NEXUS_LOCAL_REUSE=1 /private/tmp/nexus-fw-localdb/run modules/iam/test/Nexus.Iam.IntegrationTests --filter 'FullyQualifiedName~Api_description_exposes_the_Iam_contracts|FullyQualifiedName~Management_lists_keep_their_response_shapes' --logger trx --results-directory "$out"`，运行器内部添加 `-m:1`。在独立副本中重新编译测试，使用本机 PostgreSQL 16.16 独立数据库，原迁移、应用服务、真实 HTTP 宿主和断言均保留。2 通过、0 失败、0 跳过（`2jmhEI6u`）。host.log 确认进程关闭、端口释放和数据目录移除。compare.log 记录两份测试、AdminFixture、五份契约与宿主等程序集和工作树逐字节比对一致。
- 按各项最后有效结果统计，分页契约 18 项、通用架构 121 项、IAM 应用 20 项、IAM 集成 6 项，共 165 通过、0 失败、0 跳过。Docker 的容器创建、镜像网络和回收不在本机运行器覆盖范围内。未执行浏览器或全量回归。[19](19-acceptance.md) 仍须用标准容器夹具重新构建并全量复验。
- 实施提交 `dec6139`，同步集成 `ea059b0` 的合并提交为 `4080ff6`。框架文档入口保留分页、EF Core 和密钥保护链接。合并后依次执行 `dotnet test test/Nexus.Architecture.Tests`、`dotnet test framework/test/Nexus.Application.Contracts.Tests`，分别 121、18 通过，0 失败、0 跳过（`nJ1eMlUj`）。相对集成分支的变更文档中，152 处本地链接均能解析。
- 本单集成提交 `8a09e36` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
