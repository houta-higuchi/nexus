# 0134 后台任务身份与重试

## 变更背景

按[工单 34](../../../../.scratch/iam-authorization/issues/34-task-identity.md)和[已批准的 P7 范围](0002-implementation.md)落实 Q27、Q51.1、Q61。基线 `23a8e5f`。排队时确认的资格可能在任务开始前失效，用户标识本身也不能证明发起关系。

## 变更内容与范围

沿用 IAM 决策协议和机器执行器凭据。用户提交时验证目标应用会话并签发受保护的发起关系，绑定任务、主体、来源、执行器和操作。用户任务开始时核验关系并重新判定有效资格。系统任务单独使用 AuthServer 机器身份。Framework 复用工单 09 的执行作用域，交给当前任务回调，退出即释放。补充接入说明和 IAM 隔离集成测试。

## 不涉及范围

不保存可复用的放行决定，不逐批或提交前复核撤权。不改变实际业务队列、下载和 File 批量规则，不改前端、共享数据库或部署。

## 影响分析

通过公开协议协作，不新增模块实现依赖。IAM API 宿主直接引用已有的 Nexus.DataProtection 技术库，启用用户任务时必须为该服务配置受保护的共享密钥环。受信任务存储保管受保护的发起关系。凭据和证明不写日志。未知入口、缺失证明、权威状态不可用和无法解释的资源用途均停止。业务执行仍需执行实际数据约束。

## 测试边界

按[规格 Testing Decisions](../../../../.scratch/iam-authorization/spec.md#testing-decisions)和工单逐项红绿。T17 从任务执行入口及 IAM 公开协议验证，复用真实会话、机器客户端、管理授权和隔离 PostgreSQL。确定性暂停在入队后和首批之后，检查撤权、重新执行、任务结果、系统身份和异常清理。T21 串行构建受影响项目，验证专项测试与架构规则。全量回归由集成分支执行。

## 最终实施结果

T17、T21 专项已通过。[任务接入说明](../task-identity.md)和[公开决策契约](../openapi.yaml)说明提交、执行及密钥配置。通过 [TaskAuthorization](../../../../aspnet-core/framework/src/Nexus.Application/Authorization/TaskAuthorization.cs) 分别启动用户与系统任务。沿用 [AuthorizationExecution](../../../../aspnet-core/framework/src/Nexus.Application/Authorization/AuthorizationExecution.cs) 在退出后清理。使用已有密钥环组件保护受限发起关系，任务持有方自行保存，无新增 IAM 表或迁移。机器决策继续对 HTTP 和任务目录分开匹配。

本工单按批准范围实现任务准入，不为任何资源用途直接放行。导出与 File 需在各自的适配器中取得业务范围快照。测试通过[公开任务入口](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Tasks/TaskIdentityTests.cs)调用真实 IAM API、AuthServer，管理变更使用隔离 PostgreSQL。队列和任务记录为进程内隔离夹具，重启场景创建新执行器，对不同 IAM 宿主验证共享与隔离的内存密钥。未连接生产密钥目录，未更改实际任务队列或现有宿主清理计划，无范围偏差。

### T17 过程

1. 排队时撤权。先加 `A_user_id_cannot_start_a_task_and_a_queued_task_loses_access_before_dispatch`，串行还原后用 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~TaskIdentityTests` 验证，编译报告 CS0246，缺少公开入口 TaskAuthorization。加入任务提交、受限发起关系与启动决策。队列只传任务 ID，另用受限记录保存证明。测试在用户仍有权时先尝试真实用户 ID 和替换任务 ID，撤权后再出队。用例通过 1/1，错误证明均为 401，撤权后为 403，无回调写入。
2. 执行期间撤权。新增 `A_replica_runs_all_batches_but_retries_restarts_and_independent_requests_see_revocation`，首批后通过管理接口撤权，同次动作仍结束第二批，交付失败后复用原证明重试、换执行器实例重启、再次提交服务请求均被拒。恢复资格后，无共享密钥注入的测试实例意外执行了回调，断言未抛出预期异常。默认提供程序未区分本机测试宿主。IAM 宿主为用户任务显式接入现有 Nexus.DataProtection，固定应用名，Testing 仅在注入相同内存密钥时互认，生产副本需持久共享受保护的独立密钥环。
   复测 `--filter FullyQualifiedName~A_replica` 通过 1/1，共享密钥副本能接手且两批决策 ID 一致。未共享密钥的实例返回 401。安全审计可查询拒绝的任务 ID，未出现发起证明。
3. 系统清理。新增 `Cleanup_requires_the_designated_service_and_cannot_inherit_or_replace_the_initiator`，首轮编译 CS1061，缺少 `IsSystem` 与 `RunSystemAsync`。为机器执行器增加绑定清理客户端的 task 阶段，只接受匹配的服务身份和清单入口。任务身份与用户证明分开，使用相同作用域清理机制。
   复测 `--filter FullyQualifiedName~Cleanup_requires` 通过 1/1。用户任务异常退出后，已捕获执行上下文的异步分支和下一个清理任务均无原主体。失去功能的用户任务与尝试切换模式均返回 403。用户令牌调用系统任务返回 401，另一个同样持有角色的客户端返回 403。指定机器执行一次，撤销功能后同一令牌再次执行返回 403。

### T21 构建与专项回归

在 `aspnet-core/` 设置 `DOTNET_PROCESSOR_COUNT=2`、清除 `Audit__RetentionDays`，全程串行。初次 `dotnet restore Nexus.slnx -m:1 --disable-parallel` 成功，增加已有技术库引用后单独还原 IAM 集成项目。以 `a4eab11` 同步 24 号工单后保留两类审计事件，未修改现有 IAM 迁移。

- `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 成功，0 个错误，已有 PositionApiTests.cs:67 的 CS8604 警告 1 项。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~TaskIdentityTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Gateway_and_target_verify_the_machine_again|FullyQualifiedName~GatewayAuthorizationTests'` 通过 12/12，无跳过。覆盖三个任务场景、机器和用户网关回归、IAM 宿主装配及公开描述。
- `dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 通过 159/159，无跳过。文档相对链接、OpenAPI 3.0.3 YAML 解析和内部引用、Git 空白检查通过。未改前端，未在工单工作树重复全量回归。
