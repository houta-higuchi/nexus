# Nexus AI 助手

独立 Vue 3、TypeScript、Vite 应用。当前仅可使用合成样本。个人会话绑定助手，通过同源 BFF 登录，浏览器不保存访问令牌。页面刷新只恢复会话与观察回答。

## 本地演示

使用 Node.js 24.19.0 和 pnpm 10.33.4。按[后端说明](../../nodejs/README.md)安装依赖。在 `nodejs/` 执行以下命令。

```sh
pnpm --filter @nexus/ai-api build
node services/ai-api/test/demo.mjs
```

第二个终端进入本目录后执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm dev
```

在浏览器打开 http://127.0.0.1:5669/ ，使用合成账号。可选择写作助手和深度模式，输入“准备一次项目会议”。本地 BFF 与 Nest 位于同一隔离进程，仅使用合成身份，登录凭据保存在有时限的 HttpOnly Cookie。单进程记录随服务退出清空。示例模型仅可输出预先批准的会议、写作、计划及使用提示。请勿输入真实资料。

## 自动化检查

后端构建后，在本目录运行。浏览器测试使用本机 Google Chrome，自行启动独立的随机端口服务。

```sh
pnpm typecheck
pnpm build
pnpm test
```

## 同源 SSO 接入

参照[新站点指南](../../docs/iam/login/third-client.md)，应用代码为 `Assistant`，客户端例如 `assistant-web`，权限 `Assistant.Access`。登记独立 HTTPS 站点与回调，由 WebGateway 以 `Site=Assistant`、`Assistant__Home`、`Assistant__ClientId`、`Assistant__Secret` 和 `Assistant__Api` 等参数托管本应用的 dist。网关转发到部署指定的 HTTPS API。见[网关配置](../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)。

通过受信配置为 API 提供 `ASSISTANT_ISSUER`（AuthServer HTTPS 根地址）、`ASSISTANT_CERT`、`ASSISTANT_KEY`（本地 API 的 PEM 证书和私钥路径）。在 `nodejs/` 执行 `node services/ai-api/dist/chat-main.js`，仅监听 127.0.0.1 的 3001 端口。网关、API 和 AuthServer 需使用互信证书。API 每次请求向固定的 `/auth/session?application=Assistant` 复核 Bearer，拒绝自动重定向、错误受众和缺失应用准入。此入口不含合成登录页，回答能力仍仅限合成模型。真实应用登记与联调未验证。

## 编辑和比较提问

用合成账号在“合成资料范围”中选“仅 A、B”，发送“准备一次项目会议”。点击“编辑提问”，改成“制定本周工作计划”，范围改为“仅 A”后发送。页首的“会话分支”可切回原提问及回答，继续追问沿用所选分支的范围和模型。刷新保留分支选择。A、B 均为本地 v1 合成样本，不访问真实文件。

长会话会在发送给模型前按[上下文规则](../../docs/ai/context/design.md)裁剪。若问题本身超过当前模型窗口，请缩小范围后重新发送。
