# 0110 组织树及人员任职

## 变更背景

[工单 10](../../../../.scratch/iam-authorization/issues/10-organization-tree.md) 落实[已批准的 P3](0002-implementation.md) 用户故事 15、16，支持同一账号在多级组织中任职。

## 变更内容与范围

IAM 领域维护可配置类型的单父树、有效成员关系与唯一主组织。沿用 IAM 应用服务、显式控制器及 PostgreSQL 迁移，实现组织新增、移动、停用、任职调整、回读与变更追踪。IAM Admin 提供组织与人员界面。

## 不涉及范围

不切换租户，不分配岗位或角色，不迁移历史业务归属，不连接真实业务库。

## 影响分析

新增 IAM 持久化及公开管理契约。组织写操作需要授权和事务保护，失败保持原状态。既有用户不自动生成任职。不引入跨模块实现依赖。

## 已确认测试边界

遵循[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与工单验收条件。

- T07 通过领域公开操作验证跨层环、自指和主组织唯一性，不覆盖并发持久化。
- T08 通过真实 WebGateway 和 IAM 页面操作、重新查询及审计核对持久化效果，不检查私有实现。
- T21 执行受影响工程自动化测试、架构检查、类型检查与构建。

## 最终实施结果

已接入[组织管理契约](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/Organizations/IOrganizationAppService.cs)、[组织管理页](../../../../apps/iam-admin/src/views/organizations/index.vue)和[用户管理页](../../../../apps/iam-admin/src/views/users/index.vue)。组织管理员由角色显式授予 `IAM.Organizations`，调整人员任职时同时要求 `IAM.Users`。维护组织时按需加载目标及候选祖先链，先迁出有效成员和子组织才能停用。调任时必须指定仍然有效的唯一主组织，清空全部任职时一并清空主组织。组织与人员写入在同一事务中检查版本并保存安全审计。

[迁移](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225051829_OrganizationTree.cs)在集成清单基线 `209a7ff` 上重新生成，只增加 Organizations、UserMemberships 及对应约束与索引。保留原有 ABP 组织表、清单与权限，不推断既有用户的组织。每位用户一条当前归属记录，主组织外键和检查约束确保主组织属于该用户的组织集合。兼职组织由领域逐项核验。回退前需导出新增数据，回退迁移会删除这两张表。

### 验证记录

- T07 首轮构建缺少 OrganizationTree，加入树操作后 14 项单测通过。第二轮缺少 UserMembership 和停用能力，补齐后 15 项通过。
- T08 缺少组织管理路由时，真实 API 返回 404。接入权限和迁移后，跨实例反向移动一项成功、一项 409，重查保留无环关系。浏览器首轮找不到组织管理入口，后续发现弹窗初始化和兼职选项宽度问题。弹窗在初始化后显示，并为选择器设置宽度。
- IAM Admin 在应用根目录运行 `corepack pnpm test`，通过 37 项。修正表格插槽类型后 `corepack pnpm typecheck` 和 `corepack pnpm build` 通过。SSO 与 File Admin 构建通过，供隔离浏览器夹具使用。
- 合并后 `dotnet build Nexus.slnx --no-restore -m:1` 通过。EF 工具 10.0.10 提示运行时为 10.0.11，未更改项目版本。
- 合并后 `dotnet test` 分别运行架构测试 158/158、IAM 领域 15/15、应用 20/20、EF 5/5。EF 模型与迁移快照一致。
- `NEXUS_BROWSER=1` 的 Chrome 端到端用例经真实 HTTPS WebGateway、AuthServer 与 IAM API，在隔离 PostgreSQL 和 Redis 上创建公司与工厂，移动工厂，添加并结束兼职，停用空闲工厂。刷新页面后重查任职、树和审计，验证变更前后的主组织及兼职标识。浏览器用键盘筛选并确认选择。
- 在 `aspnet-core/` 运行 `NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~IntegrationTests.Organizations|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~ManifestTests.Publish_product'`，8/8 通过，包括组织并发和浏览器 2 项、管理契约与装配 5 项、清单回归 1 项。全量回归留在集成分支统一运行。
