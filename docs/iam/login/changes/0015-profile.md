# 0015 个人资料与改密

## 变更背景
落实 R07、R16、R17，用户可维护本人资料，改密保留当前统一会话。

## 变更内容与范围
SSO 个人中心、认证中心同源接口、IAM 资料和密码处理、安全日志及自动化测试。

## 不涉及范围
门户导航、设备列表、登录记录、管理员操作或策略调整。

## 影响分析
复用资料唯一约束、密码策略和统一会话撤销。仅凭登录 Cookie 确定本人，写操作校验防伪令牌。通过 Playwright 验证资料表单与改密，通过真实 HTTP、PostgreSQL 及审计记录验证归属、边界、会话与脱敏。

## 最终实施结果
- [SSO 个人中心](../../../../apps/sso/README.MD) 使用 /profile 独立页面。[认证中心接口](../../../../aspnet-core/services/Nexus.AuthServer/README.md#个人中心) 从登录会话获取本人，拒绝额外身份字段。资料沿用用户管理校验，未填写邮箱对外返回 null。改密校验原密码与已有密码策略，保留当前 sid 并撤销其余会话。资料和密码操作分别记录 ProfileUpdated 和 PasswordChanged。无新模块依赖或数据库迁移。
- Playwright 首次访问资料及改密接口均复现 404。资料专项测试随后通过。改密测试在错误密码时发现 500，保留操作者会话声明并在改密前校验原密码与新密码后，双浏览器专项测试通过。覆盖 14、15、128、129 字符、常见弱密码、错误原密码、防伪校验、原会话继续访问和刷新、其他会话失效及审计脱敏。
- 在 apps/sso 执行 `corepack pnpm install`、`corepack pnpm typecheck`、`corepack pnpm build` 均通过。浏览器回归复用未改动的 IAM 和 File 前端构建产物，IAM 从工单 08 更新到 10。合入 10 和修复错误密码处理时分别停止旧版本回归。
- File 回归发现早期构建缺少退出按钮，停止旧版回归。合入 11 后，改用同版本 IAM 和 File 构建。在 aspnet-core 设置 `DOTNET_PROCESSOR_COUNT=2`，执行 `dotnet build Nexus.slnx` 零警告、零错误。执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx` 通过 32 项，失败 1 项，无跳过。新增的资料和改密集成测试、密码策略单元测试及 File 回归均通过。
- 唯一失败的 RegistrationBrowserTests 在弹窗切换时匹配两个关闭按钮。未修改该测试，执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~RegistrationBrowserTests` 复测通过，已通知协调者后续处理定位稳定性。
- 已核对文档链接、功能目录、变更范围，`git diff --cached --check` 通过。
