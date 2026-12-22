# 0016 在线设备与强制下线

## 变更背景
落实 R07、R08、R12、R16 及工单 14。

## 变更内容与范围
个人中心按统一会话退出其他设备，IAM 管理端查询在线会话并按用户强制下线，记录安全审计。

## 不涉及范围
登录历史页面、密码策略、客户端配置和其他业务模块。

## 影响分析
沿用 PostgreSQL 统一会话撤销与事务锁，无新模块依赖。通过 Playwright 验证双浏览器隔离，通过真实 HTTP、数据库及跨实例刷新验证授权、撤销与审计。

## 最终实施结果
- SessionDevice 迁移为统一会话新增可空 Device。仅存浏览器与平台分类，不存原始请求头。旧会话仍有效，显示未知设备。设备列表按 20 条分页，过滤过期及已撤销会话。
- [个人中心](../../../../apps/sso/README.MD) 通过本人 Cookie 与防伪令牌退出指定的其他设备。提交撤销后发送后通道通知。管理员按 IAM.Sessions 查询，按 IAM.Users 强制下线。管理员全量下线沿用禁用账号时的服务端会话撤销路径，各网关在下次请求时失效，刷新时也必须通过该会话检查。详见 [IAM 接口](../../../../aspnet-core/README.md)。
- 先以未接入的设备与管理接口复现 404，Playwright 在旧版后台等待在线会话菜单超时。初次使用工单 12 的构建复现缺失行为。默认 Node 20 安装后执行构建或 stub 失败，改用 Node 24.19.0，在 apps/sso 及 apps/iam-admin 各自执行 corepack pnpm install --frozen-lockfile、corepack pnpm typecheck、corepack pnpm build，全部通过。
- 合入 230b5ab，保留工单 09 的用户管理及登录保护。aspnet-core 设置 DOTNET_PROCESSOR_COUNT=2 与 NEXUS_BROWSER=1，执行 dotnet build Nexus.slnx 零警告零错误。执行 `dotnet test Nexus.slnx --no-build --filter FullyQualifiedName~AdminDevices` 通过 1 项，验证独立权限、匿名及越权拒绝、不同操作者与目标、审计、跨认证实例刷新与全量撤销并发、下次访问及刷新失效。
- 执行 `dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~OnlineBrowserTests|FullyQualifiedName~DevicesTests.Only_other'` 通过 2 项，验证两浏览器归属隔离、防伪、当前会话保留、后台查询和强制下线。Chrome 退出后本工作树一个 Playwright 驱动滞留，终止该驱动后测试进程正常退出。全量回归由工单 17 统一执行。
- 已检查文档目录、相对链接、模块范围与 git diff --cached --check。
