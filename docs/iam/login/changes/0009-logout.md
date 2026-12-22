# 0009 统一登出

## 背景
工单 07（R13、R16）要求从 IAM 或 File 退出后当前浏览器的关联会话均不可用，其他设备保持登录。

## 内容与范围
通过 BFF 登出入口、认证中心、统一会话和网关票据实现撤销、登出审计和 OIDC 后通道清理。通过 Playwright 及公开 HTTP 接口验证双浏览器、双实例、CSRF、并发续期、故障和通知延迟与重复。

## 不涉及范围
其他设备强退、账号管理、文件业务、门户和数据库结构调整。

## 影响分析
沿用 PostgreSQL 行锁、OpenIddict 签名和 Redis。认证中心需能访问两个 HTTPS 网关。通知失败不回滚已提交的撤销。

## 最终实施结果
[网关](../../../../aspnet-core/gateways/Nexus.WebGateway/README.md)沿用 Origin 与 X-Nexus-CSRF 校验，向[认证中心](../../../../aspnet-core/services/Nexus.AuthServer/README.md)提交登出。统一会话在 PostgreSQL 行锁内撤销，写入 Logout 记录，提交后才通知关联客户端。OpenIddict 临时授权保存 sid，无需迁移。Redis 按客户端与 sid 删除对应票据。File 工作台按钮改为「退出所有应用」。未引入新模块依赖。

新增测试先复现服务端登出 405、匿名登出 200、后通道请求被浏览器 CSRF 检查拒绝和缓存离线异常。验证时发现签名库不支持匿名事件对象，改用字典。合入 08（cb63e0d）后验证通过。

- 在 apps/sso、apps/iam-admin、apps/file-admin 分别执行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm typecheck`、`corepack pnpm build`。合入 08 后重跑 IAM 构建和类型检查。
- 在 aspnet-core 设置 `DOTNET_PROCESSOR_COUNT=2`，执行 `dotnet build Nexus.slnx` 零警告零错误，`dotnet test Nexus.slnx` 通过 10 项，默认跳过浏览器 3 项。使用 Testcontainers 隔离 PostgreSQL、Redis。验证刷新被拒、登出日志、CSRF、通知送达时服务端已经拒绝访问、故障返回 503。
- 执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~FileSsoTests --blame-hang-timeout 7m --logger "console;verbosity=normal"` 通过 1 项，`NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~DeepLinkTests|FullyQualifiedName~SessionTests' --blame-hang-timeout 10m --logger "console;verbosity=normal"` 通过 2 项。覆盖两个浏览器、两个 IAM 网关实例、IAM 与 File 双向退出、并发续期、其他设备隔离、Redis 停机。捕获真实签名通知后通过 HTTPS 延迟重放，验证错误受众、签名破坏和重复通知。深链测试中认证中心不信任本机网关开发证书，直接通知失败，登出仍生效。未在生产证书链上验证直连投递。
- 检查变更范围、相对链接、目录和 `git diff --cached --check`。
