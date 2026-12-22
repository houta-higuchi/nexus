# 0006 管理员首次登录

## 背景
按 R11、R17 和已批准的 0003 落实管理员首次改密、TOTP 与恢复。

## 内容
在统一登录流程验证新密码、绑定与校验 TOTP，提供一次性恢复码及最后管理员离线恢复。

## 范围
IAM、AuthServer、DbMigrator、SSO，使用公开登录 HTTP 接口、浏览器和迁移程序入口验证，并通过安全日志查询验证脱敏。

## 不涉及范围
角色管理、限流策略、审计查询页面与其他模块。

## 影响分析
复用 Identity 密码、令牌存储与 IAM 会话撤销，恢复后旧会话不可继续使用。无新跨模块依赖。

## 最终实施结果
复用 Identity 密码验证器和验证器密钥、恢复码存储。内置常见弱密码和重复序列检查，不强制字符组合。绑定时显示一个随机 128 位恢复码，服务端只保存摘要。SSO 手动录入密钥，首次登录必须先改密，绑定和恢复均撤销旧会话。DbMigrator 离线恢复复用 08 管理员锁，执行权限由部署环境控制。详细步骤见[部署说明](../../../../aspnet-core/README.md)和[登录契约](../../../../aspnet-core/services/Nexus.AuthServer/README.md)。

HTTP 测试先复现空 409，随后发现 ABP 改密遇到弱密码会抛异常，改为先调用密码验证器。浏览器测试最初找不到新密码输入框。离线恢复测试最初因缺少命令重载无法编译。补齐后两个专项测试通过，覆盖长度边界、拒绝跳步和无效验证码、首次绑定、再次登录、恢复码重放、两台设备失效、错误目标拒绝、强制重绑和安全日志脱敏。

使用 Node 24（默认 Node 20 缺少原生依赖）在 apps/sso 执行 corepack pnpm install --frozen-lockfile、corepack pnpm typecheck、corepack pnpm build 均通过。浏览器测试所需 IAM 和 File 也在各自目录安装并构建。合入 08 后在 aspnet-core 执行 dotnet build Nexus.slnx 零警告零错误，NEXUS_BROWSER=1 dotnet test Nexus.slnx --logger "console;verbosity=normal" 通过 14/14。旧版本测试在合入 08 后中止，新版本会话测试在 Chrome 退出后驱动挂起，仅终止本工作树残留的驱动后测试正常退出。相对链接和 git diff --cached --check 通过。

合入 07 登出后保留两份 AuthServer 说明，在 apps/file-admin 重新执行 corepack pnpm build，在 aspnet-core 重新执行 dotnet build Nexus.slnx 和 NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~AdminLoginTests|FullyQualifiedName~AuthorizationTests|FullyQualifiedName~FileSsoTests|FullyQualifiedName~GatewayTests' --logger "console;verbosity=normal"。构建成功，受影响的 7 项测试全部通过，进程正常退出。
