# File 跨域单点登录

## 背景
工单 06（R02、R13）要求用户从 IAM 打开 File 时复用同一浏览器的统一会话。

## 内容与范围
接入 File Admin、SSO 图标、WebGateway 与 IAM 权限摘要。通过 Playwright 和公开 HTTP 入口检查跨站访问、无权拒绝、Cookie 与服务端票据隔离、受限操作和代理隔离。

## 不涉及范围
文件业务、角色管理、统一撤销、会话续期和门户功能。

## 影响分析
两个域名分别部署同一网关程序，使用独立客户端、前端资源目录与代理配置，共享 Redis。File 前端只调用本站公开 BFF 契约。

## 最终实施结果
[File Admin](../../../../apps/file-admin/README.MD) 改用同源授权码流程，登录后按 File.Workbench 显示详情按钮。[网关](../../../../aspnet-core/gateways/Nexus.WebGateway/README.md) 校验可信域名和本站 Origin，按客户端隔离 Data Protection、Redis 加密票据和代理配置。改变 Data Protection 应用名会令旧版 IAM 网关票据失效。认证中心复核访问令牌受众、角色授权，仅返回当前应用权限。File 用户无应用访问权时显示 403 及门户入口。仅有访问权时详情接口仍返回 403。

File 端按工单 05 的约定监听可信输入，最多每分钟报告一次活动。合入 05 后使用同源 /bff/activity。本站退出后前往认证中心根地址，统一撤销由 07 实施，门户内容与应用列表由 12 实施。

首次运行 File_gateway 测试得到 400，按部署站点绑定网关后同源匿名请求返回 401。新增会话契约断言初次因缺失 permissions 失败。随后在 aspnet-core 执行 `dotnet build Nexus.slnx` 零警告零错误，`dotnet test Nexus.slnx` 通过 4 项，浏览器项 2 项默认跳过。测试使用隔离 PostgreSQL、Redis 容器和随机端口。在 apps/iam-admin、apps/file-admin、apps/sso 各自根目录执行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm typecheck`、`corepack pnpm build` 均通过。检查各应用依赖、网关项目引用和文档相对链接，File 前端未引用 IAM 内部实现。

Chrome 验证使用随机 HTTPS 端口及开发证书。执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~DeepLinkTests --blame-hang-timeout 5m` 通过。File 首次验证到达工作台并加载详情后，链接断言匹配了按钮内部的文字节点，改为定位链接元素。复验发现本站退出后认证中心根地址返回 404，增加根路径的 SSO 静态页映射，重新构建通过。执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~FileSsoTests --blame-hang-timeout 5m` 通过。覆盖跨域免密访问、工作台、按钮权限、受限接口、无权 403、门户链接、Cookie 双向重放、代理隔离、本站退出与 File 登录图标。

合入 05（c630f3f）后保留两个 IAM 实例的测试时钟、共享密钥和独立的 File 站点配置。重新执行 IAM Admin 的 `corepack pnpm build` 和 `corepack pnpm typecheck` 均通过。在 aspnet-core 重新执行 `dotnet build Nexus.slnx` 零警告零错误，`NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --blame-hang-timeout 7m --logger "console;verbosity=normal"` 通过 7/7，无跳过。变更范围、相对链接和 `git diff --cached --check` 检查通过。代理隔离通过 File 不继承 IAM 目标来验证，未部署文件业务上游。
