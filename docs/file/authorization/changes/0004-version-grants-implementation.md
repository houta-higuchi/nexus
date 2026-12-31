# 0004 实施指定版本许可管理和资格核验

## 变更背景

用户已明确回复「批准 01，按评审稿实施并验证」。基于 `0ecb6559` 的[评审稿](../version-grants-review.md)、[服务契约](../version-grants.draft.yaml)和[工单 01](../../../../.scratch/ai-file-qa/issues/01-version-grants.md)实施。

## 变更内容与变更范围

File Admin 新增独立管理面板，File 服务提供三个管理操作与四个纯资格操作，登记清单、网关与服务映射、新增版本许可存储、审计及按分配匹配。同步文档与隔离验收。

## 不涉及范围

不扩展至个人、目录、整文件、剩余权限分析、跨服务委派或内容交付，不改变原有下载和预览，不部署共享环境。

## 影响分析

通过 [IAM 新决策](../../../iam/authorization/changes/0146-file-version-implementation.md)独立复核。只新增本模块许可持久化，需先备份并迁移，回退关闭新入口并保留授权和审计。新操作默认关闭，显式限定可管范围，原 File.Access 不产生许可。

## 验证范围

按已批准工单和增量规格的测试决策，在公开判定接口、真实 IAM/File/WebGateway 和 File Admin 浏览器验证，检查拒绝、撤权、记录回读、审计与副作用，执行构建、静态分析。

## 最终实施结果

已在单租户隔离站点实施并验证。新操作默认关闭，首发时逐项显式启用，原因见 [IAM 0146](../../../iam/authorization/changes/0146-file-version-implementation.md#首发和启用)。

### 先行测试

- 在公开的指定版本许可判定上，同组织不同角色、同角色不同组织及全局分配不能拼接。首次编译缺少 VersionGrants 命名空间，补充实体与分配对象后 GrantTests 通过 1/1。
- 真实管理链先行测试首次构建报 CS0246，缺少 IVersionGrantAppService。新增 File HTTP 和应用契约，复用网关与 File 授权站点的隔离测试环境。
- 使用本机缓存的 dotnet-ef 10.0.6 和 DbMigrator 生成 [VersionGrants 迁移](../../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations/20261226135419_VersionGrants.cs)。运行时为 10.0.11，工具提示同主版本内更新。快照只增加 VersionGrant。
- 首次实际用户网关联调在 /bff/user 缺少列表展示许可。补充用户预判，未接管站点拦截全部七个入口。普通用户按 file-web 独立登录。联调确认同 Blob 的不同文件、错误版本和组织均不能借用授权。
- 首次 [File 认证错误测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Files/VersionGrantErrorTests.cs)出现框架四字段响应。统一处理该控制器提前返回的认证及绑定错误后 1/1 通过，验证禁止缓存和仅有 code、correlationId 两个字段。

### 授权与隔离范围

[部署说明](../version-grants.md)给出完整的发布、升级、授权与停用步骤。File API 仅保存文件、版本、角色、显式全局或组织、用途和操作者信息，保留本地创建及撤销时间。文件行锁串行化同一文件的写操作，部分唯一索引约束未撤销记录，全局空组织同样去重。此处沿用现有单租户隔离库。未授权的全量角色信息、原件、文件名及访问令牌均不进入页面。实际索引和下载不会使用本票资格接口取回内容。

### 前端验证

File Admin 在 Node 24.19.0 和 pnpm 10.33.4 下通过冻结安装、`corepack pnpm test`（50/50，新增 6 项）、`corepack pnpm typecheck` 和 `corepack pnpm build`。构建限制为两线程，未改依赖。

### 隔离链路复验

[运行说明](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#选择测试范围)中启用 `NEXUS_BROWSER=1`，VersionGrantTests 通过 3/3。实际执行 [浏览器用例](../../../../apps/file-admin/tests/version-grants.live.mjs) 经回环转发至真实 WebGateway、IAM 和 File。管理员授予一厂质量工程师 V3 问答，刷新、撤回、重授后核对当前行。二厂同角色、全局与组织互借、V2、V4、同 Blob 的副本、替换路径和其他用途均拒绝。成功资格只返回 204。预览、下载、问答逐项独立核验，索引仅允许指定专机。并发重复提交只保留一项有效许可，旧撤回请求不能影响重授记录。

普通用户经网关和直调均不能变更，未获准请求在到达业务站点前被网关拦截。无上下文应用服务调用被拒。拒绝携带伪造字段的写入。IAM 受损决策和模拟连接中断时查询、撤回均拒绝，回读原记录不变。换宿主回读、撤销唯一许可、IAM 角色撤权及执行器失效均按下一次请求独立校验。审计与复核结果见 [IAM 0146](../../../iam/authorization/changes/0146-file-version-implementation.md)。未使用共享资料，未提供跨服务委派或实际内容，未验收完整 T10。

### 后端回归与静态检查

File 的 Domain.Tests 18/18、Application.Tests 4/4、EntityFrameworkCore.Tests 1/1 通过。File.IntegrationTests 选择 MigrationTests、HostTests 和 VersionGrantErrorTests，3/3 通过。两个专用领域测试分别检查完整角色组织分配和全局机器分配，覆盖撤销与非法组合。模块装配、旧站点与网关回归、构建及清单检查见 [IAM 0146](../../../iam/authorization/changes/0146-file-version-implementation.md#复验范围)。核对文档链接、两份 YAML 的公开错误及按钮提示、控制器与七项清单的路由映射。
