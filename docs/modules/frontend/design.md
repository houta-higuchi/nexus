# 前端模块设计

## 1. 模块概述

前端模块包含三个独立应用：

| 应用 | 目录 | 定位 | 技术栈 | 开发端口 |
| --- | --- | --- | --- | --- |
| IAM 管理后台 | `apps/iam-admin` | IAM 平台管理界面 | Vue3 + TypeScript + Vben Admin v5 + Ant Design Vue | 5666（mock 5321） |
| 文件管理后台 | `apps/file-admin` | 文件平台管理界面 | 同上 | 5667（mock 5322） |
| 通用 SSO 登录页 | `apps/sso` | 统一登录入口，登录后回跳目标应用 | Vue3 + TypeScript + Vite（无 UI 库） | 5668 |

三个应用互不共享代码与依赖，各自独立安装、启动、构建。协作方式仅通过浏览器 URL 跳转与（开发期）兼容的 mock JWT 约定。

## 2. 目录结构

```text
apps/
├── README.md                 # 三应用总览与命令
├── iam-admin/
│   ├── src/                  # 基于 Vben apps/web-antd 改造
│   ├── vendor/vben/          # Vben v5.7.0 私有拷贝（见第 4 节）
│   ├── pnpm-workspace.yaml
│   └── ...
├── file-admin/               # 结构同 iam-admin，独立端口/命名空间
│   ├── src/
│   ├── vendor/vben/
│   └── ...
└── sso/
    ├── dev/sso-mock.ts       # 开发期 mock 登录 API（Vite 中间件）
    ├── src/
    └── ...
```

## 3. 技术栈与版本约束

- Node `^24.0.0`（推荐 24.19.0），pnpm 固定 `10.33.4`，通过 corepack 启用。
- Vben Admin v5.7.0（MIT），两个 admin 各自私有 vendor。
- Ant Design Vue 为两个后台唯一的 UI 组件库。
- 后端接口统一走 `/api` 前缀，开发期由 Vben Nitro mock 服务应答，经 Vite 代理转发。

## 4. Vben 私有 vendor

两个 admin 各在自己的 `vendor/vben/` 中保存一份框架源码，保持上游原样：

```text
vendor/vben/
├── packages/                 # @vben/*、@vben-core/* 全部框架包
├── internal/
│   ├── node-utils/
│   ├── vite-config/
│   ├── tsconfig/
│   └── tailwind-config/
├── apps/backend-mock/        # 开发期 Nitro mock 后端
├── LICENSE
└── VENDOR.md                 # 来源、清单、补丁记录、升级步骤
```

决策与备选方案见 `docs/architecture/decisions/0001-per-app-vben-vendoring.md`。

开发期特殊约定：

- `@vben/vite-config` 等包从 `dist` 加载，依赖根 `postinstall` 脚本执行 `pnpm -r run stub --if-present` 生成构建产物；安装后应确认 `vendor/vben/internal/vite-config/dist/index.mjs` 存在。
- Vben 的 `findMonorepoRoot()` 向上查找 `pnpm-lock.yaml`，因此**所有前端命令必须以各自 app 根目录为 CWD 执行**，且不得在 Nexus 根目录创建 pnpm workspace/lockfile。
- 上游的 app 级全局 SCSS 自动注入依赖 `apps/` 前缀路径，在"应用即 workspace 根"的布局下不会触发；当前应用未使用应用级 SCSS，如后续需要请手动 import 并记录。
- 开发模式自动以 `@vben/backend-mock` 启动 Nitro mock，端口通过 `vite.config.ts` 的 `application.nitroMockOptions.port` 覆盖（5321/5322），代理 `target` 与 `rewrite` 必须与之配套。

## 5. SSO 集成概览

详细契约与实现见 `docs/modules/frontend/features/sso-login/`。

```text
浏览器(未登录) ──► admin 路由守卫 ──302?──► SSO 登录页(带 redirect_uri)
                                              │ 账号密码提交
                                              ▼
                                       dev mock POST /api/sso/login
                                              │ 校验账号 + redirect_uri 白名单
                                              ▼
                          admin?redirect_uri=...#/?sso_token=JWT
                                              │ bootstrap 消费并清除 token
                                              ▼
                           /user/info、/auth/codes 校验 ──► 后台首页
```

- 未登录访问任一 admin（含深链）→ 跳转 SSO；登录成功后回到原深链。
- 登出、token 失效（401）→ 跳转 SSO。
- mock 登录 API 仅存在于两个应用的开发服务器（`apply: 'serve'`），生产构建不包含。

## 6. 开发命令

每个应用独立执行（示例为 iam-admin）：

```bash
cd apps/iam-admin
pnpm install
pnpm dev        # http://localhost:5666
pnpm typecheck
pnpm build
pnpm preview
```

三个应用同时开发时需分别安装依赖、分别执行命令。

## 7. Mock 限制与生产迁移

当前 SSO 闭环为本地开发用 mock：

- 账号密码写死在开发期 mock 中，仅用于联调；
- JWT 由 SSO dev 中间件用与 admin mock 相同的 secret 签发，admin 端由 mock 的 `/user/info` 校验；
- token 通过 URL 查询参数传递，登录后立即从地址栏清除。

接入真实 IAM 时：

1. SSO 应用替换为真实授权码 / OIDC 流程，不再在 URL 中携带 token（改用后端会话或一次性 code 交换）；
2. admin 移除 `vendor/vben/apps/backend-mock` 依赖与 mock 开关，`VITE_GLOB_API_URL` 指向真实网关；
3. 删除 admin 中 SSO callback 的 mock 假设，按真实后端调整登录态初始化与错误处理；
4. 更新本设计、SSO 功能文档与相关 API 契约。

## 8. 已知限制

- 开发服务器与 mock 均只监听本机，未做 HTTPS。
- 两个 admin 的 vendor 重复，升级需分别执行。
- 上游 Vben 的本地登录页保留在代码中，仅由路由守卫拦截跳转 SSO，未删除。
- 本期未引入前端单元测试框架，以类型检查、构建与集成脚本验证。
