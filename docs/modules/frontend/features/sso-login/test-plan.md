# SSO 登录跳转 测试计划

- 功能标识：`frontend/sso-login`
- 关联需求：`requirements.md`
- 关联设计：`design.md`
- 变更：FUNC-CHG-0001

## 1. 测试环境

- Node 24.19.0（nvm），corepack pnpm 10.33.4。
- 三个应用分别 `pnpm install` 后以各自目录为 CWD 启动：iam-admin 5666（mock 5321）、file-admin 5667（mock 5322）、sso 5668。
- 浏览器：Chrome / Edge 最新版；自动化使用 Headless Chrome + CDP（无需额外依赖）。

## 2. 自动化检查

| 编号 | 检查项 | 方法 | 通过标准 |
| --- | --- | --- | --- |
| A-1 | 依赖安装与 stub | 每个 app `pnpm install` | 退出码 0；`vendor/vben/internal/vite-config/dist/index.mjs` 等 stub 产物存在 |
| A-2 | 类型检查 | `pnpm typecheck` | 三个 app 均通过 |
| A-3 | 构建 | `pnpm build` | 三个 app 均成功 |
| A-4 | 产物无 mock 泄漏 | 在三个 dist 中检索 `access_token_secret`、`jsonwebtoken`；sso `pnpm preview` 后请求 `POST /api/sso/login`；核对 admin dist 中的 `sso_token` 与 sso dist 中的 `/api/sso/login` | 无 secret；sso dist 无 JWT 库实现，admin 仅在 About 页构建信息中出现依赖名（非实现）；preview 下接口 404；admin 产物中的 `sso_token` 仅为客户端清理逻辑、sso 产物仅含客户端 fetch 路径，均属预期 |
| A-5 | 端口隔离 | `curl` 三个前端根路径与两个 mock `/api/status?status=200` | 均 200，无端口串用 |

## 3. 功能用例

| 编号 | 场景 | 步骤 | 预期 |
| --- | --- | --- | --- |
| F-1 | 未登录访问首页 | 浏览器打开 `http://localhost:5666/` | 地址变为 SSO 登录页，`redirect_uri` 指向 admin |
| F-2 | 表单登录回跳 | 使用 `admin/123456` 提交 | 回到 admin 并渲染后台首页；URL 不含 `sso_token`；`/api/user/info`、`/api/auth/codes` 为 200 |
| F-3 | 深链保留 | 未登录访问 `http://localhost:5666/#/workspace`，登录 | 登录后仍位于 `/#/workspace` |
| F-4 | 两应用闭环 | 对 file-admin（5667/5322）重复 F-1～F-3 | 同 F-1～F-3 |
| F-5 | 登出 | 登录后点击用户头像 → 退出登录 → 确认 | 跳回 SSO 登录页；admin 本地无 token |
| F-6 | 凭证失效 | 篡改/伪造 token 后访问 admin | 初始化失败，回 SSO 且带错误提示，无白屏、无循环 |
| F-7 | 登录态初始化失败 | 单进程下无法单独停止 Nitro mock；以 F-6 的失败路径等价覆盖 | admin 回 SSO 并提示，无白屏、无循环 |

## 4. 负向与安全用例

| 编号 | 场景 | 步骤 | 预期 |
| --- | --- | --- | --- |
| N-1 | 错误密码 | SSO 提交 `admin/wrong` | 4xx；登录页提示，停留 |
| N-2 | 非法 redirect_uri | 直接请求 `POST /api/sso/login`，`redirect_uri=https://evil.example` | 400；无 token 返回 |
| N-3 | 非白名单端口 | `redirect_uri=http://localhost:9999/` | 400 |
| N-4 | userinfo 混淆 | `redirect_uri=http://evil.com@localhost:5666/` | 400 |
| N-5 | 缺失参数 | 缺 username/password/redirect_uri 分别提交 | 400 |
| N-6 | 缓存与日志 | 检查响应头与 dev server 输出 | `Cache-Control: no-store`；输出无 token |
| N-7 | 跨应用 token | 用 SSO 签发的 token 直接请求 admin mock `/api/user/info` | 200（验证 secret 与 claims 兼容） |
| N-8 | 本地登录页 | 未登录访问 `http://localhost:5666/#/auth/login` | 被守卫跳转 SSO，而非展示本地登录页 |

## 5. 回归范围

- 无既有前端功能，回归面为三个应用互相独立：分别启动、停止不影响其他应用；
- 反复登录/登出多次，不应出现 token 残留或跳转循环。

## 6. 执行命令（摘要）

```bash
export PATH="$HOME/.nvm/versions/node/v24.19.0/bin:$PATH"
export COREPACK_ENABLE_DOWNLOAD_PROMPT=0

for app in iam-admin file-admin sso; do
  (cd "apps/$app" && corepack pnpm install && corepack pnpm typecheck && corepack pnpm build)
done

# curl 冒烟
curl -sS -X POST http://localhost:5668/api/sso/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"admin","password":"123456","redirect_uri":"http://localhost:5666/"}'
```

## 7. 通过标准

- 第 2 节全部通过；
- F-1～F-7 在两个 admin 上全部通过；
- N-1～N-8 全部通过；
- 失败项需记录现象与原因，不得以"已知问题"掩盖未验证项。
