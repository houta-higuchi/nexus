# 0005 Vben 表单、弹窗与用户管理试点

## 变更背景

IAM 用户管理的新增、编辑和重置密码共用部分状态，容易残留输入或混淆错误。依照已确认的 Vben 方案实施跨应用前端工程规范，沿用工程规范的变更记录目录。以 IAM 登录集成版本 `ee25742` 为基线。

## 变更内容与范围

按[规格](../../../../.scratch/vben-conventions/spec.md)与[工单](../../../../.scratch/vben-conventions/issues/)实施。先在 IAM Admin 独立验证表单、弹窗和具名用户 API，再迁移[用户管理](../../../../apps/iam-admin/src/views/users/index.vue)并验证浏览器操作。File Admin 在本应用独立实现同一契约。两端通过验证后更新[前端规范](../../../../apps/docs/README.md)并启用限定于 Vben 的规则。

## 不涉及范围

不迁移其他页面，不修改 SSO、其他非 Vben 应用、vendor、后端业务契约、密码与授权策略、数据库、登录和部署流程。不引入跨应用运行时依赖、通用 CRUD 引擎或 useTable。

## 影响分析

两个管理端复用各自的 Vben 与 Ant Design Vue 适配层，独立维护导出和测试。测试入口可能增加应用内开发依赖，实施时记录实际变化。重点防止过期请求、敏感值串用、授权数据误清及写请求重复。使用公开契约与真实页面验证，分别在应用根目录执行类型检查和生产构建。

## 最终实施结果

IAM Admin 和 File Admin 已分别导出 `useForm`、`useModal`，测试各自增加开发依赖 `playwright-core@1.56.1`，使用 Node 测试框架和本机 Chrome。两端无共享运行时依赖。IAM 用户管理已迁移到具名[用户 API](../../../../apps/iam-admin/src/api/user/index.ts)、同级配置和独立操作实例。File 用独立宿主验证插槽组合，未迁移业务页。[开发规则](../../../../apps/AGENTS.md)仅适用于 Vben 应用。

### 两端验证

在各应用根目录使用 Node 24.19.0、pnpm 10.33.4，设置 `GOMAXPROCS=2 RAYON_NUM_THREADS=2`，依次执行 `corepack pnpm install --offline --frozen-lockfile`、`corepack pnpm test`、`corepack pnpm typecheck`、`corepack pnpm build`。首次安装缺少本地缓存时去掉 `--offline`。

| 应用及证据 | Integration Test | Static Analysis | Build Verification |
| --- | --- | --- | --- |
| [IAM Admin · 04](../../../../.scratch/vben-conventions/issues/04-iam-users.md) | 24 项通过，0 跳过 | 类型检查通过 | 生成 `dist/index.html` |
| [File Admin · 05](../../../../.scratch/vben-conventions/issues/05-file-contract.md) | 13 项通过，0 跳过 | 类型检查通过 | 生成 `dist/index.html` |

[工单 06](../../../../.scratch/vben-conventions/issues/06-docs-rules.md)核对了文档目录、相对链接、示例、脚本及两端导出。

### 与初稿的差异

- 基线缺少主工作树的 IAM 需求文档，[示例](../../../../apps/docs/examples/user-management.md)直接引用已验证的页面和配置。三个弹窗的展示配置简短，集中在 `modals.ts`。事件使用每次打开独有的 `ModalScope`，避免连续打开同一用户时迟到的响应覆盖当前数据。
- 为独立复现请求乱序与拒绝响应，浏览器测试在应用内启动 Vite，操作真实页面并拦截 BFF 和 IAM HTTP 请求。上述结果只覆盖前端行为，未启动真实网关和后端。
