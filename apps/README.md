# 前端应用

`apps/` 下包含五个相互独立的前端应用：

| 应用 | 目录 | 定位 | 技术栈 | 开发端口 | Mock 端口 |
| --- | --- | --- | --- | --- | --- |
| IAM 管理后台 | `iam-admin/` | IAM 平台管理界面 | Vue3 + TypeScript + Vben Admin v5 + Ant Design Vue | 5666 | 无 |
| 文件管理后台 | `file-admin/` | 文件平台管理界面 | 同上 | 5667 | 无 |
| 通用 SSO 登录页 | `sso/` | 统一登录入口，登录后回跳目标应用 | Vue3 + TypeScript + Vite（无 UI 库） | 5668 | 无 |
| AI 助手 | [ai-assistant](ai-assistant/README.md) | 个人会话、文件问答与证据核验合成演示 | Vue3 + TypeScript + Vite | 5669 | 3001 |
| AI 管理后台 | [ai-admin](ai-admin/README.md) | 工具、技能、助手与模型发布合成演示 | Vue3 + TypeScript + Vben Admin v5 + Ant Design Vue | 5670 | 3002 |

五个应用各自拥有独立的依赖、构建配置与启动命令，互不共享代码或 pnpm workspace。IAM、File 和 SSO 使用各自的同源 HTTPS 入口。

[AI 助手](ai-assistant/README.md)和 [AI 管理后台](ai-admin/README.md)的安装、启动、登录和浏览器测试见各自说明。以下步骤面向 IAM、File 和 SSO。

## 1. 环境要求

- Node `^24.0.0`（开发验证版本 24.19.0，见各应用 `.nvmrc`）；
- pnpm `10.33.4`，建议通过 corepack 启用；
- 本机需保持 5666、5667、5668 端口空闲。

```bash
export PATH="$HOME/.nvm/versions/node/v24.19.0/bin:$PATH"
export COREPACK_ENABLE_DOWNLOAD_PROMPT=0
corepack enable
```

## 2. 安装与启动

IAM Admin 和 File Admin 是 Vben Monorepo 的私有裁剪工程，依赖 `vendor/vben/` 与 stub 构建，安装后必须确认 `vendor/vben/internal/vite-config/dist/index.mjs` 存在。

```bash
# 从仓库根目录分别进入各应用安装，执行后返回仓库根目录
(cd apps/iam-admin && corepack pnpm install)
(cd apps/file-admin && corepack pnpm install)
(cd apps/sso && corepack pnpm install)
```

分别启动原有三个应用（三个终端）：

```bash
cd apps/iam-admin && corepack pnpm dev    # 前端 5666
cd apps/file-admin && corepack pnpm dev   # 前端 5667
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

仅使用 Vben 的应用遵循[Vben 业务页面开发指南](docs/README.md)。IAM Admin 和 File Admin 在各自根目录执行 `corepack pnpm test` 运行浏览器集成测试，需要本机 Chrome。

## 4. 真实登录

分别在 iam-admin、file-admin 和 sso 目录安装、构建，按 [WebGateway 运行说明](../aspnet-core/gateways/src/Nexus.WebGateway/README.md) 启动 HTTPS 服务。Vite 单独启动仅用于调试前端资源。

## 5. 常见问题

- **安装后类型检查报 Vben 源码错误**：检查 `pnpm-workspace.yaml` 中的 Vue / vue-tsc / vue-router 版本 overrides 是否被改动，需与 Vben v5.7.0 上游 lockfile 对齐。
- **修改 `vendor/vben/` 源码需重新 stub**：本仓库约定 vendor 保持上游原样，如需修改必须在 `vendor/vben/VENDOR.md` 记录原因并重新执行 `pnpm -r run stub --if-present`。
