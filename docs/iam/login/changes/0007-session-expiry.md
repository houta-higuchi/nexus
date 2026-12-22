# 05 统一会话期限与续期

## 变更背景
按 R14、R15 和已批准的 0003，统一认证与网关都须服从权威会话期限。

## 变更内容与范围
IAM PostgreSQL 会话迁移、AuthServer 登录和授权验证、BFF 自动续期与主动活动标记、集成测试和当前文档。

## 不涉及范围
登出通知、管理员管理操作、门户、其他模块内部实现。

## 影响分析
部署前执行新增迁移。旧会话须重新登录。受保护请求增加数据库访问，故障时不放行。

## 最终实施结果
新增 UnifiedSessions 迁移。使用 EF 工具 10.0.10 生成，运行时 10.0.11。仅新增会话表及用户和结束时间索引。[AuthServer](../../../../aspnet-core/services/Nexus.AuthServer/README.md) 登录时创建统一会话，在同一数据库事务中锁定会话并核验有效期。撤销按用户和可选会话范围执行，已结束的会话不能再次兑换授权。首次检测到到期时记录 SessionExpired。主动到期扫描不在本工单范围内。

[WebGateway](../../../../aspnet-core/gateways/Nexus.WebGateway/README.md) 在受保护请求到来时自动续期。Redis 租约协调同一加密票据的刷新，写回前核验旧票据及租约，不能用缓存代替权威状态检查。IAM 页面仅收到可信按键或指针按下时请求活动入口，每分钟至多一次。浏览器不持久保存会话 Cookie。File 入口由工单 06 接入。

原授权测试假设空闲近 8 小时仍可刷新，按 R15 改成分别验证空闲期限与持续活动的上限。首次运行空闲 30 分钟后仍返回 200，修复后返回 400，重新授权转至登录页且仅写一次审计。持续活动满 8 小时前一秒可续期，新换到的刷新令牌到达上限仍会被拒绝。双网关首次使用不同测试密钥出现 401，调整为同一组实例共享临时密钥，生产配置不变。验证并发续期、用户操作、双实例到期拒绝和重新认证。单独运行浏览器测试时 Chrome 退出后驱动挂起，终止该测试驱动后报告 1/1。

在 apps/iam-admin 执行 corepack pnpm install --frozen-lockfile、corepack pnpm typecheck 和 corepack pnpm build 均通过。为浏览器测试在 apps/sso 安装并构建。在 aspnet-core 执行 dotnet build Nexus.slnx 零警告零错误。完整执行 NEXUS_BROWSER=1 dotnet test Nexus.slnx，5/5 通过，无跳过，耗时 2 分 41 秒，正常退出。相对链接检查及 git diff --cached --check 通过。
