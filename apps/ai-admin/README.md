# Nexus AI Admin

独立的 Vue 3、TypeScript、[Vben Admin v5.7.0](vendor/vben/VENDOR.md) 和 Ant Design Vue 应用。只展示[工具目录](../../docs/ai/tool/openapi.yaml)。使用完整快照，无分页、写操作或用户资料查询。

## 本地启动

使用 Node.js 24.19.0 和 pnpm 10.33.4。先在 [nodejs](../../nodejs/README.md) 根目录执行以下命令。启动的是独立的合成管理宿主和 BFF，默认监听 127.0.0.1 的 3002 端口。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/ai-api build
node services/ai-api/test/admin-demo.mjs
```

另开终端，在本应用根目录执行。

```sh
corepack pnpm install --frozen-lockfile
corepack pnpm dev
```

访问 http://127.0.0.1:5670/ 。选择“管理账号”可查看目录，退出后选择“助手用户”验证拒绝。仅用于本机隔离演示，不要输入真实数据或对外部署。浏览器通过同源 BFF 登录。管理 Cookie 与助手隔离。真实 IAM 应用注册和网关准入仍待接入。

## 自动化验证

先完成上面的后端构建，无需保留手动启动的服务。应用测试在回环随机端口启动 NestJS 和 Vite，使用本机 Chrome，支持设置 CHROME_PATH。

```sh
corepack pnpm test
corepack pnpm typecheck
corepack pnpm build
```
