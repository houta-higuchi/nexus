# 0004 统一身份认证

## 变更背景与内容
工单 02 需要真实 OIDC 授权码登录与兑换，接入 ABP Identity、OpenIddict、角色授权和认证审计。

## 变更范围
IAM 模块、AuthServer、解决方案和集成测试。

## 不涉及范围
BFF、Vue、统一会话生命周期、改密及 MFA 流程。需额外步骤时禁止签发。

## 影响分析
新增 OpenIddict 服务端依赖，复用 PostgreSQL。部署需提供证书、密钥目录和颁发者。

## 最终实施结果
已实现 [AuthServer](../../../../aspnet-core/services/Nexus.AuthServer/README.md) 授权、登录、令牌兑换和认证审计。需要额外认证步骤时返回 409。普通用户通过角色取得应用访问权。系统管理员改密和 TOTP、锁定和限流按后续工单实现。

在 aspnet-core 目录运行 `dotnet test Nexus.slnx --no-restore --filter FullyQualifiedName~AuthorizationTests`，验证授权码一次性、满一分钟过期、PKCE、客户端凭据、访问令牌 15 分钟与刷新令牌 8 小时、审计和最后登录时间。补充停用应用验证和登录事务提交后，由合并方运行 `dotnet test Nexus.slnx`，构建及 2 项集成测试通过。测试使用 PostgreSQL 容器和测试密钥，未验证生产证书部署。
