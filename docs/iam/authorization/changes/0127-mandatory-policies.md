# 0127 强制策略与自定义扩展

## 变更背景

按[已批准范围](0002-implementation.md)和[工单 27](../../../../.scratch/iam-authorization/issues/27-mandatory-policies.md)实施 P6。工单 24 已能通过角色配置共享条件，仍需独立管理所有分支均须满足的公司与密级上限。

## 变更内容与范围

在 IAM 新增资源强制策略、独立管理资格、审计与版本通知。接入已登记的受控执行器和 Framework 行授权，使用隔离商品验证读写。在 iam-admin 增加策略管理。

## 不涉及范围

不引入普通角色显式拒绝、动态脚本、任意执行器加载或新的部署单元。不操作共享库和生产账号。分级管理、继承关系和通用间接提权防护分别由工单 28、26、29 处理。

## 影响分析

沿用应用锁、权限检查与策略变更通知。迁移基于 28 的 ccf929a 增量生成，新增策略表并保留已有数据。每个独立决策读取权威策略，本次快照用于旧值和拟写值。缺少执行能力时拒绝访问。无新增模块引用。

## 已确认测试边界

遵循[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)逐项红绿。T14 从公开行权限接口验证全量授权、无授权及扩展异常，不能代表持久化。T15 从 IAM 管理 HTTP、WebGateway 商品入口、允许查询的审计及浏览器表单验证治理、下一请求生效与越权失败。T21 在隔离环境执行受影响工程构建、架构、专项、前端类型检查与测试。

## 最终实施结果

实施中。工单树基线 1340c61，包含工单 24。

### T14 策略版本与绑定参数

从 aspnet-core 运行 `dotnet test modules/iam/test/Nexus.Iam.Domain.Tests -m:1 --no-restore --filter FullyQualifiedName~MandatoryPolicyTests`。首次报告 CS0246 缺少 MandatoryPolicy，补齐后 1/1 通过。冲突版本、空公司、无效密级不改变上一次成功保存的条件。

`dotnet build services/src/Nexus.DbMigrator -m:1 --no-restore` 通过，0 错误、0 警告。设计时生成 [MandatoryPolicies](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225095214_MandatoryPolicies.cs) 时 EF 工具 8.0.8 提示低于运行时 10.0.11。核对快照仅增加策略模型和应用外键，增量迁移含唯一索引与 DataPolicyChanged 事务触发器。

运行 `dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests -m:1 --no-restore` 通过 5/5，含模型与迁移一致性。
