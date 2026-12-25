# 0018 File 集成评审修复

## 背景、变更内容与范围

工单 01～20 集成后，按 0549edd 规格与规范评审复核并修正合并恢复、版本发布、物理清理、存储读取和传输契约。功能级变更，对应[当前设计](../design.md)。

## 影响分析与不涉及范围

沿用 File 模块、PostgreSQL、已有 Worker 和两种存储适配器。兼容既有 HTTP 调用，涉及持久化时新增迁移。无跨模块生产依赖。新增实例检查游标，Worker 使用专用存储枚举权限。不涉及权限体系重设、生产部署、历史迁移改写或再次全量造数。

## 测试边界

按既定 Unit Test、Integration Test、Static Analysis 和 Build Verification 逐项回归。编号对应规格、S 对应规范、J 对应建议。

- 1、4 HTTP 会话重试、租约和到期时间，覆盖中断、冲突及临时提交失败，不模拟断电。
- 5、J4 两种上传、版本及查询 API，覆盖 MIME、创建和追加，不做内容嗅探。
- 6、7、S2 Worker、存储接口和隔离存储，覆盖多实例清理、取消和孤立内容报告，不删未知对象，不检查外部命名空间。
- S4、S5、S6 存储聚合与输入契约、应用服务，覆盖状态、不可变字段和无效输入，不测其他厂商。

## 实施结果

| 事项 | 实施与验证 |
| --- | --- |
| 1 | 同步合并持久化 15 分钟租约。Synchronous_takeover 复现已写入 Merging 但完整对象缺失，修复前重试一直返回 202，修复后另一 API 能复用原分片完成。Merge_lease 用可控时间验证有效租约排他，过期接管后旧执行者不能释放新租约。Completion_retry 同时验证旧对象可复用，等长损坏对象拒绝发布。异步 Merged 仍由客户端明确重试。 |
| 4 | Concurrent_appends 在冲突后把测试会话期限提前两小时，修复前无效重试会续期，修复后 409 保持期限。Completion_retry 在临时故障下验证有效重试续期。 |
| 5、J4 | [契约](../openapi.yaml)增加可选 contentType，省略时保留原重放参数及默认类型。发布领域服务拆分创建和追加，共用 Blob 登记。Pdf_search 用同一内容验证表单、分片及追加后按 application/pdf 查到三个文件。 |
| 6、S2 | 每实例限额独立。Cleanup_isolates 令同一实例各 500 个 Blob 和会话无法清理，修复后保留这批失败记录，另一实例正常清理。Cancelled_delete 验证传递取消令牌和幂等重试，提交后补偿单独限时 10 秒。 |
| 7 | Inventory_reports 验证识别已失去登记的完整对象，跳过有效对象，两种内容均可读。扫描游标由 CleanupInventory 迁移增加。未知归属只记警告和任务进度，不做删除。 |
| S4、S5、S6 | 读取统一由存储聚合判定，Reads_survive 覆盖四种状态。创建、更新的存储输入分离，原位置与提供程序允许回传核对。创建上传、元数据和版本恢复的基础校验移入 Contracts，保留业务错误码。 |

上线前停写并备份数据库与存储，按[迁移说明](../../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/README.md)更新到 CleanupInventory，再启用 API 和 Worker。保留旧请求的重放规则，不回填历史文件 MIME。部署回退需恢复对应备份，避免遗失目录保护标记与检查位置。

### 验证汇总

2026-12-25，在独立工作树的 aspnet-core 按[回归说明](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#传输进程中断与真实站点)执行。常规集成 104 项通过，4 项按专用环境拆开，分别见[隔离预览](../../explorer/changes/0009-review.md)和[容量校准](../../organization/changes/0012-review.md)。SeaweedFS 隔离桶执行 Fixtures/run-s3.sh，50/50 通过。经真实登录和网关执行的文件夹恢复在两种存储分别通过。根据 TRX 用例名逐项核对[工单 19 的 24 个场景](0017-resilience.md)，磁盘与 S3 均有通过记录。1 GiB 实传的 128 片中，重启后只补传缺失的 124 片。磁盘、S3 整项用例耗时分别为 56.26 秒和 52.17 秒，包含夹具与校验，不代表纯传输吞吐。

同步中断场景通过持久化中断状态复现，实际终止独立进程的用例覆盖异步 Worker。保留 10 GiB 上限，未实传 10 GiB。没有改写历史迁移或历史验收数据。
