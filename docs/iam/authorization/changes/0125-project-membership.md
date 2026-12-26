# 0125 业务选项与项目关系

## 变更背景

[批准记录](0002-implementation.md)下的[工单 25](../../../../.scratch/iam-authorization/issues/25-project-membership.md)要求管理员选择可委派的项目、工厂，成员变动后下一次查询及时生效。

## 变更内容与范围

扩展 IAM 条件组、角色管理接口、IAM Admin 编辑页与受控行权限适配，使用隔离商品宿主验证受信业务选项与实时项目成员关系。

## 不涉及范围

不复制业务成员明细，不接受自定义地址或脚本，不跨模块读表，不修改真实业务数据、部署、共享库或授权。

## 影响分析

沿用已批准清单、角色修改、管理委派、提权限制和组织边界。所有者按公开契约提供可选项及受控关系判断，无法确认时关闭相应路径。只在隔离环境接入示例。

## 测试边界与最终实施结果

已完成本工单开发与专项验收。按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿，T14 通过公开条件绑定验证本人、项目、组织，T15 验证管理 HTTP 分页与保存、页面配置和真实网关商品查询，T21 构建、专项测试、架构与前端类型检查。

### T14 条件绑定与管理输入

- 在 `aspnet-core` 以 `DOTNET_PROCESSOR_COUNT=2` 运行 `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests -m:1 --filter FullyQualifiedName~RowConditionTests`。项目成员首轮 CS1061 缺少 `BindProject`，补齐后 3/3 通过。本人和当前项目成员限于授权组织内，空项目不能凭成员标志放行，旧版绑定不承接项目关系。
- 增加工厂和项目精确匹配用例，首次在解析引用值时抛出 BusinessException。加入 UUID 比较及引用提取后 4/4 通过。复用当前构建执行该领域测试工程，27/27 通过，无跳过。
- 在 `apps/iam-admin` 用 Node 24.19.0 和 pnpm 10.33.4 执行 `corepack pnpm install --frozen-lockfile --offline`。运行 `node --test tests/business-options.test.mjs`，首次把关系当作子组读取，出现 TypeError。识别关系、检查选项必填后 1/1 通过。增加可选条件用例时缺少 comparisonsFor，按用途能力生成选项后 2/2 通过。

### T15 场景及 T21 后端验证

- 初始基线 `452a5f4`。编写选项的管理 HTTP 用例时，公开选项 POST 路由检查失败。补充角色 API 和契约后检查通过。商品关系测试初次单独编译报告 `ChangeProjectsAsync` 和 `StopMembershipProvider` 缺失，同时跨程序集探测无法解析部分内部夹具。后续验证全部在本工单的完整测试工程执行。
- 同步 `4bf094e`，保留工单 18 的预加载与成本缓存装配。项目成员关系放在商品 PostgreSQL 库，查询按已认证用户的本地子查询过滤。工厂与项目选项只在隔离宿主注册，使用 Nexus.Application.Contracts 的公开契约，未引入新工程引用。没有新增跨服务回调或生产数据源。旧版仅提供组织与负责人的路径不能获得项目范围。
- 在 `aspnet-core` 清除 `Audit__RetentionDays` 并设置 `DOTNET_PROCESSOR_COUNT=2`。以 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 -p:NuGetAudit=false` 构建成功，0 错误，保留 PositionApiTests.cs:67 既有的 CS8604 警告。用 `dotnet vstest` 对集成程序集筛选 ProjectMembershipTests、Role_editor_can_share、Combined_contributions 和 IntegrationTests.Architecture。首轮 6/9，业务选项搜索、保存、停用、越界、伪造和复用验证及五项宿主架构通过。
- 初次成员测试在新 PostgreSQL 握手时收到异常响应 H，未执行权限断言。两个非项目回归在网关访问商品时返回 500。最小 EF 翻译探测定位到嵌套 Lambda 共用了同一参数，VisitLambda 替换失败。将普通条件在组合时直接绑定空项目和假值，分离项目谓词和普通谓词。相同探测翻译成功。架构工程重建应用后，`dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore --no-dependencies -m:1` 通过，确认测试目录应用程序集与本次编译一致。
- `dotnet test test/Nexus.Architecture.Tests -m:1 -p:NuGetAudit=false` 通过 176/176。以 `dotnet test <工程> -m:1 -p:NuGetAudit=false -p:BuildProjectReferences=false` 执行 IAM 应用层测试 21/21 和框架 Nexus.Application.Tests 的 `FullyQualifiedName~Tests.Authorization` 6/6，无跳过。
- 在新容器重跑 `FullyQualifiedName~Current_membership_changes`，1/1 通过。初始仅 D，参与生产一并另有 2,000 条关系时为 A、D，商品 A 的成本 3000 可读取并命中缓存。改为参与生产二后，A 详情立即 404，列表与卡片均为 D、F。退出后只见 D，无法确认成员关系时整个请求为 403。
- 最小修复后重新运行 `FullyQualifiedName~Role_editor_can_share|FullyQualifiedName~Combined_contributions`，2/2 通过。汇总各轮，首轮 6 项通过，3 项失败均已复验通过。未重跑整套解决方案。

### IAM Admin

在应用目录执行 `corepack pnpm typecheck` 和 `corepack pnpm build`，均通过。执行 `corepack pnpm exec node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/role-features.test.mjs "$PWD"/tests/business-options.test.mjs "$PWD"/tests/product-fields.test.mjs`，专项 6/6 通过，无跳过。浏览器拦截管理接口，验证共享条件组、检索与游标翻页、仅提交项目引用与关系名、角色保存及字段可见性。服务端委派与执行由上述真实 HTTP 专项覆盖。

### 实施结果与差异

角色编辑支持「本人参与项目」「指定项目」和「指定工厂」。保存与执行均重新确认适用能力和有效引用，项目数据仅由所属模块查询。按现有宿主装配模型使用本地提供者契约，隔离商品示例以外没有注册业务提供者。当前只保存引用，编辑已有值时显示标识，重新检索显示有效名称。未增加跨宿主代理、数据迁移或生产业务服务。核对了变更目录、Markdown 相对链接与 `git diff --cached --check`。
