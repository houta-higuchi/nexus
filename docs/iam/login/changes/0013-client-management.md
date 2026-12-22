# 应用与客户端管理

## 背景
R06、R10 需要管理员在运行时登记多个 BFF 客户端。

## 内容与范围
IAM 管理界面及 API、OpenIddict 客户端配置、应用图标、认证状态检查与网关接入测试。

## 不涉及范围
角色分配、可视化路由管理与文件业务。

## 影响分析
沿用 IAM 库及现有权限。注册标识固定，凭据更换需同步更新网关配置。应用停用影响所属全部客户端。

## 最终实施结果
已实施。应用与客户端分别受 IAM.Applications 和 IAM.Clients 控制。应用图标可选，原有记录保留图标回退。迁移增加可空 Icon 和 ClientId 唯一索引，迁移前检查重复值并备份。按现有 BFF 固定 HTTPS 登录与登出回调路径及 openid offline_access。客户端新增和轮换单次返回随机密钥，OpenIddict 管理凭据，配置审计只记目标和状态。禁用进程内 OpenIddict 实体缓存，使不同进程读取最新凭据和启停状态。网关接受受控 Site 与可选 ClientId，继续校验域名和端口。未增加跨模块依赖。

验证记录如下。

- 工单 03 已合入。先运行 RegistrationTests，管理和轮换路径未实现时返回 404。实现后运行 `dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~RegistrationTests`，4 项通过，覆盖授权、唯一性、归属与回调、Scope、单次密钥、轮换、审计、停用、未知域名。使用隔离的 PostgreSQL 与 Redis 容器。
- 在 apps/iam-admin 执行 `corepack pnpm install`，确认 Vben stub，执行 `corepack pnpm typecheck` 和 `corepack pnpm build`，均通过。浏览器测试所需的 File 和 SSO 构建产物复用相同源码的 10 与 04 工作树，未纳入提交。
- 合入 04 后 19 项通过。再合入 10 的角色管理，保留双方 README 内容。复跑 IAM 管理端类型检查与构建，增加 Playwright 实际登记应用、创建客户端、关闭弹窗并刷新后密钥不可见的用例。aspnet-core 下设置 DOTNET_PROCESSOR_COUNT=2，`dotnet build Nexus.slnx` 零警告零错误，`NEXUS_BROWSER=1 dotnet test Nexus.slnx` 30 项通过，无跳过。
- 检查工作树范围、变更目录及本地链接，`git diff --cached --check` 通过。
