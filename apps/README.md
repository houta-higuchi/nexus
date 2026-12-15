# 前端应用

`apps/` 下包含三个相互独立的前端应用：

| 应用 | 目录 | 定位 | 技术栈 | 开发端口 | Mock 端口 |
| --- | --- | --- | --- | --- | --- |
| IAM 管理后台 | `iam-admin/` | IAM 平台管理界面 | Vue3 + TypeScript + Vben Admin v5 + Ant Design Vue | 5666 | 5321 |
| 文件管理后台 | `file-admin/` | 文件平台管理界面 | 同上 | 5667 | 5322 |
| 通用 SSO 登录页 | `sso/` | 统一登录入口，登录后回跳目标应用 | Vue3 + TypeScript + Vite（无 UI 库） | 5668 | 无（dev 中间件） |

三个应用各自拥有独立的依赖、构建配置与启动命令，互不共享代码或 pnpm workspace。唯一的协作方式是浏览器 URL 跳转 +（开发期）mock JWT 约定。

## 1. 环境要求

- Node `^24.0.0`（开发验证版本 24.19.0，见各应用 `.nvmrc`）；
- pnpm `10.33.4`，建议通过 corepack 启用；
- 本机需保持 5666、5667、5668、5321、5322 端口空闲。

```bash
export PATH="$HOME/.nvm/versions/node/v24.19.0/bin:$PATH"
export COREPACK_ENABLE_DOWNLOAD_PROMPT=0
corepack enable
```

## 2. 安装与启动

两个 admin 应用是 Vben Monorepo 的私有裁剪工程，依赖 `vendor/vben/` 与 stub 构建，安装后必须确认 `vendor/vben/internal/vite-config/dist/index.mjs` 存在。

```bash
# 三个应用分别安装（均在各自目录执行）
cd apps/iam-admin && corepack pnpm install
cd apps/file-admin && corepack pnpm install
cd apps/sso && corepack pnpm install
```

分别启动（三个终端）：

```bash
cd apps/iam-admin && corepack pnpm dev    # 前端 5666，Nitro mock 5321
cd apps/file-admin && corepack pnpm dev   # 前端 5667，Nitro mock 5322
cd apps/sso && corepack pnpm dev          # 前端 5668
```

> 所有前端命令都必须以**应用根目录**为 CWD。Vben 的 `findMonorepoRoot()` 向上查找 `pnpm-lock.yaml`，在 Nexus 根目录执行会定位错误；仓库根目录不提供 pnpm workspace。

## 3. 常用命令

以 iam-admin 为例（file-admin、sso 相同）：

```bash
pnpm dev        # 开发服务器
pnpm typecheck  # vue-tsc 类型检查
pnpm build      # 生产构建（vite --mode production）
pnpm preview    # 预览构建产物
```

## 4. Mock 账号

开发期账号与 Vben backend-mock 保持一致（密码均为 `123456`）：

| 账号 | 权限 |
| --- | --- |
| `vben` | super |
| `admin` | admin |
| `jack` | user |

`admin` 登录后默认进入 `/workspace`，`jack` 为 `/analytics`。

## 5. Mock SSO 闭环

```text
未登录访问 admin（可带深链）
        │
        ▼
路由守卫跳转 SSO：http://localhost:5668/login?redirect_uri=<admin 深链>
        │  提交账号密码
        ▼
dev mock：POST /api/sso/login（校验账号 + redirect_uri origin 白名单）
        │  签发与 Vben mock 兼容的 JWT（username/iat/exp，2h）
        ▼
admin?redirect_uri...#/?sso_token=JWT
        │  bootstrap 立即消费并清除 URL token
        ▼
/api/user/info + /api/auth/codes 初始化登录态 → 首页 / 原深链
```

- 登出、token 失效（401）同样回到 SSO。
- token 通过 URL 传递，仅限本地开发；登录后立即从地址栏清除，并设置 `Referrer-Policy: no-referrer`。
- mock 登录 API 只在 `vite dev` 下注册（`apply: 'serve'`），生产构建不包含；preview 下 `POST /api/sso/login` 返回 404。

## 6. 常见问题

- **端口被占用**：三个应用的 Vite 均启用 `strictPort`，会直接报错退出；Nitro mock 端口冲突时 mock 可能不启动。请先释放 5666/5667/5668/5321/5322。
- **登录后仍回 SSO**：确认对应 admin 的 Nitro mock（5321/5322）已启动，且 `/api/user/info` 可访问。
- **安装后类型检查报 Vben 源码错误**：检查 `pnpm-workspace.yaml` 中的 Vue / vue-tsc / vue-router 版本 overrides 是否被改动，需与 Vben v5.7.0 上游 lockfile 对齐。
- **修改 `vendor/vben/` 源码需重新 stub**：本仓库约定 vendor 保持上游原样，如需修改必须在 `vendor/vben/VENDOR.md` 记录原因并重新执行 `pnpm -r run stub --if-present`。

## 7. 相关文档

- 前端模块设计：[docs/modules/frontend/design.md](../docs/modules/frontend/design.md)
- SSO 登录功能：[docs/modules/frontend/features/sso-login/](../docs/modules/frontend/features/sso-login/)
- 架构决策 ADR-0001：[docs/architecture/decisions/0001-per-app-vben-vendoring.md](../docs/architecture/decisions/0001-per-app-vben-vendoring.md)
- 架构变更记录 ARCH-CHG-0001：[docs/architecture/changes/0001-frontend-apps-scaffold.md](../docs/architecture/changes/0001-frontend-apps-scaffold.md)
