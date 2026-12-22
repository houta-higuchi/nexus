# IAM 空环境初始化

在 aspnet-core 目录使用 .NET 10 LTS（验证 SDK 10.0.107）、ABP 10.7.1、Docker Compose v2。开发容器仅监听本机，Redis 无密码，仅用于本地。首次创建 PostgreSQL 卷时注入 POSTGRES_PASSWORD，复用卷时保持原值。

```sh
docker compose up -d
docker compose exec postgres pg_isready -U postgres
docker compose exec redis redis-cli ping
dotnet build Nexus.slnx
dotnet test Nexus.slnx
dotnet run --project services/Nexus.DbMigrator
```

通过部署环境注入 ConnectionStrings__Default（本地数据库 nexus_iam，用户 postgres，默认端口 5432）。首次部署另需 AdminPassword（15～128 位）、IAM__Home 和 File__Home（两个不同的 HTTPS 源）、IAM__Secret 和 File__Secret（独立随机客户端密钥）。禁止提交凭据。回调路径为 /bff/callback，登出返回应用根路径。串行运行迁移程序，完成后撤下首次部署凭据。业务宿主不得执行迁移或种子初始化。

迁移完成后可执行 `dotnet run --project services/Nexus.Iam.HttpApi.Host` 启动 IAM API 宿主。为宿主注入同一 ConnectionStrings__Default 和 Issuer（认证中心 HTTPS 根地址，带尾斜线）。网关设置 IAM__Api 指向该宿主的 HTTPS 源。宿主须信任认证中心证书，并能访问 /auth/session。

## IAM 用户管理

网关在同源 /api/iam/users 转发访问令牌。后端独立校验 IAM 会话和当前 IAM.Users 授权。缺少有效凭据返回 401，无权返回 403。前端写请求携带 X-Nexus-CSRF（值 1）。管理员请求使用以下约定。

| 方法与路径（相对 /api/iam/users） | 请求与结果 |
| --- | --- |
| GET | userName 按用户名包含匹配，忽略大小写。page 从 1 开始，pageSize 默认 20，上限 100。返回 total 和 items。 |
| POST | JSON 包含 userName、name、password，可选 email 和 phoneNumber。 |
| PUT /{id} | 更新同一组资料，省略可选项表示清空。此操作不修改密码。 |
| PUT /{id}/active | JSON 字段 isActive 为布尔值。停用会撤销所有会话，启用后需重新登录。 |
| DELETE /{id} | 软删除并撤销会话。 |

写入成功返回 204，输入无效返回 400，用户不存在返回 404，唯一性或最后管理员冲突返回 409。ABP 需要非空邮箱，未填写时内部使用用户 ID 加 @nexus.invalid，API 映射为 null。升级前检查未删除用户中重复的规范化用户名、邮箱及非空手机号，处理冲突后再运行迁移。

## 最后一名系统管理员的离线恢复

仅限有部署和数据库访问权的运维人员。确认该用户是唯一启用的系统管理员，停止业务入口后通过受限环境临时注入 ConnectionStrings__Default 和新的 RecoveryPassword（15～128 个字符，避免常见弱密码）。执行 `dotnet run --project services/Nexus.DbMigrator -- recover-admin admin`，将末尾的 admin 替换为实际用户名。不要把口令写入命令行。此模式不执行迁移或种子初始化。

完成后立即撤下临时口令配置，恢复服务。通过安全渠道把临时密码交给管理员，下次登录需改密并重新绑定验证器。旧会话、旧密钥和旧恢复码均失效。核查安全日志 OfflineAdminRecovery 中的执行账号和目标用户 ID。

## IAM 全局角色

同源 /api/iam/roles 使用与用户管理相同的认证和 CSRF 约定，要求 IAM.Access 和 IAM.Roles。

| 方法与路径（相对 /api/iam/roles） | 请求与结果 |
| --- | --- |
| GET | 返回角色数组，每项包含 id、name、permissions。 |
| GET /permissions | 返回可用权限码数组，应用访问权由已登记应用标识加 .Access 构成。 |
| POST | 提供 name（1～64 个字符）和 permissions（权限码数组，可为空）。 |
| PUT /{id} | 用 permissions 替换授权。角色名是 ABP 授权键，创建后固定。 |
| DELETE /{id} | 删除角色及对应授权。 |

PUT /api/iam/users/{id}/roles 另需 IAM.Users。提供 roles（角色名数组），空数组清空，重复项合并。未知角色或权限码返回 400。内置系统管理员角色不能删除或改写授权，并发撤销成员时必须保留有效管理员，否则返回 409。成功写入返回 204，变更写入 Identity 安全日志。角色授权取并集，OAuth Scope 不授予用户权限。每次请求通过 PostgreSQL 确认当前授权，无需 Redis 持有权限副本。
