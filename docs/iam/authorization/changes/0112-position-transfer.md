# 0112 岗位授权与人员调动

## 变更背景

[工单 12](../../../../.scratch/iam-authorization/issues/12-position-transfer.md)属于[已批准的 P3](0002-implementation.md)。同一用户可同时任职于多个组织。调动时需要区分岗位继承与独立分配。

## 变更内容与范围

在 IAM 增加组织内岗位、多角色关联和人员岗位任职。人员调动与原成员关系变更原子提交。个人权限视图按岗位来源及其组织边界汇总。IAM Admin 提供岗位维护、调动及调整追溯。

## 不涉及范围

不更新历史业务数据，不移除独立全局授权和未结束的兼职，不引入临时授权和分级委派，不访问真实业务库。

## 影响分析

新增 IAM PostgreSQL 迁移。沿用组织写入锁、版本校验、管理权限和审计机制，岗位角色变化影响所有关联人员的下一次读取。保持直接永久管理员保障条件。无新增跨模块依赖。

## 已确认测试边界

遵循[规格 Testing Decisions](../../../../.scratch/iam-authorization/spec.md#testing-decisions)和工单。

- T07 经领域公开入口验证调岗、多个来源、停用和重复变更，不覆盖存储。
- T08 在隔离数据库上经 IAM 公开接口与 WebGateway 浏览器验证岗位、调动、权责查询、来源历史和审计，不依赖内部实现。
- T21 受影响工程构建、架构检查、自动化测试和 IAM Admin 类型检查。

## 最终实施结果

进行中。基线 `9ed467d`。迁移基于工单 06 的 `b5d16f9`，保留 FeatureGrants。

### 验证记录

- T07 首次运行缺少 Position、Transfer 和 EndDepartedRoles。补齐后 `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-restore -m:1` 通过 18/18。同组织换岗不影响独立授予的相同角色。跨组织调动保留旧分配中的原组织标识并写入撤销时间。
- T07 第二轮缺少版本校验、角色调整和停用入口。补齐后按 `FullyQualifiedName~PositionTests` 筛选通过 2/2。两名成员同时失去被移除的来源，其他岗位不受影响。重复任职标识合并，停用岗位不能再任职。
- T08 首次请求岗位目录返回 404。新增岗位和人员调动接口，采用原组织写锁检查用户名下的版本和组织状态。
- DbMigrator 首次构建期间新增输入及输出尚未纳入项目，重新构建后 0 警告 0 错误。本机 dotnet-ef 8.0.8 提示低于运行时 10.0.11，已核对[迁移](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225071011_PositionTransfer.cs)与快照只涉及 Positions、UserMemberships.PositionIds、相应索引、外键和岗位授权版本触发器。EF 测试通过 5/5，含无未迁移模型差异检查。降级前须导出岗位和任职关联，回退会删除这两部分新增数据。
- T08 [接口用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Organizations/PositionApiTests.cs)通过 1/1。验证普通用户不能维护岗位、内置管理员保护、角色移除与恢复、重复调动、旧组织接口离任再加入、停用及安全审计。岗位带来的 IAM.Audit 仅显示在对应组织范围，不能调用只认全局资格的审计接口。
- T08 [Chrome 双会话用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Organizations/PositionBrowserTests.cs)首次运行时，员工可查询原有岗位权限，管理员未找到「岗位管理」。增加组织管理页签及组织任职弹窗中的岗位选择。
- T21 在 apps/iam-admin 执行 corepack pnpm typecheck、corepack pnpm build、corepack pnpm test，通过 38/38。安装与构建使用 Node 24.19.0 和 pnpm 10.33.4。浏览器夹具仅启动 SSO 与 IAM，未启用 File 网关。为降低机器负载，中止了本单不依赖的 File Admin 构建。
- Chrome 首次复测时新岗位保存成功。已有主组织的显示文字挡住了测试脚本对内部输入框的点击，已改为点击选择框外层。
