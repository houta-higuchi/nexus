# 0034 IAM 应用服务和后台执行

## 变更背景

[工单 08](../../../../.scratch/dotnet-structure/issues/08-services.md) 基于 `a164741`。用户管理与个人资料已有独立入口。个人登录历史在 HTTP 入口使用已验证的用户标识，本地应用服务仍需复核归属。管理端的会话和审计查询需确认复用范围及授权位置。

## 变更内容

验证管理员与本人可见范围，补齐个人历史归属检查，整理 AdminAccess 和管理结果到应用异常的映射。会话和审计管理入口通过接口复用完整的已授权查询。宿主负责审计清理调度与工作单元，应用层保留清理规则。

## 变更范围

统一登录应用服务、IAM API 宿主审计清理、相关测试与说明。通过公开服务、HTTP 和隔离数据库验证归属、拒绝审计、登录失败计数、会话失效及清理事务。检查本地契约发布及跨层依赖，构建解决方案。

## 不涉及范围

不调整 HTTP 契约、授权策略、事务和审计保留策略、数据库模型、部署拓扑或前端。不引入 CQRS 或后台任务框架。

## 影响分析

可信宿主已按当前会话传递本人标识。直接调用个人历史接口时，匿名调用者或非本人将收到授权异常。沿用现有项目及模块依赖，保持四个本地服务不对外发布。

## 最终实施结果

按计划完成。保留 UserAppService 的管理用例、ProfileAppService 的个人操作以及 SessionAppService、AuditAppService 经接口单向调用本地完整用例的方式。两个管理列表继续复用授权、仓储查询和输出映射。AdminAccess 统一取得可信身份，SecurityHistoryAppService 的 RecentAsync 在查询前核验本人。

将管理失败结果转换逻辑归入 Errors/AdministrationResultMapper。宿主清理调度和单次任务迁入 BackgroundServices，保留独立作用域、工作单元与启动后每 24 小时的周期。未增加项目依赖或公开接口，未调整 HTTP 行为。

### 验证

- Integration Test 首次运行 `Personal_login_history_is_only_available_to_the_owner_even_for_an_auditor`，管理员读取他人个人历史时未抛出预期授权异常。补齐校验后单项通过。复测覆盖本人读取、普通用户无管理权限、管理员可查管理审计但无法代查个人记录、匿名调用拒绝。
- Static Analysis 调整前目录检查缺少 Errors 下的映射和 BackgroundServices 下的两个清理类型。调整后检查通过。对照 `a164741` 核对清理任务主体、错误码及其调用参数、四个本地应用服务契约和实现的 RemoteService 特性。架构测试核对依赖、模块、服务解析及远程描述。
- Build Verification 构建 Nexus.slnx，包含 AuthServer、IAM API 宿主、WebGateway 和 DbMigrator，0 警告、0 错误。
- Unit Test 和 Integration Test 专项按用例去重后 19 项通过，最终 0 失败、0 跳过。涵盖 3 项契约检查、15 项非浏览器集成及架构检查、1 项浏览器集成。隔离 PostgreSQL 验证权限与拒绝审计、失败次数清零与锁定、强制下线和令牌失效。审计清理后中止外层事务，管理 API 仍能查到原记录，正常提交后按默认和自定义保留期清理。浏览器经实际宿主验证个人记录脱敏和管理员按请求追踪。其他浏览器用例由工单 10 全量执行。

首次组合运行通过 13 项后，用户创建与修改测试在 DbMigrator 初始化期间经 MultiTenantConnectionStringResolver.ResolveAsync 抛出空引用异常，随后测试宿主进程崩溃。当时尚未启动该用例的 AuthServer 和 IAM API。DbMigrator 未加载本次变动的应用层。保持代码与构建产物不变，在独立进程逐项复测失败的 1 项和未完成的 4 项，均通过。根因未确定，留待工单 10 全量回归复核。

在 `aspnet-core/` 执行以下命令。浏览器使用与当前 Git 树版本一致的前端构建产物。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
dotnet restore Nexus.slnx
dotnet build Nexus.slnx -m:1 --no-restore
dotnet test Nexus.slnx -m:1 --no-build --logger 'console;verbosity=normal' --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~ApplicationContractsTests|FullyQualifiedName~Success_clears_failures|FullyQualifiedName~Direct_service_calls|FullyQualifiedName~Maintain_independent|FullyQualifiedName~Register_and_edit|FullyQualifiedName~Create_and_edit|FullyQualifiedName~List_requires_current_permission|FullyQualifiedName~Audit_requires_current_grant|FullyQualifiedName~Security_events_survive|FullyQualifiedName~Personal_login_history_is_only|FullyQualifiedName~AdminDevicesTests' -- xunit.parallelizeTestCollections=false
for name in Create_and_edit_validate_required_fields Success_clears_failures Register_and_edit_business_application Audit_requires_current_grant Personal_login_history_is_only; do
  dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter "FullyQualifiedName~$name" --logger 'console;verbosity=normal'
done
NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter 'FullyQualifiedName~Personal_history_hides_failure_reason_and_management_can_trace_the_request' --logger 'console;verbosity=normal'
```
