# SSO 登录跳转 需求说明

- 功能标识：`frontend/sso-login`
- 状态：已批准（mock 闭环）
- 关联变更：FUNC-CHG-0001（`changes/0001-sso-mock-login.md`）
- 关联架构变更：ARCH-CHG-0001

## 1. 背景与目标

Nexus 的两个管理后台（iam-admin、file-admin）不做本地登录，统一由通用 SSO 登录页完成认证。本期无真实 IAM 后端，先在本地开发环境打通"未登录 → SSO 登录 → 携带凭证回到应用"的完整闭环，作为后续对接真实 SSO 的骨架。

## 2. 用户角色

- 管理员用户：需要登录 IAM / 文件管理后台。
- 开发者：在本地启动三个应用进行联调。

## 3. 用户故事

1. 作为未登录用户，我访问后台任意页面（含深链），应被带到 SSO 登录页，而不是看到本地登录页或空白页。
2. 作为用户，我在 SSO 登录页输入正确账号密码后，应回到我最初访问的页面。
3. 作为用户，我登出或凭证失效后，应回到 SSO 登录页可重新登录。
4. 作为开发者，我用与 admin mock 一致的测试账号即可完成上述流程，无需真实后端。

## 4. 功能需求

### FR-1 未登录跳转

- admin 路由守卫检测到无 access token 时，跳转 SSO 登录页（外部地址），并携带 `redirect_uri` 为当前页面的绝对地址。
- 需覆盖本地 `/auth/login` 等核心路由：即使访问这些本地登录地址，也应转到 SSO。
- 深链（含 hash 路由路径）必须保留。

### FR-2 SSO 登录

- SSO 登录页提供账号、密码输入与提交按钮，展示开发测试账号提示。
- 提交中显示 loading 并禁用重复提交；失败时展示可读错误，不自动重试。
- 仅当 `redirect_uri` 通过服务端校验时才允许登录并返回跳转地址。

### FR-3 凭证签发与回跳

- 开发期 mock 接口 `POST /api/sso/login` 校验账号密码（Vben mock 内置账号），成功后签发 HS256 JWT（claims 仅 `username/iat/exp`，有效期约 2 小时）。
- 跳转地址由服务端构造：在 `redirect_uri` 上追加 `sso_token` 查询参数，兼容 hash 路由。
- 浏览器使用 `location.replace` 跳回，避免登录页留在回退历史。

### FR-4 回跳消费

- admin 在应用初始化阶段（路由安装前）读取 `sso_token`，立即从地址栏清除（不新增历史记录），暂存 token。
- 使用 `GET /api/user/info` 与 `GET /api/auth/codes` 校验并初始化用户态；成功后进入目标页面。
- 初始化失败（坏 token、mock 不可用）时清除本地状态并跳回 SSO，携带 `sso_error` 标记供登录页提示；不得出现白屏或跳转循环。

### FR-5 登出与失效

- 用户主动登出后跳转 SSO。
- 请求返回 401 触发重新认证时，同样回到 SSO。

### FR-6 redirect_uri 白名单

- mock 登录接口仅接受 `http://localhost:5666|5667`、`http://127.0.0.1:5666|5667` 的 `redirect_uri`（精确匹配 origin，仅 http/https，拒绝携带 userinfo 的 URL）。
- 校验失败返回 4xx，登录页展示错误且不跳转。

### FR-7 开发环境隔离

- mock 登录 API 仅随 SSO 的 Vite dev server 提供（`apply: 'serve'`），生产构建不包含。
- 响应带 `Cache-Control: no-store`；服务端与前端均不得把 token 写入日志。

## 5. 非功能需求

- 安全：控制跳转目标域名，降低开放重定向风险；token 用后即从 URL 清除；页面设置 `Referrer-Policy: no-referrer`。
- 兼容：Chrome / Edge 最新版本；hash 路由；深链往返一致。
- 可维护：SSO 契约独立文档化（`api-contract.yaml`），后续替换真实 IAM 时按文档迁移。
- 环境：Node 24 + pnpm 10.33.4；三个应用端口固定（5666/5667/5668）。

## 6. 验收标准

1. 无 token 访问 `iam-admin` / `file-admin` 任意路由 → 浏览器地址变为 SSO 登录页，`redirect_uri` 指向原目标页面。
2. 使用 `admin/123456` 登录 → 回到目标应用并渲染后台页面，URL 中不再包含 `sso_token`。
3. 深链（如 `/#/workspace`）登录后仍停留在该路径。
4. 登出后回到 SSO 登录页。
5. 非法 `redirect_uri`、错误密码返回明确错误；错误 token 回 SSO 且不循环。
6. 两个 admin 均可 `pnpm typecheck`、`pnpm build`；构建产物不含 mock 登录接口与签名 secret。

## 7. 非目标

- 真实 OAuth2/OIDC 授权码流程、刷新令牌、单点登出广播
- 用户注册、找回密码、验证码、MFA
- 多租户、租户选择
- 生产部署与安全加固（HTTPS、网关、CSP 等）
- 前端单元测试框架
