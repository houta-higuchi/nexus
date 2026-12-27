# 文件平台前端应用

Vue 3、TypeScript、Vben Admin v5 和 Ant Design Vue。使用 Node 24 与 pnpm 10.33.4，在本目录执行以下命令。

```sh
corepack pnpm install --frozen-lockfile
corepack pnpm typecheck
corepack pnpm build
```

按 [WebGateway 说明](../../aspnet-core/gateways/src/Nexus.WebGateway/README.md) 将 dist 部署到 File 站点。可单独执行 `corepack pnpm dev` 调试 5667 端口的资源，登录依赖同源 HTTPS 网关。Vben 副本维护见 [VENDOR.md](vendor/vben/VENDOR.md)。

File.Access 允许进入文件资源管理器、工作台和查看用户信息。File.Workbench 额外开放“查看工作台详情”，服务端独立检查角色权限。顶部“切换应用”列出已授权且启用的应用，“全部应用”返回统一门户，点击头像进入统一个人中心。资源管理器位于 `/#/explorer`，工作台继续使用 `/#/workspace`。File 网关配置 `Site=File` 和 `File__Api` 指向已迁移的 [File API](../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md) HTTPS 源。浏览器通过同源 `/api/file/` 调用，修改请求带防伪头。未配置 API 时可从右上角进入工作台。

进入资源管理器先尝试按登录用户恢复上次目录。点击「文件目录」管理根级文件夹。地址栏输入绝对虚拟路径，保留目录名中的 %2F 等转义。右键选择添加到其他目录、复制或剪切后，在目标目录粘贴。拖动到文件夹时，目录内移动手动来源，扁平视图添加关联。自动归档来源由规则维护。文件回收和目录删除的语义见[管理契约](../../docs/file/organization/openapi.yaml)。

## 搜索和批量操作

在地址栏旁输入关键词或扫码后回车。可按 `工单:WO/2026/001` 精确查找。高级筛选支持多个扩展名、字节区间、本地时间和标签组合。每行一个普通标签名或分类与子标签值。选择目录后默认在子树内查找，可切换范围，点清除返回原视图。

在命令栏打开批量操作，核对已选文件、当前页或全部匹配范围。目录填写完整虚拟路径。后台修改依赖 [Worker](../../aspnet-core/services/src/Nexus.File.Worker/README.md) 的 BatchFiles 组。批量下载请允许浏览器连续下载多个文件，按浏览器下载记录核对结果。回收站可恢复当前页或全部已删除文件。筛选口径和任务处理范围见[页面设计](../../docs/file/explorer/design.md)。

## 文件传输

在资源管理器点击「上传」，可选择多个文件或整个文件夹。每行填写一个统一标签，例如 `生产文件` 或 `条码:Ab/123`。单选现有文件后点「追加版本」。上传与批量操作按第一个半角冒号分隔标签，去除一级名称两端空白，保留子标签原值。分片上传支持暂停和继续，创建会话时提交浏览器提供的 MIME 类型。普通上传一次提交，受网关请求大小限制。大文件请使用默认分片续传。

