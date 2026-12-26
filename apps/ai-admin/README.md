# Nexus AI Admin

独立的 Vue 3、TypeScript、[Vben Admin v5.7.0](vendor/vben/VENDOR.md) 和 Ant Design Vue 应用。展示[工具目录和发布状态](../../docs/ai/tool/openapi.yaml)。目录返回完整快照。管理员可以在合成环境测试、绑定、发布、回滚和停用工具、技能、助手与模型配置。真实 IAM 登录与业务系统联调见[验收状态](../../docs/ai/assistant/tasks.md)。

## 本地启动

使用 Node.js 24.19.0 和 pnpm 10.33.4。先在 [nodejs](../../nodejs/README.md) 根目录执行以下命令。启动的是独立的合成管理宿主和 BFF，默认监听 127.0.0.1 的 3002 端口。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/ai-api build
node services/ai-api/test/admin-demo.mjs
```

默认演示重启即清空。验证重启后保留停用记录时，在启动命令前设置 `AI_TOOL_DEMO_DB` 指向本机私有目录内的专用 SQLite 文件。仅供隔离样本，重复启动沿用同一文件。浏览器测试自动创建独立临时文件。

另开终端，在本应用根目录执行。

```sh
corepack pnpm install --frozen-lockfile
corepack pnpm dev
```

访问 http://127.0.0.1:5670/ 。选择“管理账号”可查看目录，退出后选择“助手用户”验证拒绝。仅用于本机隔离演示，不要输入真实数据或对外部署。浏览器通过同源 BFF 登录。管理 Cookie 与助手隔离。以下隔离验证单独启动 IAM。

## 隔离 IAM 登录

[目录登录测试](../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/AiAdminSsoTests.cs)独立注册 `AiAdmin`、`aiadmin-web`、HTTPS 根域、`bff/callback` 和站点根登出地址，使用 `openid offline_access`。AuthServer、IAM 和 WebGateway 均在测试中启动。[Node 宿主](../../nodejs/services/ai-api/test/AiAdmin.mjs)仅装配一条合成设备查询，身份和授权均来自 IAM。普通助手用户缺少管理站点准入，登录会被拒绝。另一账号具有管理站点准入，仍需单独获得目录读取功能。仅授予目录读取时，发布状态不可读，页面隐藏导入和发布控件。其他操作和生产配置未接入。见[清单与边界](../../docs/ai/tool/design.md#phase-3-只读能力目录)。

准备 [IAM 集成测试](../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)所需的 .NET 10、Docker、开发 HTTPS 证书和 Chrome。从仓库根目录执行以下命令，确保 PATH 中有 Node.js 24.19.0。两个开关同时启用才运行浏览器专项。

```sh
set -e
for site in sso iam-admin ai-admin; do
  (cd apps/"$site" && corepack pnpm install --frozen-lockfile && corepack pnpm build)
