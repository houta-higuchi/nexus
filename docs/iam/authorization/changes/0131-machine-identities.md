# 0131 机器身份独立调用

进行中。基线 `3fe9696`，按[已批准范围](0002-implementation.md)和[工单 31](../../../../.scratch/iam-authorization/issues/31-machine-identities.md)实施功能变更。

## 变更背景

同步服务与外部集成需使用自身身份，客户端归属和允许访问的目标分别核验。

## 变更内容与范围

- IAM 登记机器及专用 OAuth 机密客户端，机器按角色获得目标准入和功能。角色按应用限制机器种类及适用变量。IAM Admin 维护绑定、角色和状态。
- AuthServer 沿用 OpenIddict 令牌端点，启用受限客户端凭据授权。独立机器站点网关与目标分别通过已批准的决策协议复核主体、受众和显式声明的操作。
- 继承工单 15 角色范围迁移后生成 IAM 增量，更新现行接入文档与验收记录。

## 不涉及范围

不改变浏览器登录和用户授权语义，不分配裸 API，不实施委派、工厂归属、任务身份或未适配的数据执行。不连接共享库、发布服务或更改真实凭据。

## 影响分析

沿用现有六层、宿主与协议。新增 IAM 存储需先迁移，存量角色未明确开放时拒绝机器。每次决策读取权威状态，机器不能沿用浏览器会话。客户端密钥仅创建时显示，审计不含凭据。

## 验证边界

按[规格 Testing Decisions](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与 T16、T21 逐项红绿。管理 HTTP 和 AuthServer 检查绑定、令牌及变更，真实 WebGateway 外部请求检查转发和拒绝，目标独立决策检查直连及撤权，审计查询检查主体。页面集成检查选项和保存，不替代后端复核。仅隔离 PostgreSQL、测试宿主。执行受影响 .NET 构建、专项集成测试、架构检查和 iam-admin 测试、类型检查、构建。

## 最终实施结果

待验证。

### T16 逐项验证

1. 角色适用主体。新建隔离库和真实管理会话，提交带 `machineSubjects`、`all` 的合法请求，旧实现返回 400。补齐角色范围的主体约束，禁用与 `self` 的组合，改用按应用保存的机器种类数组。
   `Machine_roles_require_an_explicit_subject_and_cannot_bind_user_only_scopes` 回读 service 成功，self 保持 400。EF 10.0.10 工具对运行时 10.0.11 有补丁版本提示，检查生成的 MachineRoleSubjects 仅添加可空数组。
2. 专用客户端。新增 `Only_the_bound_client_can_request_tokens_for_approved_target_applications`。普通用户最初访问管理接口返回 404，预期 403。接入管理应用契约、MachineIdentities 迁移和 AuthServer 的 client_credentials 分支，客户端所属和目标应用分别读取。
   首次复测原有客户端列表返回 500，改为 EF 在分页前排除机器并投影 Web 客户端展示字段。令牌端点使用内建 audience 参数时返回 400，保留 OpenIddict 校验，动态目标改为专属表单字段 `target_application`，由 AuthServer 设置资源受众。一次新库初始化遇到 Npgsql SSLRequest 非预期响应，重建隔离库后 `Only_the_bound_client_can_request_tokens_for_approved_target_applications` 通过，覆盖 IAM 与 File 分别签发、错受众、无角色客户端、错密钥、浏览器客户端、停用和 Web 列表隔离。
3. 网关与目标。新增 `Gateway_and_target_verify_the_machine_again_for_every_independent_sync`，初始目标服务缺少 MachineAuthorization，构建 CS0234。接入受限机器站点与执行器后，WebGateway 检查发现隔离 Redis 配置缺失，复用 TestEnvironment 启动隔离 Redis。专项 1/1 通过。错受众、用户证明与未允许机器的入口均未触达目标。成功同步后撤销角色，网关与直连都拒绝，重新分配后恢复。停用后同一令牌无法继续调用。审计可见机器 ID 和操作，未出现访问令牌。
4. EF 模型。两个迁移均在隔离 PostgreSQL 应用，`dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests --no-restore -m:1` 5/5 通过，含模型快照检查。先提交已验证的 EF 增量供后续工单生成迁移，剩余代码及验证单独提交。
