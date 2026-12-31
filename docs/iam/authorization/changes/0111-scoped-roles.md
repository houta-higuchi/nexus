# 0111 按组织分配角色

## 变更背景

按[获批范围](0002-implementation.md)实施[工单 11](../../../../.scratch/iam-authorization/issues/11-scoped-roles.md)，同一用户的多份任职需要独立分配角色，防止主管资格跨厂使用。

## 变更内容与范围

IAM 提供组织角色的授予、读取、撤销和组织选择。按来源分别限制有效范围，再按用途合并。IAM Admin 支持管理与查看。沿用全局分配，保留操作审计。

## 不涉及范围

不变更平台管理员保护，不新增岗位或到期调度，不执行商品查询，不切换存量授权，不操作真实业务库。

## 影响分析

新增 IAM PostgreSQL 组织角色分配表与迁移。成员关系结束须同时撤销相关分配，后续重新任职不恢复旧权。组织角色不得被旧全局入口当作无范围授权。不新增模块间依赖。

## 已确认测试边界

按[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与工单执行。

- T07 领域公开范围计算入口验证分配边界、按用途合并与选择收窄，不覆盖存储。
- T08 在隔离环境通过 IAM HTTP 与真实网关验证分配、切换、撤销和重新读取，不断言私有实现。
- T21 受影响工程构建、自动化测试、架构检查及前端类型检查。

## 最终实施结果

已接入[组织角色契约](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Roles/IScopedRoleAppService.cs)、[组织角色管理](../../../../apps/iam-admin/src/views/users/index.vue)和[我的权限](../../../../apps/iam-admin/src/views/my-permissions/index.vue)。管理接口同时校验用户、角色与组织权限，禁止自授及组织范围的系统管理员分配。组织角色独立存储，直接全局关系仍用于既有管理入口及最后管理员判断。

[迁移](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225054214_ScopedRoles.cs)新增 ScopedRoleAssignments 表。按用户、组织及角色对未撤销分配建立唯一索引。复用任职事务锁和版本，在任职结束时立即撤销绑定来源。改主组织不触碰独立分配。撤销记录保留授予时间、操作者、原因和撤销信息。安全审计返回用户、组织、分配和角色标识，省略自由填写的原因。回退须先备份该表，回退迁移将删除分配与撤销历史。

个人视图按登录身份读取有效分配和当前角色权限，按组织取交集后合并，选择非任职组织返回 409。组织选择只影响本次查看。领域计算区分功能、资源、操作和用途。具体商品行级执行另由后续工单实现。

### 验证记录

- T07 先验证缺失 RoleScope，再验证缺失角色组织范围和选择参数。分别补齐后，领域测试两轮通过 16/16 和 17/17。覆盖主管编辑隔离、跨用途隔离、独立来源、撤销、全局和选择收窄。
- T08 新组织角色路由首次测试返回 404。加入路由及持久化后，双身份接口测试通过，验证非法组织、重复分配、跨厂复用、主组织变更、撤销后保留独立授权、离任再加入与旧全局入口隔离。
- 浏览器首次测试找不到「组织角色」按钮。补齐管理和本人视图后，Chrome 经真实 HTTPS WebGateway 在隔离 PostgreSQL 和 Redis 上完成授予、选择、撤销和刷新。审计查询遗漏分配对象，补充了两个组织角色事件的展示白名单。
- 初始环境 Node 20 无法生成 Vben stub，切换到项目指定的 Node 24.19.0 后安装成功。SSO 与 File Admin 生产构建通过，供浏览器夹具使用。IAM Admin 生产构建和类型检查通过。
- 合入 `e204faf` 后，`aspnet-core/` 下执行 `DOTNET_PROCESSOR_COUNT=2 dotnet build Nexus.slnx --no-restore -m:1`，0 警告、0 错误。`dotnet test --no-build -m:1` 分别运行架构 158/158，IAM 领域 17/17、应用 20/20、EF 5/5。EF 工具 10.0.10 提示运行时为 10.0.11，未更改项目版本。
- `NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~ScopedRole|FullyQualifiedName~IntegrationTests.Organizations|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~RoleTests.Concurrent_membership'` 通过 10/10。涵盖 IAM 管理与用户双会话、真实网关、审计、组织、最后管理员并发、契约和装配。
- IAM Admin 测试首次 36/37，原有表头回归发现「角色」被改成「全局角色」。恢复原列名并将全局范围说明移到角色弹窗。
- 重新在 `apps/iam-admin/` 执行 `corepack pnpm test` 通过 37/37（Vite 开发服务输出一次 ResizeObserver 提示），`corepack pnpm typecheck` 和 `corepack pnpm build` 通过。
- 同步 `66eeae6` 及工单 03 版本机制后，`dotnet restore Nexus.slnx -m:1` 成功。通过 ABP 分布式事件总线的本地传输，先接收并清除任职事件，再以普通 HTTP 请求授予组织角色。首次只收到 RoleChanged，未收到用户授权变更。新增触发器复用 [授权版本迁移](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225053041_AuthorizationFreshness.cs) 的用户版本函数，在组织角色写入事务中更新用户版本及待发布事件。回退时触发器随表删除。
- 在 `66eeae6` 上以 `dotnet build --no-restore --no-dependencies -m:1` 分别重新构建 IAM EF 和集成测试工程，均为 0 警告、0 错误。`NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~ScopedRole'` 通过 2/2。授予及撤销各产生新的 UserAuthorizationChanged 事件，版本均严格递增。组织角色视图和审计经真实网关复验通过。
- 本工单验收通过，未扩大范围。全量解决方案测试由集成分支统一执行。
