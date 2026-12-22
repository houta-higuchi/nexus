# 门户与应用切换

## 背景
R02、R03、R04、R13 要求用户能从统一入口发现和切换应用。

## 内容与范围
在 SSO 提供应用搜索与新标签入口，在两个管理端顶部提供切换、全部应用与头像入口，使用 Playwright 验证。

## 不涉及范围
个人资料编辑、应用注册和授权规则变更。

## 影响分析
沿用统一会话与现有授权数据，无数据库变更。应用入口以登记地址为准。

## 最终实施结果
门户通过统一会话查询当前可访问的应用，支持按名称筛选、新标签打开与空状态。两个管理端每次展开切换菜单时通过本站网关查询当前授权，头像经 /bff/profile 转到 SSO 的 /profile。个人中心页面由工单 13 提供。IAM 票据仍有效但失去应用授权时也提供 403 返回入口。

使用 Node 24，在三个应用根目录分别执行 `corepack pnpm install --frozen-lockfile`。首次运行 PortalTests 时，直接登录返回根路径但未找到“全部应用”。首轮测试期间临时使用工单 11 的管理端构建产物并由本工作树构建覆盖。首次浏览器断言失败后 Chrome 已退出，终止了滞留的本测试 Playwright 驱动。接入门户后搜索、动态 Desk、停用过滤和新标签验证通过，测试在 IAM 顶部等待“切换应用”超时，随后接入两端菜单。

三个应用分别运行 `corepack pnpm build` 和 `corepack pnpm typecheck` 均通过。后端在 aspnet-core 设置 DOTNET_PROCESSOR_COUNT=2，`dotnet build Nexus.slnx` 零警告零错误。使用独立 PostgreSQL、Redis 容器、随机端口和 Chrome，执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~PortalTests|FullyQualifiedName~FileSsoTests'` 通过 2 项。验证直接登录、门户搜索、动态应用、空门户、过滤停用及无权应用、新标签、IAM 到 File 切换、两端头像入口、全部应用、撤权与无权页面返回。门户与切换只读取公开 API，无跨模块实现依赖。

默认执行 `dotnet test Nexus.slnx` 通过 24 项，默认跳过 7 项浏览器用例，其中受影响的两项已单独开启并通过。检查变更目录、本地文档链接与 `git diff --cached --check` 均通过。

合入工单 13（823cc3b），保留 SSO 和 AuthServer 的两份说明，新增点击 IAM 头像进入个人资料页面的验证。重新运行 SSO 类型检查与构建、后端构建通过。开启浏览器测试并过滤 PortalTests、FileSsoTests、ProfileTests，首次通过 3 项，改密测试在等待登录表单时超时，清理本次测试已退出浏览器遗留的 Playwright 驱动。执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~PortalTests|FullyQualifiedName~FileSsoTests|FullyQualifiedName~ProfileTests' --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false` 复验通过 4 项，无跳过。
