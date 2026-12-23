# 0012 统一出站 HTTP 客户端

## 背景与行为基线

[工单 11](../../../../.scratch/dotnet-framework/issues/11-http-client.md) 的前置为 03 `bd1d82d` 与 04 `f128dc2`，已核对验收和结构收口 `b067117`、基线 `ac45f34`、01 `a05f404`、02 `1607911` 的祖先关系。IAM API 向配置的 HTTPS Issuer 显式发送 Bearer，超时 10 秒。认证中心在撤销会话与审计提交后向已登记客户端发送 logout 表单，超时 4 秒，失败只记警告。两处重复配置禁止跳转和 Cookie。

## 内容与范围

在 framework 提取 IHttpClientFactory 命名客户端装配，支持独立超时配置和验证、脱敏日志、按明确 HTTPS 目标写入可信上下文。接入 IAM API 和认证中心。以工厂和伪远端验证超时、取消、头隔离、日志和 POST 发送次数，以真实 IAM HTTP 流程验证会话、失败通知和事务顺序。

## 不涉及范围

不自动复制入站凭据，不默认重试写入，不改 OAuth/OIDC、端点、持久化、事务或通知可靠性。入站身份验证、网关与下游往返归工单 12。

## 影响分析

新增技术库和独立单元测试，两个宿主直接引用该库。复用 .NET 共享框架、既有测试包和版本，无业务依赖和新增 ABP 模块。回退时先撤回宿主接入再移除项目。

## 名称调整

原定单数名称 Nexus.HttpClient 在 Nexus 下遮蔽了现有代码中的 System.Net.Http.HttpClient。单独编译复现 CS0118 后，与集成负责人确认使用 [Nexus.HttpClients](../../../../aspnet-core/framework/src/Nexus.HttpClients/README.md) 和 [Nexus.HttpClients.Tests](../../../../aspnet-core/framework/test/Nexus.HttpClients.Tests/README.md)。无需修改现有使用方的类型名或调整架构规则。

## 最终实施结果

[管理 API](../../../../aspnet-core/services/src/Nexus.Iam.HttpApi.Host/Program.cs) 与[认证中心](../../../../aspnet-core/services/src/Nexus.AuthServer/Authentication/LoginEndpoints.cs) 复用工厂、超时验证和出站处理器。移除框架默认日志中的 URL，保留类别和方法。Issuer 单独启用 HTTPS 精确源校验，从 ABP 当前上下文逐次读取关联 ID，拒绝预置同名头。logout 保持无关联值、无 Cookie 和单次发送。现有 OnCompleted 回调、警告及签名表单未改。

24 个项目构建 0 警告、0 错误。独测 12 项、通用架构 115 项通过。IAM 架构 4 项、真实宿主 2 项通过，以上均 0 失败、0 跳过。认证中心在下游模拟 503 后仍返回 204，提交后的会话与刷新授权保持已撤销。

同步 05 集成 `e1ab50f` 后，26 个项目构建 0 警告、0 错误。合并只涉及解决方案及两份 README 的新增条目。复验通用架构 121 项、客户端独测 12 项通过，0 失败、0 跳过。宿主回归沿用本单合并前的两组验收，浏览器及全量回归留给联合验收。
