# 0113 临时角色授权

## 变更背景

按[批准记录](0002-implementation.md)落实[工单 13](../../../../.scratch/iam-authorization/issues/13-temporary-grants.md)及故事 22、23。临时代理的资格需按时开始和结束，支持提前撤销及保留独立来源。

## 变更内容与范围

扩展 IAM 组织角色分配、有效范围读取、授权历史与 IAM Admin 用户管理。开始时间含、结束时间不含，沿用永久分配和现有任职边界，逐份判断并合并有效来源。

## 不涉及范围

不新增个人功能授权、审批、定时清理或跨模块依赖。不改变全局管理授权、岗位定义、平台管理员保护或接入后续行级执行。不更新真实业务库。

## 影响分析

IAM 数据表新增可空起止时间列，旧记录继续永久有效。调整永久记录唯一约束以允许临时分配独立存在。复用写入锁、版本变更与审计，读取时按当前时间判断。回退前需备份并移出临时记录，避免删列后恢复为永久或违反唯一约束。

## 已确认测试边界

按[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)和工单逐项执行。

- T07 通过组织角色领域公开入口，固定时间验证起止、非法区间、永久和提前撤销，不涉及存储。
- T03 通过两实例 IAM HTTP 决策与隔离 Redis 热缓存验证无消息时首次跨界判定，不依赖等待过期。
- T08 通过管理和个人 HTTP 入口、真实网关页面验证来源、操作者、原因、历史、独立分配与撤销，不断言内部表。
- T21 检查架构、受影响工程构建和自动化测试、前端类型检查。

## 最终实施结果

工单 13 验收通过。按[组织角色接口](../../../../aspnet-core/README.md#按组织分配角色)与[管理端操作说明](../../../../apps/iam-admin/README.MD#功能模块)实现，未扩大范围。临时分配的起止时间同时填写并统一为 UTC，永久分配保持原输入。历史入口要求原有组织角色管理权限，按授予时间和分配 ID 倒序读取。与旧全局入口保持隔离。仅在隔离环境执行正向迁移，未操作真实数据库或演练降级。

### 验证记录

- T07 在 `aspnet-core/` 以 `DOTNET_PROCESSOR_COUNT=2` 还原解决方案，执行 `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-restore -m:1 --filter FullyQualifiedName~TemporaryRole`。首次缺带期限的 Grant 与 EffectiveAt，补齐后 1/1 通过。新增非法区间时等起止未抛异常，修正后移除过滤器，领域测试 19/19 通过。起止同时提供，精度以 PostgreSQL 支持的微秒为限，避免存储截断提前放行。
- T03 先以 HTTP 输入契约发放带时区的临时分配，缺少带起止时间的 GrantScopedRoleInput 构造函数。补齐输入、映射、数据库条件和迁移后，执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~TemporaryRoleApiTests`，通过 1/1。两台 IAM API 均热身并观测到隔离 Redis 命中，未在边界发送变更消息，开始点首次读取出现指定组织，结束点首次读取消失。缓存只承载既有全局入口许可，组织授权每次从 PostgreSQL 按当前时间读取。
- 在工单 12 的 `912760b` 之后生成[增量迁移](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225071211_TemporaryGrants.cs)，DbMigrator 构建通过。EF CLI 10.0.10 提示运行时为 10.0.11，未改变版本。回退保护拒绝在仍有临时分配时删列。升级、回退与历史保护见[迁移说明](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md)。
- T08 按同一用例继续发放永久和临时来源。历史接口首次返回 405。加入分配历史和统一管理权限检查后，复跑同一测试 1/1 通过。个人读取他人管理历史返回 403，管理员可查来源、操作者、原因、期限和撤销人。提前撤销和按时到期均保留同组织同角色的永久来源。
- IAM Admin 的 Vite 页面专项初次未找到「临时代理」开关。沿用用户管理弹窗，新增本地时间输入、分配历史与指定分配的提前撤销。历史以嵌入式记录展示，先读取五条，按需加载更早记录。以 `node --test --test-name-pattern=临时代理 tests/users.test.mjs` 复验通过 1/1，确认起止时间校验失败没有提交，修改后按 UTC 发出，撤销仅使用对应 ID。
- 基于 `912760b`，从 `aspnet-core/` 以 `dotnet test <project> --no-restore -m:1` 串行执行架构检查 158/158、IAM EF 5/5、应用 20/20、领域 21/21，均通过。
- 合入 06 之前构建的 IAM 集成测试工程 0 警告、0 错误，筛选 `FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~IntegrationTests.Roles.ScopedRoleTests|FullyQualifiedName~TemporaryRoleApiTests` 通过 7/7。涵盖显式控制器、描述、服务解析、组织分配与临时角色。
- 合入工单 06 的 `76f9d01` 后，在 `apps/iam-admin/` 运行 `corepack pnpm typecheck`、`corepack pnpm build`、`corepack pnpm test`，均通过，自动化测试 40/40。前置 `apps/sso/` 以冻结锁文件安装并构建通过，供真实网关测试使用。
- 合入工单 12 的 `0739d49` 后，IAM Admin 再次通过类型检查与构建。随后同步 `b970ac5` 的后端查询和 `1645180` 的验收文档，组织角色按时限过滤后与全局及岗位来源合并，内置权限与清单功能共用同一组来源。
- T21 在 `aspnet-core/` 执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1`，受影响工程构建通过。0 错误，1 条 CS8604 可空引用警告来自工单 12 的 `PositionApiTests.cs:67`，本单未调整该文件。
- 最终专项 `NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~TemporaryRoleApiTests|FullyQualifiedName~ScopedRoleBrowserTests'` 通过 2/2，无跳过。[双实例测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Roles/TemporaryRoleApiTests.cs)复验时间边界、重叠分配、历史与撤销。[真实网关双会话](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Roles/ScopedRoleBrowserTests.cs)在 Chrome 中由管理员授予和撤销永久及临时角色，员工刷新后分别看到对应工厂权限出现与消失。核对授权与撤销审计，未重复执行全量解决方案回归。
