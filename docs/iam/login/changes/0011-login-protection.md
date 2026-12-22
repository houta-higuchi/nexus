# 0011 登录保护与账号恢复

## 变更背景
落实 R08、R17、R18，保护密码登录，允许授权管理员恢复账号。

## 变更内容与范围
认证中心按来源和账号限制失败尝试。用户管理接口和页面提供解锁、重置密码。SSO 提供忘记密码指引。通过公开登录、用户管理、审计和密码规则验证。

## 不涉及范围
自助找回、修改 MFA 流程、审计查询页面、其他业务模块。

## 影响分析
沿用 Identity 用户字段和安全日志，重置撤销会话，复用首次改密流程。

## 最终实施结果
- 复用已有的 SSO 忘记密码提示、统一 401 提示、首次改密、密码规则、MFA 和 PasswordChanged 日志。IAM.Users 管理员在[用户管理](../../../../apps/iam-admin/README.MD)查看锁定、解锁和重置密码。[恢复接口](../../../../aspnet-core/README.md)重置时撤销全部会话，保留 MFA 和锁定状态，需另行解锁。校验失败沿用管理接口的事务回滚。
- 复用 Identity 锁定字段和安全日志，无迁移。按规范化用户名获取 PostgreSQL 事务级咨询锁，保证多实例登录计数串行。连续 5 次密码或验证码错误锁定 15 分钟，正确完成认证后清零。账号不存在、密码错误、锁定、禁用及限流统一返回空正文 401。
- 规格未指定每分钟请求量，选用[认证中心](../../../../aspnet-core/services/Nexus.AuthServer/README.md)单实例固定窗口，每账号 15 次，每来源 30 次。实例重启会重置窗口，数据库锁定状态仍生效。代理部署需保留远端地址。
- 首轮集成测试复现锁定期内登录和超来源配额仍返回 200，重置接口缺失返回 404。新增测试覆盖到期边界、账号大小写、成功清零、并发错误、失败原因、审计脱敏、手动解锁、无权重置、首次强制改密和真实网关浏览器重置。合入 13 后复用其密码边界单元测试，删除本分支重复的 4 个参数用例。
- 在 apps/iam-admin 运行 `corepack pnpm install`、`corepack pnpm typecheck`、`corepack pnpm build` 均通过。合入 11 后重新检查类型和构建。未修改 SSO 和 File 前端，分别使用 13 和 04 同版本构建产物。
- 旧版回归因同步集成分支中止。合入 11 后 39 项通过。合入 13 后保留认证中心 README 双方新增内容，在 aspnet-core 设置 `DOTNET_PROCESSOR_COUNT=2` 执行 `dotnet build Nexus.slnx`，零警告、零错误。执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx`，38 项全部通过，无跳过。检查文档目录、相对链接和 `git diff --cached --check` 均通过。
- 合并 12（bfec209）后保留 IAM Admin README 的门户与恢复说明。使用该版本 SSO 与 File 构建产物，在 apps/iam-admin 重新执行 `corepack pnpm typecheck` 和 `corepack pnpm build`，均通过。后端 `dotnet build Nexus.slnx` 零警告、零错误，`NEXUS_BROWSER=1 dotnet test Nexus.slnx --filter 'FullyQualifiedName~ProtectionTests|FullyQualifiedName~LoginPolicyTests|FullyQualifiedName~RecoveryBrowserTests|FullyQualifiedName~FileSsoTests|FullyQualifiedName~PortalTests|FullyQualifiedName~PasswordPolicyTests'` 复核登录保护、恢复和门户交互，8 项全部通过，无跳过。
