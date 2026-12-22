# 第三个应用接入

## 背景
工单 16 要求验证 R01、R02、R10、R16。接入方需要在运行中的认证中心登记一个新的站点并完成统一登录。

## 内容与范围
增加 Desk 静态示例、接入指南与 Playwright 集成测试。通过管理 API、独立 HTTPS 网关和同源 BFF 观察授权、深链、跨域免登、主机校验、客户端运维与统一登出。

## 不涉及范围
SSO 改版、文件业务、新增部署单元、可视化网关管理。

## 影响分析
沿用现有公开契约，不新增跨模块依赖。测试使用独立容器、随机端口和测试凭据。

## 最终实施结果
新增 [Desk 接入指南](../third-client.md)、静态测试页和第三客户端浏览器集成测试。通过已启动的 IAM 网关登记 Desk 和 desk-one，独立启动 Desk HTTPS 网关。先验证无权拒绝，再通过角色 API 授予 Desk.Access，验证免登返回查询与片段、当前用户和本站权限、未知 Host 与未配置代理拒绝。轮换时验证旧密钥换码失败，重启 Desk 使用新密钥，停用时确认 IAM 仍可用，重新启用后从 Desk 退出并检查两站均为 401。无需更改认证中心、SSO 或后台前端源码。

- 工单 07、10、11 均已合入。按工单 16 测试边界使用真实网关、Chrome、PostgreSQL 和 Redis，浏览器以本地 DNS 映射和开发证书访问测试域名，不验证生产 DNS 或证书链。
- 在 aspnet-core 设置 `DOTNET_PROCESSOR_COUNT=2`，执行 `NEXUS_BROWSER=1 dotnet test Nexus.slnx --filter FullyQualifiedName~ThirdClientTests`。最初空白示例只有 Desk 文本，403 断言失败，接入用户与登录接口后通过至退出按钮缺失。补齐同源退出后，`dotnet build Nexus.slnx` 零警告零错误，`NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~ThirdClientTests|FullyQualifiedName~RegistrationTests'` 通过 5 项。
- 按协调分工，仅运行受影响的测试，整套回归由工单 17 执行。复用与源码一致的 13 工作树前端产物，快进合入 12 后改用 12 工作树的产物，均不提交。
- 合入 bfec209 后按相同命令复验，构建零警告零错误，5 项全部通过。检查文档目录、本地链接与 `git diff --cached --check`，均通过。
