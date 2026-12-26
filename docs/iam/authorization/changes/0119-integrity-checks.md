# 0119 受限业务完整性校验

## 变更背景

依据[实施批准](0002-implementation.md)、[数据权限设计](../data-permission.md)及[工单 19](../../../../.scratch/iam-authorization/issues/19-integrity-checks.md)，在隔离商品样例中补齐隐藏客户编码冲突与不可见订单引用保护。基线 `e71f916e`。

## 变更内容与范围

沿用现有下单客户、商品订单和清单发现机制。登记创建与删除客户的写用途，先核验写入授权，再让 PostgreSQL 按租户内完整编码及订单外键裁决。复用重复记录错误并在 IAM Domain.Shared 中增加通用引用冲突错误码和本地化，限制约束冲突响应，加固商品示例的源码检查。

## 不涉及范围

不提供全量查询、存在性探测或关闭过滤器的入口。不修改生产 IAM 表、迁移、账号、共享数据库、部署与前端，不扩展为通用客户管理。

## 影响分析

仅隔离样例建库及测试清单增加约束和用途。复用已接入的公开执行契约及现有数据库驱动，不增加模块依赖。组织只约束写入资格，同租户内跨组织的客户编码仍须唯一。

## 测试边界

据[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，T15 由真实 WebGateway 在隔离 PostgreSQL 验证冲突、并发写入、删除与授权回读，无法由 HTTP 证明源码没有旁路。T11 用 Roslyn 与正反例覆盖普通业务代码访问边界，不代替运行时并发测试。T21 构建受影响工程并运行专项回归。

## 最终实施结果

已完成工单专项验证。实际实施与批准范围一致。在 aspnet-core 下使用 .NET 10.0.107、`DOTNET_PROCESSOR_COUNT=2`、`-m:1`，清除 `Audit__RetentionDays`。构建工程后用 `dotnet vstest` 筛选公开行为。

- T15 首次运行 `CustomerIntegrityTests`，无创建范围的请求预期 403，实际得到 404，尚无创建入口。登记写用途，按用户实际提交的字段、可信租户和默认组织校验，直接写入带唯一约束的客户表。
- T15 创建专项 1/1 通过。未授予创建范围的请求为 403，授予后隐藏客户 C2 的编码冲突为 409，冲突前后按 ID 读取均为 404。另一租户已持有 C3，当前租户在首个请求保存前让第二个请求提交相同编码。第二个请求返回 204，首个请求及后续重试均为 409，错误严格只有 `Nexus.Iam:DuplicateRecord` 和固定本地化消息。
- T15 首次运行 `A_hidden_order` 时角色配置返回 400，清单尚无客户删除用途。增加原记录范围过滤、行版本与限制级联删除的外键。复用已有管理错误响应格式，为引用冲突提供稳定的 `Nexus.Iam:RecordInUse` 错误码和提示。
- T15 一厂主管删除被二厂订单引用的一厂客户，得到 409，响应仅含固定错误码和本地化提示。随后按原授权读回客户，结果一致。删除二厂客户、外租户客户及缺失目标均为 404。增加二厂删除范围后删除未被引用的二厂客户成功，回读为 404。
- T11 以 `FullyQualifiedName~ProtectedQueryRuleTests` 首测，新增 5 个反例全部漏检，既有 17 个用例通过。补充[源码规则](../../../../aspnet-core/test/Nexus.Architecture.Tests/README.md)后，拒绝直接枚举订单、按编码探测客户、先筛选后授权、直接注入 DbSet 和使用未登记类型别名。原始驱动、关闭过滤器和普通业务方法检查继续执行。此处只检查 C# 可见语法，运行时由登记用途和行授权约束，未提供独立的完整性查询接口。

### 构建与同步验证

- 工单 35 合入后，在 `a002455a` 仅增量编译部分依赖，联合首次测试 5/9 通过。4 项商品测试在准备夹具读取 IAM 用户时收到 500，未进入业务断言。同步至 `eb50fc8e` 后执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore` 重建完整依赖，0 错误，保留已有的 `Organizations/PositionApiTests.cs:67` CS8604 警告。执行 `dotnet vstest` 筛选 `FullyQualifiedName~CustomerIntegrityTests|FullyQualifiedName~ResourcePurposeTests|FullyQualifiedName~IntegrationTests.Architecture`，9/9 通过，无跳过。只使用隔离 PostgreSQL 和 Redis，未连接共享业务库。
- T21 首次构建架构工程后，在依赖已重建的基础上使用 `dotnet build test/Nexus.Architecture.Tests --no-restore --no-dependencies -m:1`，0 警告、0 错误。确认架构测试目录中的 IAM Domain.Shared 与本次构建输出相同。以 `dotnet vstest` 运行架构工程 DLL，181/181 通过，无跳过，包括生产错误码、商品方法和实际源码扫描。未重复执行解决方案全量测试，无前端改动。
- 检查变更文档的本地链接、功能目录和 `git diff --check`。
