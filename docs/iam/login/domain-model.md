# IAM 领域模型

[术语](GLOSSARY.md) · [需求](requirements.md) · [技术设计](design.md)

## 关系和所有权

以下是业务关系。具体存储由 ABP 模型与迁移决定，图中的关联不要求逐一建表。

```mermaid
erDiagram
    User }o--o{ Role : assigned
    Role }o--o{ Application : grants_entry
    Role }o--o{ Permission : grants_action
    Application ||--o{ OAuthClient : registers
    User ||--o{ SsoSession : authenticates
    SsoSession ||--o{ AppSession : establishes
    OAuthClient ||--o{ AppSession : identifies
```

| 对象 | 归属与约束 |
| --- | --- |
| 用户、角色、成员关系 | 复用 ABP Identity。扩展字段按需添加。最后登录时间只在完成所有认证步骤后更新。 |
| 业务应用 | IAM 维护标识、名称、图标、首页及启用状态。门户展示与授权使用业务应用身份。 |
| OAuth 客户端 | 复用 OpenIddict。Client ID 唯一，关联一个应用，维护名称、启停、精确回调地址、登出回调和允许的 Scope。首期只允许 Web BFF 的批准流程。密钥生成后只显示一次，后续通过轮换替换。 |
| 权限 | 业务模块发布权限名称，IAM 通过 ABP Permission Management 分配给角色。应用访问授权和功能授权独立判断。 |
| 会话 | 统一会话关联用户及浏览器，应用会话关联客户端与统一会话。多设备下按会话标识定向撤销，不能仅凭用户名判断当前设备。 |
| 审计 | 优先复用 ABP 安全日志和操作审计，按关联请求 ID 追踪操作。权限变更不能抹掉历史。 |

## 授权示例

假设张三拥有“文件访客”和“上传员”两个角色。前者允许进入 File 并查看文件，后者授予上传权限。下表用示例权限说明规则，不要求首期实现文件上传。

| 变化 | 进入 File | 上传 | 进入 IAM |
| --- | --- | --- | --- |
| 两个角色均有效 | 允许 | 允许 | 拒绝 |
| 只保留文件访客 | 允许 | 拒绝 | 拒绝 |
| 只保留上传员 | 拒绝 | 拒绝 | 拒绝 |
| 两个角色均有效，但 File 已停用 | 拒绝 | 拒绝 | 拒绝 |

先检查账号、会话、应用和客户端状态，再检查应用访问权和具体操作权限。任何一项不满足即拒绝。禁止把 OAuth Scope 当作用户的角色授权。

## 必须覆盖的状态变化

- **撤销角色**后重新计算所有剩余角色的并集。其他角色仍授予相同权限时应继续允许。
- **浏览器 A 登出**后，A 内 IAM 和 File 均失效，浏览器 B 保持有效。禁用账号则同时撤销 A、B。
- **最后管理员保护**覆盖用户、角色和授权变更。并发撤销两名管理员时仍须至少保留一名有效管理员。
- **客户端停用**只影响该客户端。停用业务应用时其下所有客户端均不能继续访问。
