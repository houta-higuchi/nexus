# 0118 特殊查询与缓存权限

## 变更背景

[工单 18](../../../../.scratch/iam-authorization/issues/18-protected-queries.md)属于[已批准实施](0002-implementation.md)的 P4 功能变更。[商品查询](0115-product-scope.md)已按用途限定范围。尚需验证业务缓存、已加载对象和特殊查询无法跳过该范围。

## 变更内容与范围

沿用隔离商品宿主及其真实 IAM 决策，在受控仓储复用当前行和字段授权，增加业务缓存读取及受控特殊查询。通用架构测试对受控访问边界和反例执行静态检查，更新当前接入说明。

## 不涉及范围

不发布商品模块，不变更 IAM 数据库模型、授权合并或 API 协议，不开放任意 SQL、存储过程或独立连接，不接入其他数据库、真实检索服务或生产环境。

## 影响分析

复用现有 EF Core、PostgreSQL、授权快照和 Roslyn。保留宿主租户过滤、强制条件与字段投影，缓存不得持有请求身份上下文或授予数据访问权。无新增跨模块依赖。

## 已确认测试边界

遵循[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，逐项先写失败用例再实现。

- T09 从真实 WebGateway 请求商品，经 IAM 管理 HTTP 配置两名主体和撤权。验证缓存、投影及预加载实体不会放宽可见范围，断言响应和可观察的缓存复用，不检查缓存键或 SQL 文本。
- T09 从相同操作及用途比较普通与受控查询的结果、总数和分页，未支持的命令拒绝。
- T11 经架构测试检查实际源码及原生 SQL、存储过程、独立驱动、关闭过滤器和跨模块读取的正反例。静态检查不能代替执行时范围验证。
- T21 构建受影响的 IAM 集成工程和架构工程，执行专项及相关回归。仅使用隔离环境。

## 最终实施结果

已按批准范围完成[隔离商品查询适配](../data-permission.md#隔离商品的缓存与特殊查询)和[架构检查](../../../../aspnet-core/test/Nexus.Architecture.Tests/README.md)。以 EF Core 参数化 LIKE 作为受控特殊查询，任意 SQL 和存储过程保持关闭。仅在隔离宿主中使用有界进程内业务缓存。后续检索场景同样需要先落实候选范围，再访问已授权的内容。本工单不包含工单 42 的检索实现。

### 逐项验证

- T09 缓存。工单树基线 `0a52f01`。在 aspnet-core 下设置 `DOTNET_PROCESSOR_COUNT=2`，清除 `Audit__RetentionDays`。先以 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 -p:NuGetAudit=false` 构建，再用 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~Warm_cards` 首测。宽范围分析员已从网关获取成本和手机号，第二次读取后缓存命中断言失败。
- T11 架构。对 `Nexus.Architecture.Tests` 使用 `dotnet vstest` 筛选 `FullyQualifiedName~ProtectedQueryRuleTests`，首轮 15 个反例漏检，正例通过。接入源码检查后工程回归 175/175。补测直接在名为 products 的 DbSet 调用 FindAsync，复现 1 个漏检。移除依赖变量名的例外，隔离仓储内部查名方法改用 FindNameAsync。
- T11 补测后，`dotnet build test/Nexus.Architecture.Tests -m:1 --no-restore --no-dependencies` 构建成功，0 警告、0 错误。通过 `dotnet vstest test/Nexus.Architecture.Tests/bin/Debug/net10.0/Nexus.Architecture.Tests.dll` 回归 176/176，含 16 个反例、1 个正例及实际源码扫描。
- T09 网关专项。对 `Nexus.Iam.IntegrationTests.dll` 执行 `dotnet vstest` 筛选 `FullyQualifiedName~ProtectedQueryTests`，共 2 项。缓存用例通过。两名用户在同一网关独立登录，分析员可读取成本和手机号，重复读取时成本缓存命中。预加载 B 后一厂用户的详情与卡片均为 404，列表仅 A、D。撤销分析员字段许可后 A 未输出成本或手机号，撤销行范围后 B 返回 404，列表总数为 0，旧缓存未命中。特殊查询用例首轮失败，搜索 C 的总数期望 1，实际为 3。随后在相同列表用途下接入普通名称过滤和受控 LIKE。缓存命中与未命中均使用当前字段投影，仅缓存已获准读取的成本。

### 同步集成

在 `1d4ea1b` 基线上重建 IAM 集成工程和架构工程，通过 176 项架构检查。对 IAM 集成 DLL 用 `FullyQualifiedName~ProtectedQueryTests|FullyQualifiedName~ProductFieldTests|FullyQualifiedName~Combined_contributions|FullyQualifiedName~IntegrationTests.Architecture` 筛选，首次通过 8/9。两项新增场景和字段投影均通过，组合查询出现 400。原先的组合入口内部调用公开列表方法，新增搜索参数后需要为此调用传空命令。改为各入口使用各自受控数据源，仅共享分页与统计。没有新增操作或放宽授权。

在 `b8e34d9` 基线上同步工单 21 的字段和行授权变更。以相同命令重建 IAM 集成工程与架构工程，0 错误。架构工程 0 警告，IAM 集成工程保留既有 `Organizations/PositionApiTests.cs:67` 的 CS8604。架构检查 176/176，`ProtectedQueryTests` 2/2，通过真实 WebGateway、隔离 PostgreSQL 与 Redis 验证，无跳过。普通列表与受控搜索均返回 A、C、D，总数 3、合计 13，按名称搜索 C 得 1 条，搜索 B、百分号或下划线均为 0。未登记、重复、SQL 和存储过程命令均返回 403。

组合授权回归使用同一 `b8e34d9` 集成程序集筛选 `FullyQualifiedName~Combined_contributions`，1/1 通过。双实例合取、析取、调整角色范围、无通知时的下一请求及空授权仍符合原约束。

同步 `452a5f4` 后，工单 43 仅涉及 File 迁移和存量比对，未改变商品契约及执行逻辑。在最新工作树复验 `Solution_projects_and_source_files_follow_the_layout`、`ProtectedQueryRuleTests` 和 `Product_business_methods`，19/19 通过。没有重复执行解决方案全量测试，不涉及前端。
