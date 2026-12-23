# 0005 Vben 表单、弹窗与用户管理试点

## 变更背景

IAM 用户管理的新增、编辑和重置密码共用部分状态，容易残留输入或混淆错误。依照已确认的 Vben 方案实施跨应用前端工程规范，沿用工程规范的变更记录目录。以 IAM 登录集成版本 `ee25742` 为基线。

## 变更内容与范围

按[规格](../../../../.scratch/vben-conventions/spec.md)与[工单](../../../../.scratch/vben-conventions/issues/)实施。先在 IAM Admin 独立验证表单、弹窗和具名用户 API，再迁移[用户管理](../../../../apps/iam-admin/src/views/users/index.vue)并验证浏览器操作。File Admin 在本应用独立实现同一契约。两端通过验证后更新[前端规范](../../../../apps/docs/README.md)并启用限定于 Vben 的规则。

评审修正覆盖两端表单的异步校验、规则类型和重置通知，IAM 用户资料格式校验、弹窗标题配置和并发查询刷新，及既有 [RecoveryBrowserTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/RecoveryBrowserTests.cs) 的弹窗定位。同步更新公开契约、示例和验证结果。

## 不涉及范围

不迁移其他页面，不修改 SSO、其他非 Vben 应用、vendor、后端业务契约、密码与授权策略、数据库、登录和部署流程。不引入跨应用运行时依赖、通用 CRUD 引擎或 useTable。

## 影响分析

两个管理端复用各自的 Vben 与 Ant Design Vue 适配层，独立维护导出和测试。两端的测试各自依赖开发包 `playwright-core@1.56.1` 和本机 Chrome，可通过 `CHROME_PATH` 指定兼容的 Chrome 或 Chromium。重点防止过期请求、敏感值串用、授权数据误清及写请求重复。使用公开契约与真实页面验证，分别在应用根目录执行类型检查和生产构建。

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

### 评审修正与复验

- 在 IAM [公开表单测试](../../../../apps/iam-admin/tests/form.test.mjs)复现异步校验返回晚输入的无效姓名、重置触发额外自动查询。两端现在只返回校验前后相同的值，重置暂停自动提交直到下一次修改。两端[规则类型](../../../../apps/file-admin/tests/form.types.ts)均限制字段和联动的字符串规则名，拼错 `required` 会在类型检查阶段报错。
- [用户管理测试](../../../../apps/iam-admin/tests/users.test.mjs)覆盖邮箱与电话格式错误时零写入、允许清空与分机号，以及删除末行过程中翻页。写入成功后按最新条件和目标页刷新，回退只适用于发起删除时的同一查询。新增、编辑、重置密码和分配角色的标题来自[同级配置](../../../../apps/iam-admin/src/views/users/config/modals.ts)。
- 原密码恢复测试依赖 Ant Design Vue 弹窗样式，迁移后改为按对话框和按钮名称定位，保留原临时密码占位符与 HTTP 204 断言。没有改动后端产品代码。

在 `aspnet-core/` 执行 `DOTNET_PROCESSOR_COUNT=2 dotnet build Nexus.slnx` 通过，0 个警告、0 个错误。启用 `NEXUS_BROWSER=1` 的全量测试因主机负载过高，在首个结果出现前取消，未取得全量结论。改用 Docker 和实际构建产物串行执行以下相关测试。

```sh
DOTNET_PROCESSOR_COUNT=1 NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~UserManagementTests'
DOTNET_PROCESSOR_COUNT=1 NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~RecoveryBrowserTests'
```

用户管理 5/5、密码恢复 1/1 通过，两个命令均以 0 退出。浏览器实际点击重置后接口返回 HTTP 204。测试宿主关闭期间日志出现 Autofac `LifetimeScope` 的 `ObjectDisposedException`，未影响断言和进程退出码。本次未改动宿主。

前端在两端应用根目录分别按上文环境和命令重新安装、测试、检查类型与构建。IAM Admin 28 项、File Admin 15 项全部通过，均为零失败、零跳过。两端类型检查通过，分别转换 7923 和 7895 个模块，均生成 `dist/index.html`。使用 Python 核对 7 份文档的 71 个相对链接、4 段示例与实际页面，以及两端表单导出和测试的一致性。
