# 文件平台前端应用

Vue 3、TypeScript、Vben Admin v5 和 Ant Design Vue。使用 Node 24 与 pnpm 10.33.4，在本目录执行以下命令。

```sh
corepack pnpm install --frozen-lockfile
corepack pnpm typecheck
corepack pnpm build
```

按 [WebGateway 说明](../../aspnet-core/gateways/src/Nexus.WebGateway/README.md) 将 dist 部署到 File 站点。可单独执行 `corepack pnpm dev` 调试 5667 端口的资源，登录依赖同源 HTTPS 网关。Vben 副本维护见 [VENDOR.md](vendor/vben/VENDOR.md)。

File.Access 允许进入工作台和查看用户信息。File.Workbench 额外开放“查看工作台详情”，服务端独立检查角色权限。顶部“切换应用”列出已授权且启用的应用，“全部应用”返回统一门户，点击头像进入统一个人中心。当前仅使用公开的同源认证接口，不依赖文件业务 API。

## 表单和弹窗契约测试

在本应用根目录执行 `corepack pnpm test`。测试通过 Node 测试框架和 `playwright-core` 启动本机 Google Chrome，可用 `CHROME_PATH` 指定兼容的 Chrome 或 Chromium 可执行文件。

测试在回环地址临时端口启动 Vite，通过本应用的 [表单和弹窗](src/hooks/index.ts) 与本地适配器验证独立表单、无表单弹窗及插槽组合。每个用例使用独立浏览器上下文，无需启动网关或后端。
