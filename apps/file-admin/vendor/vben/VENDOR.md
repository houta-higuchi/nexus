# Vben Admin 私有 vendor 说明

本目录是 [vbenjs/vue-vben-admin](https://github.com/vbenjs/vue-vben-admin) 的私有拷贝，仅服务于本应用（iam-admin/file-admin 各自持有一份，互不共享）。

## 来源

- 项目：vbenjs/vue-vben-admin
- 版本：v5.7.0（tag）
- 下载地址：`https://codeload.github.com/vbenjs/vue-vben-admin/tar.gz/refs/tags/v5.7.0`
- 下载日期：2026-12-13
- 许可证：MIT（见本目录 `LICENSE`）

> 注：下载环境无法通过 git 访问 GitHub，未能记录 tag 对应的 commit SHA；升级时请以 tag 为准并自行核对。

## 复制清单

| 上游路径 | 本目录路径 | 说明 |
| --- | --- | --- |
| `packages/` | `packages/` | 全部框架包（`@vben/*`、`@vben-core/*`，共 26 个 package.json） |
| `internal/node-utils/` | `internal/node-utils/` | Monorepo 工具；stub 脚本基于 tsdown + tsc |
| `internal/vite-config/` | `internal/vite-config/` | Vite 配置封装；从 `dist` 加载，需安装后 stub |
| `internal/tsconfig/` | `internal/tsconfig/` | TypeScript 基础配置 |
| `internal/tailwind-config/` | `internal/tailwind-config/` | Tailwind 配置 |
| `apps/backend-mock/` | `apps/backend-mock/` | 开发期 Nitro mock 后端（含 `.env`） |
| 根 `LICENSE` | `LICENSE` | MIT 许可证 |

未复制（本应用不需要）：`internal/lint-configs`、`scripts/`、`docs/`、`playground/`、其他 `apps/web-*` 应用、根级 lint/turbo/CI 配置、上游 lockfile。

## 源码补丁

无。拷贝内容保持上游 v5.7.0 原样，应用层的改造均位于应用自身的 `src/`、`*.config.ts`、`.env*` 中。

## 安装后的 stub 产物

安装依赖时根 `postinstall` 会执行 `pnpm -r run stub --if-present`，生成：

- `internal/vite-config/dist/index.mjs`（必需，dev/build 均从此加载）
- `internal/node-utils/dist/index.mjs`
- `packages/@core/base/shared/dist/`（按需）

如修改了上述包源码或清理了 `dist`，需重新执行 `pnpm -r run stub --if-present`。

## 已知差异与环境约束

1. **Monorepo 根定位**：`findMonorepoRoot()` 向上查找 `pnpm-lock.yaml`。本应用自身就是 workspace 根，因此所有前端命令必须在应用根目录（本目录上一级）执行；不得在 Nexus 仓库根创建 pnpm workspace/lockfile。
2. **应用级 SCSS 注入**：上游只为 `apps/` 前缀路径自动注入 `@vben/styles/global`；在本布局下 `src/` 路径不会触发。当前应用未使用应用级 SCSS，如需使用请手动 import。
3. **Nitro mock 端口**：默认 5320，已在 `vite.config.ts` 通过 `application.nitroMockOptions.port` 覆盖（iam-admin 5321、file-admin 5322）；端口被占用时 mock 插件会静默跳过，需通过 `curl` 检查 `/api/status?status=200`。
4. **Mock JWT secret**：`apps/backend-mock/utils/jwt-utils.ts` 中硬编码 `access_token_secret`（开发期约定），SSO mock 与其保持一致。
5. **依赖版本对齐**：应用根 `pnpm-workspace.yaml` 通过 overrides 将 `vue`、`vue-router`、`@vue/compiler-sfc`、`vue-tsc` 固定为 Vben v5.7.0 上游 lockfile 版本（3.5.34 / 5.0.7 / 3.5.34 / 3.3.1），并以此保证 vendor 源码类型检查通过；升级 vendor 时需重新核对并同步这些固定版本。

## 升级步骤

1. 下载目标 tag 源码，比对 `packages/`、`internal/{node-utils,vite-config,tsconfig,tailwind-config}`、`apps/backend-mock` 差异。
2. 更新本目录内容，并同步应用根 `pnpm-workspace.yaml` 中 catalog/overrides/allowBuilds 等必需字段。
3. 删除 `node_modules` 与 `pnpm-lock.yaml` 后重新 `pnpm install`，确认 stub 产物生成。
4. 执行 `pnpm typecheck`、`pnpm build` 与 SSO 登录闭环回归。
