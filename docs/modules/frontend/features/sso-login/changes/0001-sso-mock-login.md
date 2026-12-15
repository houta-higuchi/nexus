# 变更记录

## 1. 基本信息

- 变更编号：FUNC-CHG-0001
- 变更名称：mock SSO 登录跳转闭环
- 变更类型：功能变更
- 当前状态：已完成
- 创建时间：2026-12-13
- 关联架构变更：ARCH-CHG-0001（`docs/architecture/changes/0001-frontend-apps-scaffold.md`）
- 所属功能：`docs/modules/frontend/features/sso-login/`

## 2. 变更背景与原因

三个前端应用首次落地，需先打通"未登录 → SSO 登录 → 跳回应用"的最小闭环。真实 IAM 尚未提供，本期以开发期 mock 登录接口 + 与 Vben mock 兼容的 JWT 实现，保证两个管理后台可以独立联调，并为后续替换真实 SSO 保留清晰契约。

## 3. 变更内容

- 新增 SSO 登录页与开发期 `POST /api/sso/login`（账号校验、redirect_uri 白名单、JWT 签发、回跳地址构造）。
- 两个 admin 接入 SSO：路由守卫未登录跳转、bootstrap 消费 URL token、登出回 SSO、401 重新认证回 SSO。
- 新增 `src/utils/sso.ts` 与相关环境变量；调整 mock 端口与代理（5321/5322）。
- 新增功能文档与 API 契约。

## 4. 变更范围

### 4.1 涉及范围

- 模块：`frontend`
- 应用：`apps/sso`、`apps/iam-admin`、`apps/file-admin`
- 组件：SSO 登录页、SSO dev 中间件、admin 路由守卫/登录态初始化/登出
- API：`POST /api/sso/login`（dev-only）；只读依赖 `/api/user/info`、`/api/auth/codes`
- 数据：无

### 4.2 不涉及范围

- 真实 OAuth2/OIDC、刷新令牌、单点登出
- 后端 IAM 的登录接口与用户模型
- 本地登录页删除
- 生产部署与安全加固

## 5. 影响分析

- 架构影响：admin 登录入口由本地页改为外部 SSO，认证协作方式成为前端模块的基础约定。
- 模块依赖影响：SSO 与 admin 无代码依赖，仅通过 URL 与开发期 JWT 约定耦合。
- API 兼容性影响：新增 dev-only 接口；沿用 Vben mock 的用户接口。
- 现有功能影响：本地 `/auth/login` 被守卫重定向；登出行为改变。
- 安全影响：mock token 经 URL 传递，使用后立即清除；白名单防开放重定向；mock 不进入产物。

## 6. 设计方案

见 `docs/modules/frontend/features/sso-login/design.md` 与 `api-contract.yaml`。要点：

- 服务端校验 redirect_uri origin 白名单（localhost/127.0.0.1 的 5666/5667）。
- JWT claims 最小化（username/iat/exp，2h），secret 与 Vben backend-mock 一致。
- token 以 `sso_token` 查询参数追加到回跳地址（兼容 hash 路由）。
- admin 在路由安装前消费 token 并初始化用户态；失败回 SSO 防白屏/循环。

## 7. 约束与兼容性要求

- 不修改 Vben vendor 源码。
- 三个应用命令均须以 app 根目录为 CWD 执行。
- 开发端口固定：5666/5667/5668，mock 5321/5322。
- mock 账号与 Vben 内置账号保持一致。

## 8. 实施任务

1. 文档与契约（本记录、需求/设计/测试计划、API 契约）。
2. SSO 工程与 dev mock API。
3. 两个 admin 的 SSO 接入与 env/代理调整。
4. 依赖安装与类型检查、构建。
5. 联调验证（curl + Headless Chrome），回填结果。

## 9. 验证方案

按 `test-plan.md` 执行：A-1～A-5 自动化检查，F-1～F-7 功能用例（两个 admin），N-1～N-8 负向与安全用例。

## 10. 最终实施结果

已按批准方案完成 mock SSO 闭环并通过验证。

