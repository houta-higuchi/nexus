Status: ready-for-agent
Blocked by: 06, 07

# 09 应用服务、查询与输出映射

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q4、21、27–28、31、37 · [前置 06](06-contracts.md) · [前置 07](07-ef-registration.md)

## Nexus.Application 与只读、CRUD 服务

**现有入口**　NexusIamApplicationModule、Application/Registration、EfCoreApplicationRepository，结构工单 06 的 Mapperly 成果。

组合异步分页、白名单排序、投影与模块 Mapperly 注册。复用只读及 CRUD 实现，特殊写入必须走领域方法。核对 IAM 查询可迁移部分，保留不可等价替代的仓储并记录原因。

**验收示例**　按 Name 再按 Id 稳定分页，数据库只返回 DTO 所需列。

## 技术约束与不涉及范围

查询在工作单元内异步执行，返回具名 DTO。

**不涉及范围**　给 Application 加 EF 包、自动覆盖聚合或泄露敏感字段。

## 验收条件

- [x] Unit Test 检查排序白名单、相同名称的稳定次序、空页和只读映射。
- [x] Integration Test 实际执行数据库端查询与模块映射，验证只读服务无写操作且保留 IAM 并发更新。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0010](../../../docs/dotnet/framework/changes/0010-application.md) · [组件与扩展入口](../../../aspnet-core/framework/src/Nexus.Application/README.md)。从 06 集成 `8a09e36` 建树，核对 07 集成 `89fc3cd`、结构收口 `b067117` 与 main `ac45f34`。
- 在 aspnet-core 使用 SDK 10.0.107 和 `DOTNET_PROCESSOR_COUNT=2`，框架独测起设置 `Logging__LogLevel__Default=Warning`。各轮使用 `out=$(mktemp -d /private/tmp/nexus-fw-09.XXXXXXXX)`，下列后缀相对于 `/private/tmp/nexus-fw-09.`。各条 dotnet test 命令均追加 `-m:1 --logger trx --results-directory "$out"`。
- 基线 `dotnet restore Nexus.slnx -m:1`、`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --filter FullyQualifiedName~ApplicationMappingTests`，原 IAM 模块映射 1 通过，0 失败、0 跳过（`1WNS9k98`）。
- `dotnet test framework/test/Nexus.Application.Tests` 首轮缺查询组合，编译失败（`opnElSWS`）。后续加 `--no-restore`，分页 1 通过（`Gqe0ELwo`）。额外加 `-p:BuildProjectReferences=false` 复现缺少只读映射、服务基类与接口的编译失败（`B2ipQekW`、`IzZxxht1`）。补齐实现并编译依赖，分页与只读映射 2 通过（`QFzHseso`），加入直接调用后加 `--filter 'FullyQualifiedName!~Domain_writes'`，3 通过（`qFTjgwEP`）。通过各轮均为 0 失败、0 跳过。
- `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1` 成功，37 个项目，0 警告、0 错误（`lr85Bjh2`）。执行 `dotnet test test/Nexus.Architecture.Tests --no-build`、`dotnet test modules/iam/test/Nexus.Iam.Application.Tests --no-build`、`dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter '(FullyQualifiedName~Architecture|FullyQualifiedName~ApplicationMappingTests)&FullyQualifiedName!~Api_description_exposes_the_Iam_contracts'`、`dotnet test framework/test/Nexus.Application.Contracts.Tests --no-build`，分别 121、20、4、18 通过，0 失败、0 跳过（`hexKI4uG`）。
- 将非法排序直接调用移出真库用例，补充创建与更新的必填校验。重复 `dotnet test framework/test/Nexus.Application.Tests --no-restore --filter 'FullyQualifiedName!~Domain_writes'`，4 通过、0 失败、0 跳过（`N1TFHga1`）。
- Docker info 首次探测 8 秒超时，二次返回版本，仍有 Created 状态的 Ryuk 和 PostgreSQL（`WCWGqIzw`）。按共享运行器说明在独立副本启动临时 PostgreSQL 16.16，仅替换测试环境资源启动，复用本树 Debug 依赖，重新编译测试。未覆盖 Docker 镜像、网络与容器回收。
- `NEXUS_LOCAL_REUSE=1 /private/tmp/nexus-fw-localdb/run framework/test/Nexus.Application.Tests --logger trx --results-directory "$out"`，5 通过、0 失败、0 跳过（`N6gwc1AV`）。验证过滤后计数、同名翻页、实际 SQL 中的 WHERE/ORDER BY/LIMIT/OFFSET、排除内部列、跨工作单元的创建、改名与删除以及未授权操作。数据库停止、端口关闭且数据目录已删除。
- `NEXUS_LOCAL_REUSE=1 /private/tmp/nexus-fw-localdb/run modules/iam/test/Nexus.Iam.IntegrationTests --filter 'FullyQualifiedName~Architecture|FullyQualifiedName~A_stale_application_write|FullyQualifiedName~Register_and_edit_business_application|FullyQualifiedName~ApplicationMappingTests' --logger trx --results-directory "$out"`，7 通过、0 失败、0 跳过（`iBa7iqld`）。IAM 接口描述、真实管理 HTTP、两种映射及四字段过期更新保护通过，数据库关闭并删除。compare.log 记录五个程序集与四份测试源码逐字节比对。两轮本机运行器内部均追加 `-m:1`。
- `dotnet test test/Nexus.Architecture.Tests --no-build` 复核最新测试源码，121 通过、0 失败、0 跳过（`N2LXIEHU`）。按最新有效用例去重 171 通过、0 失败、0 跳过。未跑浏览器及解决方案全量，标准 Testcontainers 入口留待[最终验收](19-acceptance.md)。
- 本单集成提交 `ecd1e1c` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
