# Nexus AI Admin

独立的 Vue 3、TypeScript、[Vben Admin v5.7.0](vendor/vben/VENDOR.md) 和 Ant Design Vue 应用。展示[工具目录和发布状态](../../docs/ai/tool/openapi.yaml)。目录返回完整快照。管理员可以测试、审核绑定、发布、回滚及停用 Local 工具。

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

访问 http://127.0.0.1:5670/ 。选择“管理账号”可查看目录，退出后选择“助手用户”验证拒绝。仅用于本机隔离演示，不要输入真实数据或对外部署。浏览器通过同源 BFF 登录。管理 Cookie 与助手隔离。真实 IAM 应用注册和网关准入仍待接入。

## 验证版本切换

管理账号在“已登记”下对合成设备工具的修订 1 依次执行“测试样本”“审核绑定”“发布启用”。初始开放来自部署配置，须先完成这一步才能作为回滚目标。对修订 2 重复操作后，修订 1 可重新审核并“回滚启用”。对当前版本执行“紧急停用”，刷新后该工具的所有版本均不可调用。

管理操作要求 `AiAdmin.Tools.Manage`，浏览器只能选择已配置的维修组和风险上限。管理端不读取组成员或工具执行结果。样本仅供合成环境使用。

## 自动化验证

先完成上面的后端构建，无需保留手动启动的服务。应用测试在回环随机端口启动 NestJS 和 Vite，使用本机 Chrome，支持设置 CHROME_PATH。

```sh
corepack pnpm test
corepack pnpm typecheck
corepack pnpm build
```
