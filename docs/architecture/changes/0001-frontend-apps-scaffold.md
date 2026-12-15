# 变更记录

## 1. 基本信息

- 变更编号：ARCH-CHG-0001
- 变更名称：前端应用工程搭建与 Vben 框架独立集成
- 变更类型：架构变更
- 当前状态：已完成
- 创建时间：2026-12-13
- 关联变更：`docs/modules/frontend/features/sso-login/changes/0001-sso-mock-login.md`（FUNC-CHG-0001）
- 关联架构决策（ADR）：`docs/architecture/decisions/0001-per-app-vben-vendoring.md`（ADR-0001）

## 2. 变更背景与原因

`apps/` 下仅有 `iam-admin`、`file-admin`、`sso` 三个 README，尚无任何可运行的工程。项目需要先搭建三个前端项目的基础工程：两个基于 Vben Admin v5 的管理后台（统一使用 Ant Design Vue）和一个独立的 SSO 登录页，并打通"未登录 → 跳转 SSO → 登录成功 → 携带 token 跳回"的最小闭环，为后续对接 IAM 后端提供基础。

Vben v5 是 Monorepo 框架，`@vben/*` 以 `workspace:*` 内部包提供，没有独立 npm 包或官方脚手架。因此必须先确定前端工程的集成方式（见 ADR-0001）。

## 3. 变更内容

- 在 `apps/iam-admin`、`apps/file-admin` 中分别建立独立 pnpm workspace 工程：
  - 私有拷贝 Vben v5.7.0 框架源码至各自的 `vendor/vben/`（packages、internal 子集、backend-mock）；
  - 引入 `apps/web-antd` 应用源码，统一使用 Ant Design Vue；
  - 配置独立端口、命名空间、Nitro mock 端口与 `/api` 代理。
- 新建 `apps/sso`：Vue3 + TS + Vite 登录页，开发期由 Vite 中间件提供 mock 登录 API（签发与 Vben mock 兼容的 JWT）。
- 两个 admin 应用接入 SSO：未登录跳转 SSO，回调时消费 token 并初始化登录态；登出回到 SSO。
- 建立前端模块文档、SSO 功能文档与 ADR；同步根 README、AGENTS.md 与各 app README。

## 4. 变更范围

### 4.1 涉及范围

- 涉及模块：前端应用（iam-admin、file-admin、sso）
- 涉及功能：应用工程初始化；mock SSO 登录跳转闭环
- 涉及组件：Vben v5.7.0 框架（vendor 拷贝）、Vben backend-mock、admin 路由守卫/登录态初始化、SSO 登录页与 dev mock API
- 涉及 API：`POST /api/sso/login`（dev-only mock）；沿用 Vben mock 的 `/api/user/info`、`/api/auth/codes`
- 涉及数据库：无
- 涉及基础设施：前端开发端口 5666/5667/5668，Nitro mock 端口 5321/5322

### 4.2 不涉及范围

- 真实 IAM / SSO 后端、OAuth2/OIDC 授权码流程
- 共享 Vben 包或根级 pnpm workspace
- `ai-assistant` 应用
- 删除或改造 Vben 本地登录页面（保留在代码中，但由路由守卫拦截至 SSO）
- 生产部署、CI/CD、容器与网关配置
- `.NET`、Python 后端任何改动

## 5. 影响分析

- 架构影响：新增两个独立前端 workspace + 一个 SSO 工程；`apps/` 开始承载真实代码。
- 模块依赖影响：前端应用之间无代码依赖；SSO 与 admin 通过 URL 跳转 + JWT 约定协作；不改变后端模块边界。
- API 兼容性影响：无既有 API；mock API 仅开发期可用，构建产物不包含。
- 数据结构及数据迁移影响：无。
- 现有功能影响：仓库此前无业务代码，无回归面。
- 权限与安全影响：mock token 通过 URL 传递，仅限本地开发；通过 redirect_uri origin 白名单、登录后立即清除 token、`Referrer-Policy` 降低泄漏面；生产必须替换。
- 性能影响：两个 admin 各自持有框架源码与 node_modules，磁盘与安装时间增加；开发端口相互隔离。

