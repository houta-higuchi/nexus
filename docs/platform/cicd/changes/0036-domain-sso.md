# 0036 正式域名隔离登录与统一退出

## 变更背景

按[确认规格](0030-domain-spec.md)、[隔离范围](0033-domain-integration.md)和 [#303](https://github.com/houta-higuchi/nexus/issues/303)，验证 [#302 的入口](0035-domain-entry.md)接入真实业务后的行为。

## 变更内容

构建三站和六个服务，在一次性隔离环境预置合成账号、登记和持久目录。经受控 IAM 入口切换已有登记，复验登录、权限与双向退出。

## 变更范围

部署专项、工程登记及当前文档。Integration Test 从浏览器及 HTTPS 观察发现文档、登记回读、深链、免登、拒绝、退出回访及旧会话。Static Analysis 对比应用入口、可信来源、授权清单和实际路由，不能代替运行验证。Build Verification 验证专项依赖的制品。

## 不涉及范围

不访问云接入表，不修改真实 DNS、服务器、证书、身份、登记或数据，不推送、部署、执行公网验收或扩展权限。文件字节与恢复另由 #304、#307 验证。

## 影响分析

只在本轮新建的空库初始化一次。沿用 IAM 管理权限、网关及目标服务鉴权。保留账号、客户端身份、密钥、作用域、应用关联和角色。仅专用合成用户用于撤权验证。不新增业务入口、清单或运行依赖。

## 最终实施结果

2026-12-27 22:29（上海时间），在 `45831edf` 加本次改动的工作树中，#303 隔离验收通过。公网交付仍为 BLOCKED。本次按下述阶段复验，未把中途超时记为通过，也未在真实服务器上切换。

### Build Verification

本次使用 macOS Intel、OpenSSL 3、Node.js 24.19.0、Playwright Core 1.56.1 和 Firefox 142.0.1（1495），以及本机已有的 Docker、.NET 10、PostgreSQL 16、Redis 7 和 Nginx。独立制品准备命令见[部署说明](../../../../deploy/README.md#正式域名隔离登录)。

- SSO 在本工作树重新构建。IAM 和 File 管理站复用 8830a4e0 对应的本地 dist，已比对应用源码和锁文件无差异。
- 认证服务、网关与 DbMigrator 使用 8830a4e0 对应的本地 Debug 输出，File API 和 Worker 使用 6c0e0739 对应的本地 Debug 输出。已比对后端源码，核对 Nexus 程序集的版本与运行时文件。IAM API Host 在本工作树引用上述一致版本的依赖编译，关闭分析器，0 错误、0 警告。本次未完成完整解决方案的 Release 重建。

### Integration Test

所有资源只用于本地一次性演练。测试网络与端口随机分配，PostgreSQL、Redis 及内部 API 不映射到主机。首次准备时受 Docker 本地磁盘余量限制，File 迁移连接失败，在原 PostgreSQL 正常停机后将同一数据目录复制到隔离 tmpfs 继续使用。IAM 库保留首次初始化结果，未重新播种。专项脚本从新建空库起直接使用 tmpfs。

2026-12-27（上海时间）主机重启后使用新的独立样本，保留其他测试资源。21:52 开始，双库均在一次性 tmpfs 中完成初始化。真实 Firefox 的私有发现文档、首次登录强制改密、IAM 完整深链与 File 免登、工作台鉴权通过。首次 GET 用户列表时，IAM 路由目录冷启动耗时 20.19 秒，超出网关 10 秒时限，返回 503。保留同一数据库和已完成的改密，用当前密码重新登录。管理员登录后增加只读就绪检查，前两次请求 503，随后恢复 200，正式用户列表查询 200。保留网关时限，不重试业务断言或写操作。

私有阶段发现 File 资源管理器后台查询曾有两次 504。文件 API 的首次目录与文件列表均为 200，另一次在上游请求中断后记录 500。#303 单独核对工作台和权限，不把页面标题作为文件列表或传输验证。有关文件操作以 #304 为准。

| 阶段与预期 | 实际结果 |
| --- | --- |
| 私有入口保留原应用、客户端和管理员授权 | IAM 和 File 应用、iam-web 和 file-web 客户端各两条登记。管理员经管理 API 修改两个 Home 和对应的 callback、logout，四次 PUT 均为 204，逐次和成组 GET 回读一致，审计出现两站 ApplicationUpdated、ClientUpdated，未出现 ClientSecretRotated |
| 切换后只使用隔离网络，校验证书链、主机名和颁发者 | 使用同一数据库、Redis、客户端密钥、签名、加密及数据保护密钥，重启服务和入口。Firefox 验证发现文档的 Issuer 为 `https://sso.nekopang.site/`，授权和令牌端点一致。两个网关各自登录跳转 302，SSO 两个图标 GET 200，未知图标及图标 POST 403 |
| 既有账号从 IAM 深链登录并免登 File | 登录后完整返回 `#/workspace?view=recent#activity`，应用列表中的 File 地址与登记一致，直接打开后无需再次登录，工作台 200。回读管理员 ID、系统管理员角色、两站权限集合、应用及客户端登记均符合预期，作用域仍为 `openid offline_access` |
| 拒绝外部导航、旧回调和无权操作 | 外站 returnUrl 及旧 IAM 客户端回调均为 400，缺少 CSRF 头的写入 403。仅有 IAM.Access 的用户前往 File 收到 403，未得到 File 会话，尝试更新应用登记 403。两次写入拒绝后均回读原登记 |
| File 发起退出，两个应用会话均失效 | 22:27 复测。两枚应用 Cookie 各限本站，Secure、HttpOnly、SameSite=Lax、Path=/。原站 200，跨站 401。退出后浏览器两站和原票据独立 HTTPS 复检均为 401。入口记录两条 POST /bff/backchannel-logout，IAM 和 File 各一条 200 |
| 受限账号撤权和 IAM 发起退出 | 22:29，重新登录并完整复验上述拒绝流程。专用用户撤权前 /bff/user 为 200，管理员移除其角色 204，下一次 /bff/user 为 403，角色回读为空。审计含 File 的 AccessDenied（拒绝）和 UserRolesChanged。管理员从 IAM 退出，两个应用原站、跨站、退出后浏览器及旧会话结果均与 File 发起时一致。入口累计四次回访，IAM 和 File 各两条 200 |

首次用 Firefox 直接导航到外站返回地址拒绝页，已收到 400，但空响应中断导航。改在对应站点使用同源 fetch，禁用自动跳转后复测。另一次管理员读取受限用户时，授权决策耗时 10.43 秒，返回 503，尚未执行撤权。保留原库，先验证 File 发起退出，再重新登录执行完整 IAM 场景。专项默认顺序为 IAM 在前，按阶段核对累计回访数，流程互不依赖。正式域名第一次进入资源管理器时，两项后台查询在中断后显示 500，后续重进两项均恢复 200。

### Static Analysis

目标为 #302 的 `925b4cc0`，对比 `8830a4e0` 的 apps 和 aspnet-core 无变更。[入口](../../../../deploy/domain_entry.py)仍以 B 上三条固定 HTTPS 回源为边界。内网容器不映射 API、数据库或缓存端口。与[私有入口](../../../../deploy/cloud_apps.py)相比，变更的是 Home、Issuer、回调、登出地址、容器别名与浏览器信任链。正式名称不含私有端口。合入 #306 后在 45831edf 上检查部署清单 550 项，本次新增的 Python 和 CJS 均为 test，无服务关联。

| 方法和入口 | 主体与原有检查 |
| --- | --- |
| GET /bff/login、GET /connect/authorize、POST /auth/login、GET /bff/callback、POST /connect/token | 授权码及 PKCE，保留各客户端凭据、精确回调、来源和登录上下文。公开部分仅用于建立登录，发现文档和 JWKS 提供颁发者与验证信息 |
| GET /bff/user、GET /bff/user/apps、GET /bff/user/workbench、GET /auth/session | [BFF](../../../../aspnet-core/framework/src/Nexus.Bff/Endpoints/BffEndpoints.cs)复核当前用户和应用。File 站点沿用 File.Access 和 File.Workbench，未切换 File.Cutover。[File API](../../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Filters/FileSessionFilter.cs)独立向 Issuer 复核 File 会话 |
| GET /api/iam/users、GET /api/iam/audit | IAM.User.List 依赖 IAM.Users，限定 User.View 的行、筛选和返回字段。IAM.Audit.List 依赖 IAM.Audit |
| GET /api/iam/applications、PUT /api/iam/applications/{code}、GET /api/iam/clients、PUT /api/iam/clients/{id} | [登记契约](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Registration/IRegistrationAppService.cs)的 IAM.Application.List、IAM.Application.Update 与 IAM.Client.List、IAM.Client.Update 分别要求 IAM.Applications 和 IAM.Clients。无轮换、清单发布或角色扩权 |
| POST /api/iam/users、POST /api/iam/roles、PUT /api/iam/users/{id}/roles | 仅隔离基线创建受限用户及 IAM.Access 角色，随后撤销该用户的角色。IAM.User.Create 要求 IAM.Users，IAM.Role.Create 要求 IAM.Roles，IAM.User.AssignRoles 两者都要求 |
| POST /bff/logout、POST /auth/session、POST /bff/backchannel-logout | 本站来源、防伪、用户令牌受众与 sid。认证中心按已登记回调推导回访目标，两站验证退出令牌 |

IAM 管理网关通过内网 GET /authorization/v1/applications/IAM/routes 和 POST /authorization/v1/decisions 预判。按[实际路由与契约](../../../../aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Controllers/Authorization/AdminRoutes.cs)映射，[目标服务](../../../../aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Filters/AdminFilter.cs)与应用契约独立复核。缺防伪头由网关直接拒绝，未断言应用审计。受限用户尝试写登记时，IAM 决策请求返回 403。File 准入拒绝按业务审计核对。当前源码需要 IAM__GatewayCredential 与 Authorization__Gateway__Sha256，现有私有装配未显式配置。隔离专项生成配对值，不替现网作出判断。前置条件未核对前不可按本次演练开放。

Python 编译、Node 语法、mypy 48 个源文件、部署回归 107 项和当前文档 64 处相对链接检查通过。

### 入口差异

真实登录页从 /auth/context 获取默认 /icons/IAM.svg 或 /icons/File.svg。已构建的 SSO 仅含这两个图标。#302 的 Nginx 规则在 HTTPS 下对前者返回 403，无法通过统一登录深链用例的图标检查。本次范围补充这两个固定公开静态资源的 GET 和 HEAD 回源，不开放任意文件名、其他目录、写入或额外授权。

### 合并后复检

将 #305 的 `8d14549b` 合入本分支，保留续签与登录双方的工程登记和部署说明。对比本专项提交 `e59990b4`，传给隔离入口的 `render("isolated")` 配置逐字节一致。SSH 和换证不属于本次登录验收。一次本地文档检查辅助脚本使用了 .py 扩展名，清单按预期拒绝未登记入口。移除该辅助入口后，计划列出 552 项，两个登录测试均无关联服务。Node 语法、mypy 50 个源文件、三份文档 69 处相对链接、部署测试 107 项（178.098 秒）通过。
