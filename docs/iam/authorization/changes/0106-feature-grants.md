# 0106 角色功能与共享 API

## 变更背景

按[实施批准](0002-implementation.md)与[工单 06](../../../../.scratch/iam-authorization/issues/06-feature-grants.md)，管理员按业务功能授予共享入口。调整普通关联也必须保留分配用户角色的双权限门槛。

## 变更内容与范围

IAM 角色详情读取、授予清单功能并展示只读关联入口。在 IAM 网关预判、目标服务与应用契约检查清单要求和既有强制权限。补充 IAM Admin、迁移、测试及现行说明。

## 不涉及范围

不向角色直接授予 API，不做行级过滤，不切换旧权限，批量目录管理留在 07。不接触共享数据库。

## 影响分析

角色功能按应用隔离，不能冒充平台权限或应用准入。沿用现有全局入口，组织角色仅在组织边界内可见。保留授权变更版本及审计，不引入跨模块实现依赖。

## 已确认测试边界

依[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿验证。T05 在隔离库通过真实网关、IAM 管理接口与页面观察共享详情、双权限门槛、嵌套条件、覆盖与撤权。用直连及应用契约补齐网关无法覆盖的复核。T21 构建受影响工程，执行专项自动化、架构检查及 IAM Admin 测试、类型检查和构建。

## 最终实施结果

进行中。

### 验证过程

- 在 `13d69da` 通过 `dotnet restore Nexus.slnx -m:1` 和 `dotnet build Nexus.slnx -m:1 --no-restore`，0 警告、0 错误。首个 [FeatureGrantTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FeatureGrantTests.cs) 经 WebGateway 验证 Reader 只有准入时访问共享角色详情，预期 403，实际 404。
- 增加角色详情和功能读写契约。一次 DbMigrator 构建期间新增 DTO，构建未包含新增文件导致 CS0246。重新构建通过。EF 工具 10.0.10 生成迁移时提示运行时为 10.0.11。
- 通过同一 WebGateway 复测首例 1/1。仅有 IAM.Access 时 403，分别授予 Team.View 和 Directory.View 后均返回名称，未披露权限明细。查看者直连写入被拒绝。撤销最后一项后，网关与直连均拒绝，业务端累计只收到两次有效查看请求。
- 分配角色首轮写入因夹具缺少同源 Origin 返回 403。补齐后，两个角色分别授予 IAM.Users、IAM.Roles 可以执行，撤销任一均拒绝。发布附加要求后预期首次无功能调用返回 403，实际 204，复现了清单条件未参与既有入口判定。
- 给契约绑定 API 编码，网关和服务执行同一普通及强制功能表达式。复测 `Assignment_retains_both_contract_permissions_and_the_published_requirements` 1/1，验证缺失复核、缺失查看分支、全部有效三种结果。拒绝均未增加业务端收到的请求。
- 扩展共享详情验收，先复现角色页读取 available 时缺键。补齐清单功能和入口投影、审计展示白名单及本人视图后，该例通过。试图授予裸 API 返回 400，用过期版本写入返回 409，重读审计与本人功能范围一致。
- 同步 02 后端 `e0ef1db` 后移除本分支未交付的临时迁移，在 ManifestOverrides 版本的快照基础上重新生成增量。
- [角色页面专项](../../../../apps/iam-admin/tests/role-features.test.mjs)起初找不到业务功能操作，期望 1、实际 0。接入 useForm 和 useModal 后，Chrome 拦截 HTTP 专项通过 1/1，核对勾选回填、共享入口、强制条件、版本冲突保留输入和仅提交功能与版本。持久化和真实网关放行由后端集成测试覆盖。
- 同步 02，向原有覆盖接口提交合法 linkedFeatures 首次返回 400。加入可选普通关联、整份生效清单再校验和升级兼容检查后，复测 1/1。非法引用仍返回 400。原来满足嵌套条件的调用方在调整后失去权限。只获得新的普通功能仍不可分配，通过额外复核后允许，再撤销角色管理权即拒绝。角色页取数接口仍报告 Review、IAM.Users 与 IAM.Roles。测试反序列化数组产生一处可空参数警告，已处理。
