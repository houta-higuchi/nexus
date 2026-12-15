# SSO 登录 测试计划

- 功能标识：`frontend/sso-login`
- 状态：当前有效（随 ARCH-CHG-0009 同步）
- 关联需求：[requirements.md](requirements.md)
- 关联设计：[design.md](design.md)
- 关联 API 契约：[api-contract.yaml](api-contract.yaml)
- 关联变更：ARCH-CHG-0009（[变更记录](../../../../architecture/changes/0009-iam-sso-login-and-management.md)）

## 1. 测试环境

- 仓库根目录执行 .NET 后端构建与测试（需 .NET 8 SDK）；前端命令须在各自应用根目录（`apps/iam-admin`、`apps/file-admin`、`apps/sso`）执行（Node `^24` + pnpm `10.33.4`，经 corepack 启用）。
- 后端测试使用内存/临时 SQLite 与 `Microsoft.AspNetCore.Mvc.Testing`（`WebApplicationFactory<Program>`），不依赖外部数据库或网络。
- 测试执行、证据与裁决只通过工作流测试证据工具链：runner（`.claude/workflow/tools/test-evidence/runner.py`）执行 profile，reducer（`.claude/workflow/tools/test-evidence/reducer.py`）生成 `evidence-summary.json`；不接受直接命令、手写哈希或口头 PASS。

## 2. 自动化检查（四类）

| 类型 | 编号前缀 | 覆盖方式 |
| --- | --- | --- |
| Unit Test | `TC-U-*` | `Nexus.Iam.Tests`（xUnit）：密码哈希、令牌签发与校验、授权码/会话/撤销逻辑、参数校验 |
| Integration Test | `TC-I-*` | `Nexus.Iam.IntegrationTests`（xUnit + WebApplicationFactory）：登录、授权码 + PKCE、令牌、userinfo、登出、用户/应用管理 API、撤销与边界 |
| Static Analysis | `TC-SA-*` | 文档与残留静态检查（文档关键词/禁用残留字符串/相对链接有效性、受保护历史文档未修改、前端产物不含签名密钥或旧 mock 接口等） |
| Build Verification | `TC-BV-*` | `dotnet build aspnet-core/Nexus.Iam.sln`；前端 `corepack pnpm typecheck` 与 `corepack pnpm build` |

- 后端测试命令：
  - `dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj`
  - `dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj`
- 不引入前端单元测试框架或 E2E 框架（非目标）。

## 3. 后端覆盖范围

- 认证：`POST /api/auth/login` 成功返回 `redirectUrl` 与 SSO 会话 Cookie；错误密码、禁用用户、非法 `returnTo`、字段校验失败返回对应错误码；`POST /api/auth/logout` 撤销当前令牌与 SSO 会话。
- 授权：`GET /api/oauth/authorize` 无会话 302 到 SSO 登录页；非法 `client_id` / 未登记 `redirect_uri` / 非法 `state` / 非 `S256` PKCE 返回 400 OAuth 错误且不跳转；有效会话签发一次性授权码并 302 回 `redirect_uri`（URL 不含令牌）。
- 令牌：`POST /api/oauth/token` 正确交换 `access_token` 与 `id_token`（HS256，`typ`、`token_use`、`iss`/`sub`/`aud`/`nonce`/`at_hash`/`sid` 等 claims 正确）；授权码重放、过期、跨客户端、PKCE 校验失败返回 400 `invalid_grant`；`refresh_token` 等其它 grant type 返回 400 `unsupported_grant_type`。
- 用户信息与管理：`GET /api/oauth/userinfo` 校验 Bearer access token（拒绝 id_token、过期、已撤销、`TokenVersion` 不匹配）；`/api/users`、`/api/apps` 增删查改与 `{id}/password` 重置密码、分页检索、错误码（40001/40101/40401/40901）、未认证 401。
- 撤销与安全：登出后旧令牌 401；禁用/重置密码后旧令牌与未使用授权码失效；删除用户后旧令牌 401；`iam_apps` 变更不影响登录授权；签名密钥不入库；响应 `Cache-Control: no-store`；种子幂等。
- 配置校验：`IamOptionsValidator` 启动 fail-fast（非 Development 使用开发默认密钥、密钥长度不足 32 字节等）。

## 4. 前端与文档回归范围

