# 0107 API 管理与动态启停

## 变更背景

依据[实施批准](0002-implementation.md)和[工单 07](../../../../.scratch/iam-authorization/issues/07-api-catalog.md)，共享入口需让管理员查阅授权来源并按当前版本调整。网关热目录须感知停用及恢复。

## 变更内容与范围

IAM 目录查询、批量覆盖和审计，网关目录版本确认，IAM Admin 独立管理页面，相关测试与当前文档。

## 不涉及范围

不编辑部署目标，不改认证回调、票据及专用入口，不开放尚未接入的调用方式。不实现选择器、委派、机器身份或行级授权。不操作共享数据库。

## 影响分析

复用清单历史与应用事务锁。批量写入按模块、应用目录版本提交。沿用角色功能、内置权限与网关协议，无跨模块内部引用。授权变更可能触发热目录刷新。

## 已确认验证边界

依[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)按行为逐项红绿验证。T04 从真实 WebGateway 断言目标到达次数、刷新和恢复边界，用管理与发布 HTTP 补测声明上限。T02 从管理接口验证并发、原子性和升级，用 IAM Admin 浏览器验证检索、关联角色、批量与版本差异。T21 验证受影响工程构建、专项测试、架构和前端类型检查。本工单不执行完整集成回归。

## 最终实施结果

进行中。

### 实施与验证过程

- 基线 `1645180`，确认已包含 02 的覆盖存储、06 的角色功能及 09 的目录重试。复用单个模块快照保存一次批量操作，沿用应用目录版本，不新增迁移。
- 在 aspnet-core 下设置 `DOTNET_PROCESSOR_COUNT=2`，清除 `Audit__RetentionDays`，执行 `dotnet restore Nexus.slnx -m:1`。首次专项构建显示既有 PositionApiTests.cs 第 67 行 CS8604 警告。
- T04 · [共享角色详情](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FeatureGrantTests.cs)使用真实 WebGateway 及隔离 PostgreSQL、Redis。停用后目录读取预期 2 次，实际 1 次。路由指纹叠加应用清单版本后，以 `--filter FullyQualifiedName~FeatureGrantTests.Enabled_status` 复测 1/1。停用及恢复各更新一次目录，停用时直连和网关均拒绝。缺少功能的管理员在恢复后仍被拒绝，撤销 Reader 功能后请求没有到达业务服务。
- T02 用例设计以同一目录版本同时向两个宿主提交相同批量修改。先混入不存在的编码并确认原版本及覆盖都没变，再验证成功、冲突各一次。解除停用后升级兼容清单，复查主体、普通关联和成功审计条数。批量修改只替换请求指定属性，保留未指定属性，避免单纯恢复入口时误删主体限制。
- T02 · [批量并发](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/ManifestTests.cs)首次提交均为 404。补充批量覆盖入口后 `--filter FullyQualifiedName~ManifestTests.Batch_overrides` 通过 1/1。混入未知入口整批未保存，双实例结果分别为 200 和 409，兼容升级后两项主体及关联覆盖均在，成功批量审计两条。
