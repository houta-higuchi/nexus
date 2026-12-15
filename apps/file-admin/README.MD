# 文件平台前端应用

## 技术栈
- Vue 3 + TypeScript
- 基于开源框架 Vben Admin v5.7.0（Ant Design Vue）
- Vite + pnpm（Node 24）

## 功能模块
- 待定。
- 当前已实现：跳转到通用 SSO 登录页，登录成功后携带 token 跳回（本地 mock 闭环）。

## 目录结构

```text
apps/file-admin/
├── src/                  # 应用源码（沿用 Vben apps/web-antd 结构）
├── vendor/vben/          # Vben v5.7.0 私有拷贝（不与其他应用共享）
├── vite.config.ts        # 端口与 /api 代理配置
├── pnpm-workspace.yaml   # 独立 workspace（catalog 来自 Vben v5.7.0）
└── .env*                 # 应用标题、命名空间、mock 开关、SSO 地址
```

Vben vendor 的来源、复制清单与升级方式见 `vendor/vben/VENDOR.md`。

## 环境要求

- Node.js 24（建议 24.19.0，见 `.nvmrc`）
- pnpm 10.33.4（`corepack enable && corepack prepare pnpm@10.33.4 --activate`）

## 开发

```bash
nvm use            # 或手动切换到 Node 24
cd apps/file-admin
corepack pnpm install
corepack pnpm dev  # http://localhost:5667
```

开发服务器会同时启动 Nitro mock（`http://localhost:5322/api`），`/api` 请求经 Vite 代理转发。mock 端口被占用时插件会静默跳过启动：页面可打开但接口全部失败，请先释放 5322 端口。

注意：

- 本应用是独立 pnpm workspace 根，所有命令必须在 `apps/file-admin` 下执行；不要在 Nexus 仓库根创建 pnpm workspace/lockfile。
- 安装时 `postinstall` 会为 `vendor/vben` 生成 stub 产物；若清理过 `dist`，执行 `corepack pnpm -r run stub --if-present`。

## 测试账号（mock）

| 账号 | 密码 | 角色 |
| --- | --- | --- |
| vben | 123456 | super |
| admin | 123456 | admin |
| jack | 123456 | user |

## SSO 登录流程

1. 未登录访问任意页面（含深链）→ 路由守卫整页跳转 `http://localhost:5668/login?redirect_uri=...`；
2. 在通用 SSO 登录页提交账号密码 → dev mock 校验账号并签发 JWT；
3. 浏览器回到本应用并携带 `sso_token`，`src/bootstrap.ts` 在路由安装前读取并立即清除该参数，调用 `/api/user/info`、`/api/auth/codes` 初始化登录态；
4. 登出或凭证失效 → 回到 SSO 登录页。

mock token 经 URL 传递，仅用于本地开发；接入真实 IAM 后应替换为授权码 / OIDC 流程。详细契约见
`docs/modules/frontend/features/sso-login/`。

## 构建与检查

```bash
corepack pnpm typecheck
corepack pnpm build     # 产物在 dist/（hash 路由）
corepack pnpm preview
```

生产环境 `VITE_GLOB_API_URL=/api` 由网关转发；SSO 地址需按实际域名修改 `.env.production`。

## 端口

| 服务 | 端口 |
| --- | --- |
| 前端 dev | 5667 |
| Nitro mock | 5322 |
| 通用 SSO | 5668 |

## 端口冲突

前端端口冲突会因 `strictPort` 直接报错；mock 端口冲突则会被 Nitro 插件跳过（无显式报错）。可用
`lsof -iTCP:5322 -sTCP:LISTEN` 检查占用。
