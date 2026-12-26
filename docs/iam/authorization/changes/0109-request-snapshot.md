# 0109 请求快照与撤权时点

## 变更背景

[工单 09](../../../../.scratch/iam-authorization/issues/09-request-snapshot.md)落实[实施批准](0002-implementation.md)中 P2 的 T06。05 版本每次从网关读取路由目录，IAM 管理端点与应用契约分别查询授权。按 Q51 和 Q51.1，服务鉴权成功后，本次操作可在撤权后继续完成。

## 变更内容与范围

网关复用当前站点的 IAM 管理目录，保留每次预判和版本确认。目标服务独立鉴权后，绑定本次主体、租户和实际操作声明，通过同一执行上下文供应用层复用。补充 IAM 集成测试及接入说明。

## 不涉及范围

不冻结业务数据，不增加提交前撤权复核，不实现队列任务、跨服务委派、动态目录管理、数据范围与字段策略，不改前端和共享数据库。

## 影响分析

沿用 IAM 的本地决策契约和网关调用协议。进程内只复用目录，授权结果不得跨执行复用。继续按已有版本和权威状态判断新请求。错误、取消及并发调用必须隔离。无新增跨模块实现依赖。

## 已确认测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)和工单验收，在真实 WebGateway HTTP 与 IAM 公开决策边界计数，验证热目录及同次 30 次数据访问的调用上限。通过隔离宿主、授权管理接口和确定性暂停点检查撤权时点、后续可读的写入和拒绝结果。通过本地执行与应用契约补测异常、取消、主体及操作隔离。以上不验证 SQL 形态或私有调用顺序。T21 构建、架构和受影响专项验证覆盖 .NET 工程，全量回归由集成分支统一执行。

## 最终实施结果

已按批准范围实施，T06 与 T21 专项通过。网关仅复用路由目录。IAM 在每次独立执行时重新决策，本次校验通过后允许继续按已核验的授权提交。框架 [AuthorizationExecution](../../../../aspnet-core/framework/src/Nexus.Application/Authorization/AuthorizationExecution.cs) 提供执行期间的上下文传递和清理。当前内置管理入口按确切契约方法区分操作用途。未增加授权持久化、跨服务凭据或前端改动，无范围偏差。

### 验证过程

- [网关计数测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GatewayAuthorizationTests.cs)首轮在已使用的目录上再次请求用户列表，目录读取从 2 次升至 3 次。按站点保留路由目录后复测通过。再次访问仅新增一次预判，缺失或失效的网关凭据依旧拒绝转发。
- [请求快照测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/RequestSnapshotTests.cs)通过管理员接口修改 Reader 角色。网关预判后到达服务前撤权，写入返回 403。服务鉴权后撤权，基线也返回 403。绑定服务快照后同一测试返回 204。撤权后的下一次写入返回 403，业务服务只收到前两次写入，管理员查询只找到服务已通过的那次写入结果。
- 本地决策计数用例首次编译缺少公开的 `IAdminDecision`。将权威判定提取到[本地决策契约](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Authorization/IAdminDecision.cs)，保留拒绝审计与现有准入。宿主只对该公开接口计数，执行实际判定。预热后一次网关请求在服务执行内额外读取 29 次，加上原查询共 30 次，均读到 reader。网关预判一次，本地决策共两次，包含网关预判和服务复核。
- 并发与异常退出用例在本地应用契约中交错执行 reader 的列表和 admin 的新增。两项操作都需要 `IAM.Users`，互换操作或主体时依然拒绝。异常和取消返回后，已捕获请求上下文的异步分支重新鉴权。临时移除快照清理后，该分支错误继承列表作用域，后续新增被拒。临时关闭 409 重试后，原应在更新目录后返回 403 的缺权请求返回了 409。两项反例均触发对应测试失败，已恢复实现。

### 验证结果

- 在 `aspnet-core/` 下以 `DOTNET_PROCESSOR_COUNT=2` 串行执行，清除 `Audit__RetentionDays`，使用测试宿主的独立 PostgreSQL 与 Redis。
- `dotnet restore Nexus.slnx -m:1` 成功。同步 `e0ef1db` 后，`dotnet build Nexus.slnx --no-restore -m:1` 成功，0 个警告、0 个错误。
- 按 `dotnet test <项目> --no-build -m:1`，通用架构检查 158/158，框架 Application 5/5，IAM Application 20/20，通过且未跳过用例。
- IAM 集成工程使用 `--filter 'FullyQualifiedName~RequestSnapshotTests|FullyQualifiedName~GatewayAuthorizationTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~FreshnessTests.Warm_grants'` 执行，12/12 通过，无跳过。包含恢复实现后的两项反例复测、连续目录冲突时的 503、双实例热缓存和权威版本不可用时的拒绝。
- 最终同步集成提交 `9ed467d`，与 `e0ef1db` 相比只有 02 的前端与文档补充，核对后端树一致。工单未执行浏览器或全量回归，由集成分支统一执行。