## 6. 设计方案

- 每个 admin 作为独立 pnpm workspace 根，`vendor/vben/` 私有保存 Vben 框架；详见 ADR-0001。
- Vben 版本固定 v5.7.0；mock 端口经 `application.nitroMockOptions.port` 覆盖；Vite 代理与 target/rewrite 配套。
- SSO 契约与登录态接入详见 `docs/modules/frontend/design.md` 与 `docs/modules/frontend/features/sso-login/design.md`。
- 端口：iam-admin 5666（mock 5321）、file-admin 5667（mock 5322）、sso 5668。

## 7. 约束与兼容性要求

- 必须保留的现有能力：三个 app README 描述的目标（登录跳转闭环）。
- 不允许修改的模块或接口：后端模块与模块边界；`vendor/vben` 源码保持上游原样（不引入私有补丁）。
- 向后兼容要求：无既有前端实现，不适用。
- 必须遵循的架构决策：ADR-0001（每应用私有 vendor）。
- 其他技术约束：Node 24 + pnpm 10.33.4；所有前端命令必须以 app 根目录为 CWD 执行（`findMonorepoRoot` 依赖 app 根 `pnpm-lock.yaml`）。

## 8. 实施任务

1. 变更记录与文档骨架（本记录、ADR、模块/功能文档）。
2. 下载 Vben v5.7.0，为两个 admin 建立 `vendor/vben/` 拷贝。
3. 改造 iam-admin（工程配置 + SSO 接入）。
4. 改造 file-admin（同上，独立端口/命名空间）。
5. 新建 sso 应用（登录页 + dev mock API）。
6. 安装依赖、typecheck、build。
7. 启动 dev，用 curl + Headless Chrome 验证 SSO 闭环与负向用例。
8. 更新根 README、AGENTS.md、apps/README 与各 app README，回填本记录。

## 9. 验证方案

- 单元测试：本期无前端单测基础设施，以类型检查与构建代替。
- 集成测试：curl 验证 SSO mock 登录、JWT 与 admin mock 兼容；Headless Chrome 验证未登录跳转、表单登录回跳、hash 深链、非法 redirect_uri、坏 token 与 mock 停止等场景。
- 回归测试：无既有功能；验证三个应用互不干扰、端口隔离。
- 架构约束测试：确认两个 admin 的 vendor 相互独立、无共享 workspace；构建产物不含 mock 密钥。
- 功能验收标准：两个 admin 均可完成"未登录 → SSO 登录 → 回到应用首页"的完整闭环；三个 app 均可 typecheck 与 build。

## 10. 最终实施结果

已按批准方案完成，两个 admin 与 SSO 应用的 mock 登录跳转闭环均通过验证。

- 实际变更内容：
  - `apps/iam-admin`、`apps/file-admin` 各自成为独立 pnpm workspace：私有 vendor Vben v5.7.0（各 26 个包 + `internal` 四项 + `backend-mock`），基于 `web-antd` 改造，统一使用 Ant Design Vue；独立命名空间、端口（5666/5667）、mock 端口（5321/5322）与 `/api` 代理。
  - `apps/sso`：Vue3 + TS + Vite 登录页（5668），dev-only `POST /api/sso/login` 中间件完成账号校验、redirect_uri origin 白名单、JWT 签发与回跳地址构造。
  - 两个 admin 完成 SSO 接入：守卫未登录/本地登录页跳转 SSO、bootstrap 消费并清除 URL token、登出与 401 回 SSO、失败回 SSO 带错误提示。
  - 新增前端模块文档、SSO 功能文档与 ADR-0001；同步根 README、AGENTS.md、`apps/README.md` 与各应用 README。
