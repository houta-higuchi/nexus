Status: ready-for-agent
Blocked by: 03, 04

# 05 领域约定、错误与本地化

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q38–39、42–48 · [前置 03](03-test-base.md) · [前置 04](04-core.md)

## Nexus.Domain.Shared 与 Nexus.Domain

**现有入口**　Domain.Shared/Errors、Localization/AdminMessages.resx，BusinessApplication，UnifiedSession，AdministrationResult。

统一错误命名、资源注册与回退，检查重复。将实体能力按实际需要接入，保留业务结果、相等性和同步撤权。若现有实体无法无损接入则保留专用实现，在示例验证标准路径。

**验收示例**　角色保护仍映射到已发布的角色错误码。

## 技术约束与不涉及范围

领域层不能依赖 HTTP，错误状态交给协议入口处理。

**不涉及范围**　通用 Result 强制替换、改变聚合语义、引入分布式消息。

## 验收条件

- [x] Unit Test 验证同 Code 不同字段的比较、会话新旧实例、资源缺失及错误参数。
- [x] Integration Test 复核已发布错误码、角色拒绝和迁移快照，Static Analysis 检查错误码冲突。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0006](../../../docs/dotnet/framework/changes/0006-domain.md) 基于 03 集成 `bd1d82d` 建树，包含 04 集成 `f128dc2`，已核对 02 `1607911`、01 `a05f404`、结构收口 `b067117` 与 main `ac45f34`。IAM 仍由模块维护 12 个业务码和 10 条中文资源。标准实体、值对象用 [ABP 示例](../../../aspnet-core/framework/test/Nexus.Domain.Tests/README.md) 验证，现有 IAM 模型保留专用实现。
- 在 aspnet-core 下用 SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2`、`Logging__LogLevel__Default=Warning`。每轮使用 `out=$(mktemp -d /private/tmp/nexus-fw-05.XXXXXXXX)`，下列目录后缀均相对于 `/private/tmp/nexus-fw-05.`，测试命令均追加 `-m:1 --logger trx --results-directory "$out"`。
- 首次还原未结束时启动的两次命令没有生成 TRX，不计作通过。还原结束后执行 `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-restore` 验证 12 项基线（`yxtwyYb8`）。`dotnet test framework/test/Nexus.Domain.Tests --no-restore` 复现未替换占位符（`bXES9WgS`）和参数不足抛出 FormatException（`smszsWi7`）后，3 项资源测试通过（`BEwaDrh9`）。`dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --filter FullyQualifiedName~AdminMessagesTests` 接入前复现模块未注册消息资源（`EparEaXJ`）。
- 迁移前 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --filter FullyQualifiedName~Maintain_independent_grants` 在新增空响应、重复角色及系统管理员保护断言之后，原有分页查询（RoleTests.cs 第 110 行）收到 503，1 失败、0 跳过（`yxtwyYb8`）。保留原测试及请求超时。示例聚合首次测试发现 ABP ValueObject 未覆盖 Equals（`dhgnTDuW`），已用 ValueEquals 和相应哈希实现 .NET 值相等。
- 运行 `dotnet restore Nexus.slnx -m:1`（`JvyN16ck`）、`dotnet build Nexus.slnx --no-restore -m:1`（`WbqzK65Q`），24 个项目，0 警告、0 错误。执行 `dotnet test framework/test/Nexus.Domain.Tests --no-build`、`dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-build`、`dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-build`、`dotnet test test/Nexus.Architecture.Tests --no-build`，分别通过 4、13、2、121 项，0 失败、0 跳过（`WbqzK65Q`）。迁移目录 Git 树仍为 `fbd7c1d04bcdcaef49a3031830db5253c960b061`，HasPendingModelChanges 为 false。
- 为匹配现有测试风格补齐显式构造函数后，对 framework/test/Nexus.Domain.Tests、modules/iam/test/Nexus.Iam.Domain.Tests、test/Nexus.Architecture.Tests 分别运行 `dotnet test "$project" --no-restore -p:BuildProjectReferences=false`，复用已构建的生产依赖，分别通过 4、13、121 项，0 失败、0 跳过（`s3hA578W`）。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~Maintain_independent_grants` 复测整条角色场景，1 通过、0 失败、0 跳过（`PLvZHzmu`），包括此前出现 503 的原有分页查询。未改超时及权限策略。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~Architecture` 4 通过，0 失败、0 跳过（`PLvZHzmu`）。按各组最后一份有效 TRX 统计 145 通过、0 失败、0 跳过。本单未运行浏览器或全量回归。
- 本单集成提交 `e1ab50f` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