- 实际变更内容：
  - `apps/sso`：登录页（错误提示、loading、非法 redirect_uri 禁用提交、失败信息清理）；`dev/sso-mock.ts` 实现 `POST /api/sso/login`，服务端校验账号与 redirect_uri origin 白名单（localhost/127.0.0.1 的 5666/5667，仅 http/https，拒绝 userinfo），签发 `username/iat/exp`（2h）JWT，用 URL API 在 hash 前追加 `sso_token`，响应 `Cache-Control: no-store` 且不记录 token。
  - `apps/iam-admin`、`apps/file-admin`：新增 `src/utils/sso.ts`；bootstrap 在安装路由前消费并清除 URL token，初始化 user/access codes，失败回 SSO 带 `sso_error`；守卫拦截未登录（含本地 `/auth/login`）；登出与 401 回 SSO；请求拦截器在 SSO 初始化期间抑制重复认证。
  - 两个 admin 配置独立 `.env` 命名空间、mock 端口与代理，删除百度统计、增加 `Referrer-Policy: no-referrer`。
- 修改涉及的模块和文件：`apps/sso/**`、`apps/iam-admin/src/{bootstrap.ts,router/guard.ts,store/auth.ts,api/request.ts,utils/sso.ts}` 及配置文件、`apps/file-admin` 同名文件、相关文档。
- 测试结果：
  - 功能（25 项浏览器断言全部通过）：两个 admin 未登录跳转 SSO → 表单 `admin/123456` 登录 → 回跳并渲染后台；URL 不含 `sso_token`；`/api/user/info`、`/api/auth/codes` 200；iam-admin hash 深链 `/#/workspace` 往返保留；登出经确认后回 SSO 且 `redirect_uri` 指向应用、无错误标记；坏 token 回 SSO 提示"登录状态已失效"，无白屏与循环；本地 `/auth/login` 被拦截；SSO 缺少 redirect_uri 提示并禁用提交、错误密码停留提示。
  - 安全与负向（19 项 API 断言全部通过）：非法/非白名单端口/userinfo 混淆 redirect_uri 均 400；缺失参数 400；GET 405；错误密码 401；无 token/坏 token 401；SSO 签发 token 被两个 admin mock 接受；响应 `no-store`；JWT claims 仅 username/iat/exp。
  - 构建产物：无 `access_token_secret`；sso dist 无 JWT 库实现，preview 下 `POST /api/sso/login` 404。
  - 两个 admin 与 sso 的 typecheck、build 全部通过。
- 与原计划的差异：
  - 初始化失败路径发现竞态并修正：抑制标记仅在成功时解除；失败时保持至跳转，避免并行 401 触发 `useAuthStore`（此时路由尚未安装）。
  - 登出采用 SSO 基础回跳地址（Vben layout 以 `logout(false)` 调用），不保留登出前深链。
  - 测试计划 A-4 按实际产物修正（`sso_token`/`/api/sso/login` 字符串在客户端产物中属预期；admin About 构建信息含依赖名 `jsonwebtoken` 非实现）；F-7 因 mock 与开发服务器同进程，改以坏 token 的初始化失败路径等价覆盖。
  - 因上游类型兼容性，admin 的 Vue 相关依赖按 Vben v5.7.0 lockfile 固定版本（详见 ARCH-CHG-0001）。
- 遗留问题：
  - 账号写死、token 经 URL 传递，仅限本地开发；生产需替换为真实 IAM/OIDC 授权码流程（迁移步骤见模块设计与功能设计文档）。
  - 未实现刷新令牌与单点登出（本期非目标）。

## 11. 文档更新记录

- 2026-12-13：新增需求、设计、测试计划、API 契约与本变更记录。
- 2026-12-13：更新前端模块设计中的 SSO 概览、开发约定与生产迁移说明。
- 2026-12-13：回填实施结果；修正测试计划 A-4、F-5、F-7 的执行方法。

## 12. 关联信息

- 关联需求：`apps/*/README.MD`
- 关联架构变更：ARCH-CHG-0001
- 关联 ADR：ADR-0001
- Git：未初始化仓库