- 修改涉及的模块和文件：`apps/iam-admin/**`、`apps/file-admin/**`、`apps/sso/**`、`apps/README.md`、`README.md`、`AGENTS.md`、`docs/modules/frontend/**`、`docs/architecture/changes/**`、`docs/architecture/decisions/0001-per-app-vben-vendoring.md`。
- 测试结果：
  - 安装：三个应用 `pnpm install` 均成功（退出码 0），`vite-config`/`node-utils`/shared 等 stub 产物存在。
  - 类型检查：三个应用 `pnpm typecheck` 全部通过。
  - 构建：三个应用 `pnpm build` 全部成功；dist 中无 `access_token_secret`，sso dist 无 JWT 库实现；sso preview 下 `POST /api/sso/login` 返回 404。
  - API 集成检查（19 项）：SSO 登录成功、JWT 三段式与最小 claims、hash 回跳、跨应用 token 被两个 admin mock 接受、错误密码 401、非法/非白名单/userinfo 混淆 redirect_uri 400、缺失参数 400、GET 405、无 token 401，全部通过。
  - Headless Chrome + CDP（25 项，通过）：两个 admin 未登录跳转 SSO 与表单回跳、URL token 清除、`/user/info` 与 `/auth/codes` 200、命名空间存储；iam-admin hash 深链往返、登出回 SSO、坏 token 回 SSO 带提示且无循环；本地 `/auth/login` 被拦截；SSO 缺少 redirect_uri 提示并禁用提交、错误密码停留提示。
  - 端口隔离：5666/5667/5668 与 5321/5322 均按预期监听，停止后释放；三应用独立启动、互不影响。
- 与原计划的差异：
  - 为消除 Vben 源码在新版 Vue/vue-tsc 下的类型检查失败，将 `vue`、`vue-router`、`vue-tsc`、`@vue/compiler-sfc` 以 pnpm overrides 固定到 Vben v5.7.0 上游 lockfile 版本（3.5.34 / 5.0.7 / 3.3.1 / 3.5.34），并写入 workspace 注释。
  - 验证中发现并修复 SSO 失败路径竞态：登录态初始化失败时，并行请求的 401 可能在抑制标记清除后再次触发认证流程；改为仅在初始化成功时清除抑制标记，失败时保持到页面跳转。
  - 登出统一回 SSO 的基础地址（Vben layout 以 `logout(false)` 调用），而非登出前页面；与"登出回 SSO"的目标一致。
  - 测试计划 A-4 修正：admin 产物 About 页构建信息包含 backend-mock 依赖名 `jsonwebtoken`（非实现），sso 产物包含客户端 `fetch('/api/sso/login')` 路径，均属预期；F-7 因 Nitro mock 与 Vite 同进程而无法单独停止，改以坏 token 的初始化失败路径等价覆盖，已记录于测试计划。
  - GitHub 网络访问失败，未能记录上游 commit SHA；`VENDOR.md` 记录 tag v5.7.0、tarball 地址与复制清单。
- 遗留问题：
  - SSO 为本地 mock（账号写死、token 经 URL 传递），生产接入真实 IAM/OIDC 的迁移步骤已写入前端模块设计。
  - 两个 admin 各自持有 Vben vendor，后续框架升级需分别执行。
  - 上游 Vben 的 `StorageManager`（preferences 初始化）与 Vite configLoader 扩展名提示为非致命告警，vendor 未打补丁。
  - 本期未引入前端单元测试与 ESLint/格式化流水线。

## 11. 文档更新记录

- 2026-12-13：新增本变更记录、ADR-0001、前端模块设计、SSO 功能需求/设计/测试计划/API 契约与 FUNC-CHG-0001。
- 2026-12-13：新增 `apps/README.md`；更新根 `README.md`（apps 结构、`fast-api`、文档链接、前端技术栈与运行入口）。
- 2026-12-13：更新 `AGENTS.md`（apps 列表、前端约定、构建/测试入口）。
- 2026-12-13：回填本记录与 FUNC-CHG-0001 的实施结果和验证结论；按实际产物修正测试计划 A-4、F-5、F-7。

## 12. 关联信息

- 相关需求：apps/iam-admin、apps/file-admin、apps/sso 的 README.MD
- 相关架构决策：ADR-0001
- Git 分支：未初始化 Git 仓库
- Pull Request：无
- Git Commit：无
