# 0101 发布首份权限清单

## 变更背景

按[实施批准](0002-implementation.md)和[工单 01](../../../../.scratch/iam-authorization/issues/01-publish-manifest.md)，IAM 需要面向异构模块的清单登记能力，首个用例为隔离商品示例。

## 变更内容

接入限定应用与模块的发布凭据，验证首发清单、原子保存应用目录版本和模块定义，支持当前清单幂等重放。管理员按应用、模块与编码查询，安全日志记录发布结果。

## 变更范围

IAM 六层、EF Core 增量迁移、集成测试、静态契约检查及注册说明。

## 不涉及范围

不扫描程序集，不上线商品服务，不发放通用机器身份，不修改角色、网关或共享数据库。清单升级、路由冲突分析与通知由后续工单承担。

## 影响分析

沿用现有 PostgreSQL、IAM 应用登记与安全审计，无跨模块内部依赖。只新增目录表，按应用串行化写入，未配置发布身份时拒绝。管理员查询仍受 IAM 权限保护。

## 验证边界

T01 对照 OpenAPI 检查注册示例与版本格式，不代替 HTTP 行为。T02 经发布协议及管理员目录、角色与审计接口观察真实 IAM 双实例和隔离 PostgreSQL 的状态，不涉及网关决策与运行时商品查询。T21 构建并执行受影响测试和架构检查。

## 最终实施结果

已按本工单范围实现并验证，无范围调整。已实现 [PUT 发布协议和管理员查询](../registration.md#首发部署与目录查询)、目录表与迁移、清单校验以及安全日志。沿用现有宿主的单租户范围。发布凭据只按部署配置中的摘要和归属校验，未向角色添加权限或签发机器身份。完整清单按模块版本保存在 jsonb 列，数据库唯一约束分别保护应用 revision 与模块版本。

测试先复现目录不存在、认证失败返回 500 以及双实例重放返回 409。补齐显式控制器、发布协议错误映射与事务内重放判断。验证过程使用临时 PostgreSQL 容器和测试凭据。

### 验证结果

- T01 Static Analysis 使用[协议检查](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py)验证 OpenAPI、订单与商品清单、版本响应及通知样例，覆盖清单伪造归属、API 缺项、字段类型或分类缺失、用途缺项等反例。Markdown 相对链接和 git diff 空白检查通过。
- T02 Integration Test 先分别运行 [ManifestTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/ManifestTests.cs)。确认无权读取返回 403，缺失或普通会话凭据返回 401，未绑定模块返回 403，13 组非法声明均返回 400，目录保持为空。首次发布后按三类编码读取完整清单，角色授权不变。两实例并发同内容不同属性顺序均取得 r1，仅一次激活。跨模块请求返回 403，同版改内容返回 409，原目录与授权不变，审计可辨别身份、归属、重放与拒绝。
- T21 Build Verification 在 aspnet-core 下执行 `dotnet restore Nexus.slnx`、`dotnet build Nexus.slnx --no-restore -m:1`，0 警告、0 错误。执行 `dotnet test <项目> --no-build -m:1`，通用架构 158 项，IAM Domain 13 项、Application 20 项、EntityFrameworkCore 5 项均通过。
- IAM 集成工程以 `--no-build -m:1` 和筛选条件 `FullyQualifiedName~ManifestTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~BootstrapTests|FullyQualifiedName~AuditTests|FullyQualifiedName~RoleTests|FullyQualifiedName~RegistrationTests` 回归，25 项通过，0 项失败。1 项已有浏览器用例 `Personal_history_hides_failure_reason_and_management_can_trace_the_request` 因未启用 NEXUS_BROWSER 按默认配置跳过，不计入通过。本工单不涉及前端，全部新增测试通过。