[传输列表](../../docs/file/explorer/design.md#浏览器上传与恢复)位于 `/#/transfers`。在同一浏览器登录原账号后重新打开列表，按提示重选原文件。清理浏览器站点数据会丢失本地记录。已合并的文件无需重选正文，可修正标签、目标目录或基础版本后重试。若同步合并中断且租约失效，列表会提示重试。点击重试后服务端先核对完整对象，再按需合并已有分片。启用异步完成的站点需运行 [Worker](../../aspnet-core/services/src/Nexus.File.Worker/README.md) 的上传合并组。

## 管理页面

[管理操作说明](../../docs/file/explorer/design.md#管理操作)介绍各页面和异常处理方式。使用原有 File 应用登录，后台任务由 [Worker](../../aspnet-core/services/src/Nexus.File.Worker/README.md) 处理。

| 菜单 | 页面与路径 |
| --- | --- |
| 归档管理 | 标签管理 `/#/tags`、目录配置 `/#/rules`、归档异常 `/#/exceptions` |
| 存储管理 | 存储配置 `/#/storages`、存储统计 `/#/statistics` |
| 系统管理 | 指定版本许可 `/#/version-grants`、后台任务 `/#/tasks`、文件操作日志 `/#/operations` |

存储实例需先在 API 和 Worker 配置相同的[位置别名和保护密钥](../../aspnet-core/modules/file/src/Nexus.File.Storage/README.md#多实例管理)。S3 编辑留空保留原凭据。默认实例排空、只读或停用时新上传将被拒绝。

[管理页面测试](tests/management.test.mjs)通过同源 HTTP 拦截验证七个页面，设置 FILE_ADMIN_SCREENSHOT 为可写 PNG 绝对路径可保存后台任务示例。

### 指定版本许可

[指定版本许可](src/views/version-grants/index.vue)仅在 File 站点的 `/bff/user` 返回 `File.VersionGrant.List` 或 `File.VersionGrant.Sources` 操作时开放。服务端需按[隔离部署说明](../../docs/file/authorization/version-grants.md)发布并启用相关操作，配置管理员可管的版本和用途，授予相应功能、数据与字段权限。

1. 打开「系统管理 → 指定版本许可」，输入文件 UUID 和版本 UUID，点击「查询许可」。结果卡片标明本次查询的文件和版本。修改输入后需要再次查询才会切换目标。刷新时用当前浏览器历史记录中的两个 UUID 重新查询，重置会清除这两个值。
2. 服务端允许新增时点击「授予许可」，填写 IAM 角色 UUID。默认按指定组织授权，必须填写授权组织 UUID。只有显式选择「全局」时才提交空组织。在线预览、原件下载、AI 问答、AI 索引各自独立，索引仅限全局分配的专用机器角色。
3. 点击有撤回权限的记录旁的「撤回许可」，核对组织、角色、版本及用途后确认。其他许可仍可能有效。写入后自动重查，刷新失败时「重试读取」只重查许可。

列表只展示当前可管理的记录，不查询角色目录或文件内容。操作按钮依据服务端的 `canCreate`、`allowedActions` 与每行 `canRevoke` 展示。提交时服务端重新核权。

### 整个文件授权和余权查询

在「指定版本许可」面板输入文件和版本 UUID。网关按当前操作权限分别返回指定版列表与许可来源菜单提示，只读时不显示写入按钮。点击「授予整个文件」后须勾选覆盖历史、当前和未来版本。未勾选时不提交。要排除某版，先撤回整个文件的许可，再为需要的版本逐项授权。

只有明确获准调查的管理员能查询一个用户在指定版本上的一种用途。提交用户 UUID 和用途可查看全部命中来源，撤回后自动复查。页面只说明当前站点资格。普通管理员仅查看可管范围。服务许可通过单独的受限 API 管理。配置与部署见[整件许可说明](../../docs/file/authorization/whole-grants.md)。

## 浏览器集成测试

在本应用根目录执行 `corepack pnpm test`。测试通过 Node 测试框架和 `playwright-core` 启动本机 Google Chrome，可用 `CHROME_PATH` 指定兼容的 Chrome 或 Chromium 可执行文件。

测试在回环地址临时端口启动 Vite，通过本应用的 [表单和弹窗](src/hooks/index.ts) 与本地适配器验证独立表单、无表单弹窗及插槽组合。[资源管理器集成测试](tests/explorer.test.mjs) 拦截同源 BFF 和 File 请求，覆盖导航、选择、文件写入、读取重试、版本及回收站。每个用例使用独立浏览器上下文，无需启动网关或后端。设置 FILE_SCREENSHOT 为可写 PNG 绝对路径可保存目录浏览示例。

[传输列表测试](tests/transfers.test.mjs)通过同源 HTTP 拦截验证上传请求和界面，使用临时目录测试文件夹选择、浏览器重启与恢复。

[版本许可页面测试](tests/version-grants.test.mjs)使用 HTTP 拦截检查路由准入、许可展示、授予与撤回、刷新及异常处理。[隔离联调脚本](tests/version-grants.live.mjs)由 [IAM 集成测试](../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/VersionGrantBrowser.cs)单独启动，需让启动测试的进程也使用 Node 24。测试提供回环转发地址 `FILE_VERSION_GATEWAY` 和隔离样本 `FILE_ID`、`VERSION_ID`、`ROLE_ID`、`ORGANIZATION_ID`。脚本通过已登录的 File 网关授予组织问答许可，刷新后撤回并再次授予，保留最后一条供服务端核验。若夹具额外传入 `INSPECTED_USER`，脚本会改为整件授权、刷新、调查余权、撤销并复查。

## 预览与缩略图

双击文件打开支持全屏的预览窗口，也可开启工具栏的「预览窗格」后单击文件。在「详细信息 → 历史版本」选择版本预览。文件列表只请求图片缩略图，未生成时保留类型图标。浏览器只访问[同源预览接口](../../docs/file/explorer/openapi.yaml)。预览依赖服务端[可选配置](../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md#可选的-kkfileview-预览)，关闭时仍可下载。

[浏览器测试](tests/preview.test.mjs)的真实服务场景由[后端集成测试](../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#版本预览与图片缩略图)启动，复用本应用的 Chrome 测试环境。

### 指定文件问答

在隔离的 Transfer 站点，取得 File.Qa.Current 或 File.Qa.Versions 后打开“文件管理 → 文件问答”。点击“询问 AI”选当前版，或在有 File.Qa.Versions 时打开版本详情选择历史版。仅获准历史版时，可在已有权查看的资源管理器中选中文件后点击“问答版本”，或在问答页输入已知文件 ID 查询获准版本。当前版列表只展示获准的实际当前版。也可在列表和详情中依次加入最多 10 个文件版本，确认已选资料的顺序后统一提问。无法确认授权或当前版已变时重新加载并重选。配置和隔离联调见[可信启动](../../docs/ai/assistant/file-launch.md)。