- `apps/iam-admin`：登录接入（授权跳转、回调交换、401 重新授权、登出）、`/iam/users` 与 `/iam/apps` 页面与 API 封装；`corepack pnpm typecheck`、`corepack pnpm build`。
- `apps/file-admin`：登录接入与既有路由功能；`corepack pnpm typecheck`、`corepack pnpm build`。
- `apps/sso`：登录页表单与错误处理；`corepack pnpm typecheck`、`corepack pnpm build`。
- 文档同步：IAM 模块设计、架构文档（overview / module-boundaries / technology-stack）、前端模块与 SSO 登录文档、根 README、`aspnet-core/README.md`、`apps/README.md`、`apps/sso/README.MD` 的关键词/链接/禁用残留检查。

## 5. 执行命令摘要

```bash
# 后端（仓库根目录）
dotnet build aspnet-core/Nexus.Iam.sln
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.Tests/Nexus.Iam.Tests.csproj --logger trx
dotnet test aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj --logger trx
dotnet run --project aspnet-core/services/Nexus.Iam.HttpApi.Host

# 前端（各自应用根目录）
cd apps/iam-admin && corepack pnpm install && corepack pnpm typecheck && corepack pnpm build
cd apps/file-admin && corepack pnpm install && corepack pnpm typecheck && corepack pnpm build
cd apps/sso && corepack pnpm install && corepack pnpm typecheck && corepack pnpm build

# 测试证据（仅 runner/reducer）
python3 .claude/workflow/tools/test-evidence/runner.py --manifest docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json --approved-manifest-sha256 <manifest_sha256> --profile <profile_id> --phase <red|green|final> --evidence-dir .claude/workflow/evidence/ARCH-CHG-0009 --repo-root . --change-id ARCH-CHG-0009
python3 .claude/workflow/tools/test-evidence/reducer.py --manifest docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json --approved-manifest-sha256 <manifest_sha256> --evidence-dir .claude/workflow/evidence/ARCH-CHG-0009 --repo-root .
```

## 6. 已知验收边界

- **浏览器 UI 行为不做端到端自动化**（已获人工确认接受该边界）：AC-S20/AC-S21/AC-S23/AC-S24/AC-S25/AC-S26/AC-S27 的浏览器交互行为仅由后端 Integration Test（同契约的 API 行为）+ Static Analysis + Build Verification/typecheck 间接覆盖；真实浏览器中的页面交互、Cookie 行为与前端运行时行为未被自动化测试直接验证，该缺口如实记录且不阻塞验收。
- **id_token 前端验签限制**：前端只做结构/claims/nonce/at_hash 校验，无 JWKS/发现文档，不做密码学验签；id_token 仅用于界面展示，API 访问只认后端校验的 access token。
- **不提供刷新令牌、SLO、发现文档、同意页**：相关路径以负向测试（如 `grant_type=refresh_token` 返回 400）验证「明确不支持」。
- **无手工测试与 `UNVERIFIED` 结论**：所有用例归入四类自动化测试；无法由四类覆盖的必需验收须返回 `needs_input` 而非人工替代。

## 7. 通过标准

- 每个 Plan 步骤的 red 与 green profile 均由 runner 执行并经 reducer 裁决为 `RED_OK` / `GREEN_OK`；最终验证全部 final profile 裁决为 `FINAL_PASS`（`evidence-summary.json` 为唯一裁决来源）。
- 任一失败、`BLOCKED` 或 `INCOMPLETE` 均不得宣称通过；缺少工程/adapter/可验证环境时如实记为 `BLOCKED`，不伪造证据。

## 关联文档

| 文档 | 说明 |
| --- | --- |
| [SSO 登录需求](requirements.md) | 需求与验收标准 |
| [SSO 登录设计](design.md) | 前端与后端交互设计 |
| [SSO 登录 API 契约](api-contract.yaml) | 接口摘要 |
| [变更记录 ARCH-CHG-0009](../../../../architecture/changes/0009-iam-sso-login-and-management.md) | 需求、设计与实施记录 |
| [变更级测试用例](../../../../architecture/changes/0009-iam-sso-login-and-management.test-cases.md) | 用例清单与验收追踪 |
| [IAM 模块设计](../../../iam/design.md) | IAM 后端设计与配置 |
| [前端模块设计](../../design.md) | 前端模块总览 |
| [测试策略](../../../../development/testing-strategy.md) | 四类测试与证据规则 |
