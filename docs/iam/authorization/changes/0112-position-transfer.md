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
