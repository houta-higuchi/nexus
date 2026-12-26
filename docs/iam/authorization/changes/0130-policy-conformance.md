# 0130 跨语言策略一致性

## 变更背景

[批准记录](0002-implementation.md)覆盖[工单 30](../../../../.scratch/iam-authorization/issues/30-policy-conformance.md)。工单 25 和 27 已提供项目成员关系和强制约束，其他语言接入者仍需要可重复运行的[协议样例](../integration.md)。

## 变更内容与范围

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T14 从版本化 JSON 计划与记录验证 V1 至 V9 的行、字段和拒绝语义，不覆盖真实持久化。T01 从 OpenAPI 和清单、决策、变量、关系样例验证结构与能力边界。T15 从公开决策 HTTP 与真实 WebGateway 商品请求核对隔离数据库中的可见结果、字段和错误。T21 构建受影响工程并执行架构检查与专项测试。

在 IAM 授权、公开决策协议和框架 FieldRead 中增加只读计划表达。仅为明确登记的用户服务执行器提供可完整表达的范围，沿用既有清单、用户校验和服务端行授权，不激活生产商品入口。

## 不涉及范围

不交付其他语言 SDK，不代替真实服务互操作，不改变身份凭据、部署或共享库。仅使用测试宿主和隔离数据。

## 影响分析

沿用既有公开契约及网关与服务各自的决策边界。固定输入只用于适配器验收，不能建立用户身份或成为可重放凭证。无新增跨模块依赖。

## 最终实施结果

工单树起点 98c8a12，包含工单 25、27，已同步 a5653f9。以下 .NET 验证均在 `aspnet-core/`，设置 `DOTNET_PROCESSOR_COUNT=2` 并指定 `-m:1`。

### T14 固定向量和已授权条件

- 从[向量](../policy-vectors.json)加载原始协议。首次缺少样例读取器编译失败，补齐后 V1 至 V4 只返回前两条，各自保留脱敏电话，工厂原值未披露。V5 至 V8 首次在 ne 处拒绝，加入空值、区分大小写的 ID、集合、十进制与时刻比较后通过。V9 首次在无记录时未发现缺少掩码，改为预先检查整棵树。进一步移除项目映射时本人分支短路通过，补齐执行前字段检查。轻量 xUnit 工程直接编译同一读取器、用例和框架掩码，4/4 通过。
- `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --filter FullyQualifiedName~RowConditionTests` 首次缺少 BindProtocol，增加当前用户和每次任职的组织子树映射后 5/5 通过。
- `dotnet test framework/test/Nexus.Application.Tests --filter FullyQualifiedName~FieldReadTests` 首次缺少 Describe，增加同一字段许可的读取级别和掩码输出后 4/4 通过。
- `dotnet test modules/iam/test/Nexus.Iam.Application.Tests --filter 'FullyQualifiedName~ServiceReadPlanTests|FullyQualifiedName~MandatoryPlanTests'` 首次缺少 ServiceReadPlan，增加映射、变量、关系与能力检查后 2/2 通过。补测清单掩码缺失时原本仍能签出计划，加入掩码一致性检查后 2/2 通过。

### T01 契约

从 `aspnet-core/` 执行 `uv run --offline --with openapi-spec-validator --with openapi-schema-validator --with pyyaml modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py`。Sales 样例起初未列变量，补齐后清单、请求、决策、变量、关系正反例通过。补充能力清单检查，首次缺少所需能力分析函数，遍历计划后通过。

### T15 与 T21

首次 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 -p:NuGetAudit=false` 发现 File 与 Nexus.File 命名空间冲突，改用 System.IO.File。再次执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~PolicyConformanceTests` 成功编译。网关阶段正常返回空计划，实际 service 请求得到 400，尚不能从决策协议读取策略。增加绑定单一 ReadApi 的服务执行器和[公开计划](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Authorization/IAdminReadPlan.cs)。授权响应只使用已确认的同一份任职、字段和条件。不能表达强制执行器时拒绝，禁止回退到无条件访问。IAM HttpApi 增量编译成功。

- 在 a5653f9 上，`dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore` 通过，保留 PositionApiTests.cs 第 67 行既有 CS8604 警告。清除 Audit__RetentionDays，于隔离环境执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter 'FullyQualifiedName~PolicyConformanceTests|FullyQualifiedName~PolicyVectorTests|FullyQualifiedName~IntegrationTests.Architecture'`，10/10 通过，无跳过。
- 同一商品清单、任职、成员和记录下，网关预判计划为空，受限执行器复核后返回可执行的服务计划。按协议读取器输出与实际 WebGateway 列表比对，均为 A、D，A 的手机号显示为 `138****5678`，D 的号码为 null。两者都没有工厂、归属人和成本原值。逐一移除五项能力、跨 API、错误阶段和操作均返回 403，重复能力 400，旧目录 409，缺认证证明 401。启用强制密级后，无法表达该条件的远程计划返回 403，本地商品只剩 D。撤销授权后两侧均为 403。
- 同一基线对领域行条件、应用授权和框架授权分别执行 `dotnet test <工程> -m:1 --no-restore` 并筛选 RowConditionTests 或 Authorization，分别为 5/5、8/8、9/9。
- 同步 ad82890，保留工单 23 的独立导出字段许可及合并条件。公开只读计划不授予 export。

`dotnet test test/Nexus.Architecture.Tests -m:1 -p:NuGetAudit=false` 在 ad82890 同步后通过 176/176。沿用此次依赖构建，运行 `dotnet test <工程> --no-restore -m:1 -p:BuildProjectReferences=false --filter 'FullyQualifiedName~Tests.Authorization|FullyQualifiedName~RowConditionTests'`。Nexus.Application.Tests 13/13（含导出权限交集和脱敏），Nexus.Iam.Application.Tests 8/8，Nexus.Iam.Domain.Tests 5/5 均通过，无跳过。

联合基线 ad82890 在隔离环境重复执行同一集成工程构建，0 错误，保留既有 CS8604。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter 'FullyQualifiedName~PolicyConformanceTests|FullyQualifiedName~PolicyVectorTests|FullyQualifiedName~ProductExportTests|FullyQualifiedName~IntegrationTests.Architecture'`，11/11 通过，无跳过。重新检查 OpenAPI、变更目录、相对链接及空白差异。

工单 30 的专项验收已完成。按[接入说明](../integration.md#iam-用户服务决策)仅开放可无损表达的受限服务读取，其他情况停止执行。Sales 样例用于离线协议校验，真实 HTTP 比对使用隔离 IAM 商品清单。未改动前端，未跑全量解决方案。其他语言 SDK 与真实互操作不属于本次验收，真实 Python 接入仍因缺少工程为 `BLOCKED`。
