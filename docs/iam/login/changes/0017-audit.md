# 0017 登录及操作审计

## 背景与内容
落实 R07、R12、R19，统一查询登录与操作安全记录，配置保留期限并清理过期记录。

## 范围
IAM 安全日志、管理接口、认证中心本人记录、IAM 管理端与个人中心页面及自动化验证。

## 不涉及范围
不改变登录策略、权限模型或业务模块边界。

## 影响分析
复用 ABP 安全日志及 IAM.Audit 权限。管理端按实时权限查询，个人中心限制本人且隐藏失败原因。通过 HTTP、Playwright 和安全日志查询验证权限、字段、脱敏及清理。

## 最终实施结果
- [IAM 管理端](../../../../apps/iam-admin/README.MD) 新增安全审计菜单与按请求 ID 查询、分页。独立校验最新访问权和审计授权。覆盖认证成功、失败、应用拒绝，以及现有会话、限流、锁定、密码、角色、应用和客户端事件。
- [SSO](../../../../apps/sso/README.MD) 个人中心仅按会话绑定的账号 ID 查询最近 20 次登录结果。历史匿名日志不按用户名回填，防止用户名复用造成跨账号读取。旧日志仍由管理员查询。
- [宿主配置](../../../../aspnet-core/README.md) 支持 Audit__RetentionDays，默认 90 天。启动和每日清理，限制为 Nexus 安全日志。离线日志缺失时间和关联 ID 时写入 UTC 时间和事件 ID。扩展字段仅允许已有角色、客户端和目标标识等业务字段，查询不返回完整扩展字典。无需迁移和新依赖。
- 先验证管理端与本人查询返回 404、清理方法缺失。验证中发现离线事件时间为 0001-01-01，导致未过期事件被删除，已在日志入库前补全。合入 09、16、14 后保留共享路由、在线设备及审计区块。预合入旧测试已停止。构建更新期间曾遇管理端等待超时和在线会话导航失败，重新构建后两项均已分别通过。
- 在 apps/sso 和 apps/iam-admin 使用 Node 24 分别执行 `corepack pnpm install`、`corepack pnpm typecheck`、`corepack pnpm build`，全部通过。初次使用系统 Node 20 时 IAM 安装缺少原生绑定，按应用要求切换后恢复。
- 在 aspnet-core 设置 DOTNET_PROCESSOR_COUNT=2，执行 `dotnet build Nexus.slnx` 零警告、零错误。ABP Identity 独立上下文写入测试发现初版未过滤扩展字段，改用 EF Core 拦截器后，安全记录持久化、撤权保留、默认 90 天和自定义 7 天清理均通过。
- 最终执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~AuditTests|FullyQualifiedName~AuthorizationTests|FullyQualifiedName~ProfileTests|FullyQualifiedName~OnlineBrowserTests'`，通过 7 项，无跳过。已核对链接、目录和变更范围，`git diff --cached --check` 通过。完整套件与其他事件来源由 17 号工单统一回归。
