# 0133 代表用户跨服务访问

## 变更背景

基线 `a3ebea0`。依据[工单 33](../../../../.scratch/iam-authorization/issues/33-delegated-calls.md)和[实施批准](0002-implementation.md)实施 P7 功能。质量用户需要读取获准的检测报告附件，无需进入 File 管理后台。

## 变更内容与范围

复用公开决策协议、用户会话与 AuthServer 机器凭据，显式登记允许的跨应用用途。源端与目标端分别检查，目标端以实际资源限制返回内容。在隔离场景验证调用链并记录可追踪、无凭据的审计。

## 不涉及范围

不启用 File 多目录授权，不代定目录继承或跨目录写入，不改造其他外部入口、前端或生产配置，不触碰共享数据库。保留[暂缓决定](../../../file/authorization/changes/0002-defer.md)。

## 影响分析

沿用 IAM、框架和宿主边界。业务服务仅依赖公开协议。委派需服务端显式配置，缺失任一资格或用途时关闭访问，不能回退机器权限。审计区分原用户与调用方。

## 验证边界

按[已确认的测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T16 从真实登录、管理接口、受控内部 HTTP 调用、决策及审计接口观察附件结果、独立复核、撤权和链路拒绝，普通后台路径核验直接准入。仅使用隔离测试库。T21 串行构建受影响工程，执行专项与架构检查。

## 最终实施结果

已按批准范围完成 T16、T21 专项，详见[委派接入说明](../delegated-calls.md)及[隔离测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Machines/DelegatedCallTests.cs)。复用 AuthServer、IAM 决策、角色和审计存储，无新增模块依赖、数据库迁移或前端修改。受信源端和目标端各自使用独立执行器，IAM 以独立保护用途绑定一分钟有效的上游会话证明。目标再次检查两端资格，再按唯一用途返回单记录、单字段读取计划。角色范围限于全局分配的 self 和 all，机器须持有该用途的 all，不能覆盖原用户限制。暂未支持复杂用途及强制策略执行，无法执行时关闭访问。

场景在隔离站点中实现，质量模块借用 IAM 应用身份，附件记录为受控样本。内部委派入口未公开到网关，外部机器请求通过真实网关验证身份头隔离。未部署 File 权限功能或修改生产密钥配置。无范围偏差，整仓回归由集成分支执行。

### T16 验证安排

1. 对照 Q55 至 Q57，质量场景借用隔离 IAM 站点身份，单独发布 Quality 内部操作。用独立受限角色配置用户的 File 附件用途和质量服务的 File 准入、用途。凭据由 AuthServer 签发。受控场景经 IAM 公开决策和目标 HTTP 验证，不把内部入口发布到网关。直接登录经同一用户的 File OIDC 授权请求核验。
2. 管理接口分别撤销报告功能、服务委派许可、附件范围。先取得有效上游证明再撤销，以便观察撤权发生在两跳之间的结果。
3. 用直达目标和公开决策协议补测身份头、证明、受众和用途替换。审计查询核对主体及直接服务身份，检查响应不含凭据。

### T16 过程

在 aspnet-core 下清除 Audit__RetentionDays，使用 .NET 10.0.107，设置 DOTNET_PROCESSOR_COUNT=2 和单节点 MSBuild。在基线 `a3ebea0` 串行还原解决方案，执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 --filter FullyQualifiedName~DelegatedCallTests`。

1. 新增 `A_report_reader_downloads_only_their_attachment_and_cannot_enter_File`。首次构建 CS0246，缺少 DelegatedRead。接入真实机器、用户会话验证与仅限单记录、单字段的读取计划后，本人报告返回“质量合格”，其他用户报告返回 404。File 登录在 POST /auth/login 时已拒绝 403，原测试误以为登录能成功并在申请授权码时才拒绝。调整为直接断言实际登录结果。
   仅修改集成测试后，以 `-p:BuildProjectReferences=false` 增量构建测试并复测，1/1 通过。用户凭据与服务令牌通过隔离 AuthServer 签发，目标为 TestServer，按委派限定的记录和归属读取隔离样本。

2. `Revoking_any_grant_between_hops_prevents_access_even_with_a_valid_machine_token` 逐次签发证明，在抵达目标前分别移除用户报告功能、服务报告范围、用户附件范围及源端委派登记。前三项和独立机器调用均已返回 403，但最后一项在撤销源执行器委派登记后仍返回 200。源端和目标端增加对另一执行器当前用途登记、应用、阶段及凭据配置的复核。
   重新构建并筛选 `Revoking_any_grant`，1/1 通过。四种撤销均在目标拒绝，独立机器入口不能借用委派用途。

3. `Proof_requires_the_exact_upstream_target_and_purpose_and_audits_both_identities` 验证冒用用户标识、原用户令牌或缺失证明、替换记录 ID、用途和目标执行器均被拒。正常读取和撤销范围后的独立决策完成后，审计预期 3 条，实际 0 条。同步工单 28 的 `3bedbc6` 后为跨服务调用单独记录 DelegatedCallAllowed 和 DelegatedCallDenied，以受保护的链标识关联各跳。
   以 `Proof_requires` 复测通过 1/1。完整链含一次签发、一次目标放行和一次目标范围拒绝，三次决策标识不同，原用户、机器 ID 和客户端一致。审计响应未含受保护证明、访问令牌或报告内容。

4. T16 外部边界补测。沿用真实 WebGateway 的机器独立同步用例，检查外部请求不能把委派上游证明、源端签发证明或记录绑定头带到业务服务。涉及现有 BFF 网关中间件的证明头剥离，不对外开放委派。
   在 `3bedbc6` 的新断言下首次调用返回 502，目标断言失败。同步工单 27 已验证后端 `a37d312` 后，在已有网关身份头清理处增加 X-Nexus-Upstream-Proof、X-Nexus-Delegation-Proof 和 X-Nexus-Record-Id。
   复测 `Gateway_and_target_verify_the_machine_again` 通过 1/1。网关允许独立同步但剥离外部委派头，角色撤销和停用后网关与目标仍拒绝。

5. 与工单 27 联调，仍从上述目标 HTTP 入口验证。在两跳间由专门管理员增加目标强制策略，单字段适配器无法执行时应拒绝。
   首次 `An_unsupported_mandatory_policy_cannot_be_bypassed_at_the_target` 在登记强制策略后仍返回 200。增加目标应用、模块及资源的当前强制策略检查，适配器不能执行公司和密级约束时按 MandatoryPolicy 拒绝。

### T21 专项与联合验证

同步集成 `0db2b49` 后，在 aspnet-core 下清除 Audit__RetentionDays，设置 DOTNET_PROCESSOR_COUNT=2。

- `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 成功，包含 Nexus.Application、Nexus.Bff、WebGateway、IAM、AuthServer 和部署宿主，0 个错误，保留原 PositionApiTests.cs:67 的 CS8604 提示。
- `uv run --offline --with openapi-spec-validator --with openapi-schema-validator --with pyyaml modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py` 通过，单独对照该脚本的 OpenAPI 3.0.3 发布模式验证两份隔离清单 Quality.Download 和 Attachment.Download，均通过。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~DelegatedCallTests|FullyQualifiedName~Gateway_and_target_verify_the_machine_again|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~TaskIdentityTests'` 首轮 12/13 通过，无跳过。含工单 27 强制策略新增后目标端拒绝、角色权限撤销、网关、用户及系统任务、IAM 依赖与宿主装配。Proof_requires 用例在释放 PostgreSQL 容器时遇 Docker 500，未收到退出事件。只核对本轮隔离会话，确认失败容器已退出并由测试清理程序自动回收，该会话没有残留容器和卷。
- 对同一构建产物执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter FullyQualifiedName~Proof_requires_the_exact_upstream`，唯一失败项复测 1/1 通过，无跳过。
- `dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 通过 159/159，无跳过。检查变更文档、工单相对链接与锚点、功能目录和 Git 空白。