done
(cd nodejs && pnpm install --frozen-lockfile && pnpm --filter @nexus/ai-api build)
(cd aspnet-core && unset Audit__RetentionDays && DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~AiAdminSsoTests)
```

## 验证版本切换

管理账号在“已登记”下对合成设备工具的修订 1 依次执行“测试样本”“审核绑定”“发布启用”。初始开放来自部署配置，须先完成这一步才能作为回滚目标。对修订 2 重复操作后，修订 1 可重新审核并“回滚启用”。对当前版本执行“紧急停用”，刷新后该工具的所有版本均不可调用。

管理操作要求 `AiAdmin.Tools.Manage`，浏览器只能选择已配置的维修组和风险上限。管理端不读取组成员或工具执行结果。样本仅供合成环境使用。

## 助手管理

从页头进入“助手管理”。管理账号拥有 `AiAdmin.Assistants.Manage`。新建时填写小写标识、名称和提示词，选择准入范围与模型。保存后测试草稿，核对合成回答再发布。合成提示词中包含“写作”可观察到提纲样例。每次编辑后都需重新保存和测试。已有版本可以回滚，紧急停用后可通过回滚恢复。页面列出版本和操作审计。

要联调[个人会话](../ai-assistant/README.md)，将启动命令换成 `node services/ai-api/test/demo.mjs 3001 managed 3002`，同一进程启动两个独立登录入口。两个前端分别在自己的根目录运行。发布后在已有会话继续提问，刷新助手应用可重新加载目录。单独启动的两个宿主进程不会共享发布状态。

仅有 Vben Page 的本应用未导出 IAM 的表单钩子。独立助手编辑页使用 Ant Design Vue 控件和原生范围选择，不引入其他应用的适配器。

## 自动化验证

先完成上面的后端构建，无需保留手动启动的服务。应用测试在回环随机端口启动 NestJS 和 Vite，使用本机 Chrome，支持设置 CHROME_PATH。

```sh
corepack pnpm test
corepack pnpm typecheck
corepack pnpm build
```

## 发布故障技能

在上文的 managed 模式中，管理账号另有 `AiAdmin.Skills.Manage`，绑定时还需助手管理与工具目录读取权限。进入“技能管理”，点击“复制 fault-check”，勾选“绑定 repair”，必需工具填写 `device_query`。依次保存草稿、测试草稿、发布草稿。若依赖检查失败，先在能力目录核对工具已开放并且可调用。发布后在[个人会话](../ai-assistant/README.md)验证。

外部包选择“新建或导入”，粘贴目录名和 SKILL.md，静态资源填入 JSON 文件表，例如 `{"references/check.md":"先核对设备编号"}`。保存前检查[包限制](../../docs/ai/skill/design.md)。当前 Vben 子集只有 Page，技能页沿用助手页的 Ant Design Vue 控件。所有技能变更随宿主退出清空。

“自动匹配”填入“复核”时，包含此词的问题会使用该技能。填入星号作为默认方法，留空仅手动。互斥组可填 `diagnosis`，同组方法同时命中时需手动选择。可选工具缺失时提示降级。保存、测试并发布第二版后，在版本记录中点击“回滚到版本 1”。“紧急停用”会阻止进行中的请求继续使用技能，恢复时选择回滚目标或发布新版。

## 导入受信 HTTP 查询

用本页的合成管理宿主登录管理账号。在能力目录点击“导入 HTTP 工具”，选择服务 factory、只读操作 GET · readings，填入版本号 1、默认条数 3，选择凭据引用 reader，勾选 temperature 并登记。找到 http_readings 的待启用版本，执行测试样本、审核绑定和发布启用。再次读取接口可查看变更提示。浏览器只持有凭据引用，不接收凭据值或读数。

演示服务只绑定随机回环端口。使用默认内存目录验证导入。重启演示会更换端口，在持久登记模式下重复导入需使用新版本。Vben 子集没有表单钩子，导入组件沿用现有 Ant Design Vue 和原生控件。操作约束、回环接口和会话复验见[HTTP 查询设计](../../docs/ai/tool/design.md)。

## 模型管理

使用上文 managed 双入口和管理账号，打开“模型管理”。演示账号具有 `AiAdmin.Models.Manage`。页面使用私有 Vben Page 和 Ant Design Vue，当前 Vben 子集未导出表单钩子。

1. 自动推理的主用选择 sample-pro，备用选择 sample-fast。部署选项按提供方、模型、部署排列。shared 的并发改为 1，把 sample-pro 输入单价改为 3。合成会话预留至少 32,000，较长输入按实际字节加最大输出预留。
2. 保存草稿、测试能力、发布配置。在个人会话选择通用助手，使用自动模式问“如何准备会议”。刷新管理页，按 Run 核对 sample-pro 的计价修订、Token、费用来源和耗时。
3. 回滚至版本 1 再发问，比较两次记录。紧急停用 sample-fast 后，刷新个人会话目录，通用助手的快速选项不可用。恢复需单独操作。

部署与价格仅使用隔离样本，重启即清空。见[接口](../../docs/ai/model/openapi.yaml)与[生效规则](../../docs/ai/model/design.md)。本目录单独执行 `node --test test/models.test.mjs` 可在 Chrome 验证双入口。

助手、技能和模型编辑控件分别隔离在各页同级的 Editor.vue。表单字段与校验沿用各自 config 目录。技能目录重试期间禁止重复提交，退出后丢弃在途响应。
