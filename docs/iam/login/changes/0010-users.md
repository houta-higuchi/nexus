# 0010 用户管理

## 变更背景
落实 R08、R11 和 R16 的用户生命周期维护与最后管理员保护。

## 变更内容与范围
IAM API 宿主通过认证中心验证访问令牌与当前会话，按最新角色授权限制用户管理。IAM 模块处理分页、校验、软删除、启停、会话撤销和操作留痕。IAM Admin 提供管理界面。

## 不涉及范围
角色分配、重置密码、解锁、手动下线及其他模块。

## 影响分析
受保护请求依赖认证中心和 PostgreSQL。并发保护需串行检查有效管理员。新增唯一约束前应排查重复联系方式。通过 HTTP 接口、登录及刷新资格、审计查询验证行为。

## 最终实施结果
- 新增 [用户管理 API](../../../../aspnet-core/README.md) 和 [IAM 管理页面](../../../../apps/iam-admin/README.MD)。API 每次请求使用 HTTPS 向认证中心复核 IAM 访问凭据，再从当前角色授权检查 IAM.Users。页面使用 BFF 返回的 permissions 生成静态菜单和路由。
- PostgreSQL 为未删除用户的规范化用户名、规范化邮箱及手机号建立唯一索引。ABP 要求非空邮箱，缺省时用用户 ID 和保留域名生成内部地址，API 转回 null。部署前须先处理存量冲突。
- 停用和删除在同一事务内撤销统一会话，刷新时由 05 的权威会话检查拒绝旧授权。启用不撤回撤销记录。系统管理员保护使用 PostgreSQL 事务级咨询锁，候选替代管理员须启用、未删除且未处于锁定期。用户操作写入 Identity 安全日志。
- 集成测试分步复现缺少管理入口、并发手机号重复写入、重新启用后旧凭据恢复、软删除后列表仍可见等问题。已补上数据库约束、会话撤销及未删除条件。
- 合入 05 和 06 后，在 aspnet-core 执行 `dotnet build Nexus.slnx`，零警告、零错误。执行 `DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 dotnet test Nexus.slnx`，12 项全部通过，无跳过。新增 5 项 ABP 集成测试，覆盖真实认证中心、API、PostgreSQL、并发、两设备访问及刷新拒绝、软删除和安全日志。
- 在 apps/iam-admin 执行 `corepack pnpm install`、`corepack pnpm typecheck` 和 `corepack pnpm build` 均通过。apps/sso 安装及构建通过。未修改的 File 前端使用 06 同版本构建产物运行浏览器回归。
- 另用本地临时 Playwright 脚本 `node /private/tmp/ui08.cjs` 对 IAM 生产构建模拟 BFF 和 API 响应，验证新增、编辑、启停、删除及无权限路由。该补充检查与后端真实接口测试分开执行，未覆盖用户管理页面至真实网关的整条链路。
- `git diff --cached --check`、文档相对链接及目录检查通过。
