# 0117 同步批量操作授权

## 变更背景

按[实施批准](0002-implementation.md)落实[工单 17](../../../../.scratch/iam-authorization/issues/17-atomic-batch.md)。单条商品写入已有原值、新值及版本保护，同步批量还需区分按条件选取和按明确 ID 原子提交。

## 变更内容与范围

隔离商品服务声明批量编辑及删除的操作用途。条件选择在数据库内限定可操作范围，明确 ID 先检查全集，再以同一次保存提交。复用既有行授权、商品领域方法与并发检查。

## 不涉及范围

不发布生产商品服务，不新增部分成功或异步任务，不改变单条领域规则、角色模型或前端，不连接真实业务库。

## 影响分析

沿用已登记功能，每个批量操作单独设置用途范围。保留租户边界与提交字段校验，不增加模块依赖和数据库结构。并发冲突时整批回滚。

## 已确认测试边界

按照[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，以真实 WebGateway 为入口，通过 IAM HTTP 配置授权，用商品 HTTP 回读验证 T10 条件选择、数量、转移限制、删除、重复 ID 与并发冲突，T15 混合 ID 整体拒绝及隐藏信息保护。仅用隔离 PostgreSQL 与 Redis，不检查内部调用顺序或 SQL。T21 构建受影响工程并运行专项与架构检查。

## 最终实施结果

已完成本工单范围内的实现和专项验证。仅在隔离测试宿主开放，未改变生产部署、前端或共享数据库。起点为集成头 `963fbc2`。

- T10 条件更新首次配置 `IAM.Product.BatchUpdate` 时，角色接口因缺少贡献用途返回 400。声明契约、按原范围选择并复用单条变更检查后，`Conditional_update` 1/1 通过。数量至少为 2 的条件匹配两厂，只有一厂的 D 被更新，返回 1。一厂合计 11，二厂仍为 6。再次提交相同值返回 0。
- T15、T10 明确 ID 更新第一次缺少可见性用途，角色配置返回 400。增加可见性声明、去重和集合完整性检查后，`Explicit_updates` 1/1 通过。本人 D 与无权记录混合时，被隐藏、缺失、外租户记录均返回 404，不含隐藏商品的成本、手机号和组织标识。混入可见但无权的 A 或夹带转移均为 403。两厂数量仍为 9、6。保存 A、D 前由独立请求转移 D，原批次返回 409，两厂数量为 1、14。提交重复 A 仅一次生效。
- T10 批量删除首次缺少删除用途，配置角色返回 400。增加独立操作和原记录范围后，在 `23a8e5f` 的联合回归中通过。空 ID、条件与 ID 并用、删除夹带修改均为 400。混合 A、B 删除失败后两厂数量不变。保存前移走 D 导致批量删除回滚，A 仍存在。按重复 ID 删除 D、再按数量条件删除本人 C，各返回 1，保留 A、B。
- 选择条件使用商品普通字段数量下限，ID 使用既有主键名称。为避免加载无界集合，同步入口限定 1000 个输入 ID 或 1000 条条件命中记录，超限整批拒绝。

### 构建与回归

从 `aspnet-core` 使用 .NET 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=2` 并清除 `Audit__RetentionDays`。以 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1` 和 `dotnet build test/Nexus.Architecture.Tests -m:1` 构建，以 `dotnet vstest` 执行生成的 DLL。容器由测试夹具隔离和释放。

- `23a8e5f` 筛选 `FullyQualifiedName~ProductBatchTests|FullyQualifiedName~A_transfer_between|FullyQualifiedName~IntegrationTests.Architecture`，9/9 通过。通用架构 159/159 通过，均无跳过。IAM 集成构建存在既有 `Organizations/PositionApiTests.cs:67` CS8604 可空参数警告。架构构建 0 警告，两个工程均 0 错误。
- 快进同步集成头 `a4eab11` 后使用相同命令加 `--no-restore` 构建，警告和错误数量不变。筛选 `FullyQualifiedName~ProductBatchTests|FullyQualifiedName~ProductPolicyTests|FullyQualifiedName~IntegrationTests.Architecture`，10/10 通过。通用架构 159/159 通过，均无跳过。未重复运行全量解决方案。
- 已检查本工单、变更记录、当前文档中的 14 个本地链接与锚点、功能目录及 `git diff --check`。
