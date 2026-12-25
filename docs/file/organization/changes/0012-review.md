# 0012 File 集成评审修复

## 背景、变更内容与范围

工单 01～20 集成后，按 0549edd 规格与规范评审复核并修正归档重算、清理空目录、回收站恢复、任务、标签和目录契约。功能级变更，对应[当前设计](../design.md)。

## 影响分析与不涉及范围

沿用 File 模块、PostgreSQL、已有 Worker 和两种存储适配器。兼容既有 HTTP 调用，涉及持久化时新增迁移。无跨模块生产依赖。应用层显式引用仓库统一版本的 Riok.Mapperly 编译期生成器。不涉及权限体系重设、生产部署、历史迁移改写或再次全量造数。

## 测试边界

按既定 Unit Test、Integration Test、Static Analysis 和 Build Verification 逐项回归。编号对应规格、S 对应规范、J 对应建议。

- 2、3 Worker 和 PostgreSQL 归档接口，覆盖无效候选、受阻目录与后续文件、恢复，不穷举所有并发次序。
- 8、S3 目录和回收站接口、数据库操作，覆盖清理保护、批量恢复和 SQL 往返，不承诺生产吞吐。
- S5、S6、S8、J5 契约、应用服务、映射器和批量任务，覆盖输入拒绝、映射值和受理动作，不覆盖任意外部客户端。
- S9、J1 共享类型结构、任务目标及模型兼容，不改历史迁移。

## 实施结果

| 事项 | 实施与验证 |
| --- | --- |
| 2 | 一页候选全部失效时继续从本页末尾读取。Empty_candidate_page 构造过期候选和下一页有效文件，修复前漏掉后者，修复后能归档。 |
| 3 | DeferBlockedArchive 迁移为重算过程增加单文件子事务，保留受阻文件原来源，记录异常并排队普通归档。Blocked_recalculation 暂停 501 节点的子树删除，验证兄弟路径继续处理，受阻文件随后能独立恢复。 |
| 8 | CleanupInventory 迁移记录人工配置和扫描游标。Cleanup_prunes 仅移除空闲自动叶子，保留人工改名、文件关联、含子节点及规则根目录。旧库已脱离维护的自动目录没有历史配置标记，升级时按人工配置保留。 |
| S3 | 恢复时持共享结构锁，在数据库中递归筛选有效的快照目录并批量写入来源。Restore_writes 验证 16 个有效目录和一个缺失目录，原实现 102 条 EF 命令，修复后不超过 10 条，恢复 16 个来源。 |
| S5、S6 | Create_and_update 对三组服务核对独立输入，创建归档规则不接受修订号，更新要求原修订。筛选、标签和批量参数的基础约束由 Contracts 处理。Batch_rejects 覆盖空元素、空白名称、空子标签和反向大小范围，HTTP 400 且没有登记任务。 |
| S8、S9 | 标签和子标签使用模块级 IObjectMapper 映射。Application_resolves_its_mapper 在无 HTTP 与数据库环境核对全部返回字段。FileTaskGroup 和 UploadLimits 移到 Enums、Constants，命名空间保持不变。 |
| J1、J5 | 任务聚合使用 TargetId，由 EF 映射到原 FileId 列。Accepted_batch_operations 通过真实 Worker 逐一验证增删标签、关联、移动、取消关联、删除和恢复均受理并完成。 |

上线前停写，备份数据库和存储，按[迁移说明](../../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/README.md)部署。历史迁移不变。降级会移除保护标记和检查位置，实际回滚需恢复匹配的备份。

### 验证汇总

2026-12-25，在 aspnet-core 执行 dotnet build Nexus.slnx --no-restore -m:1，零警告、零错误。dotnet test --no-build -m:1 分别运行架构、File 应用、领域和 EF 工程，通过 158、4、16、1 项。架构首轮发现新增准入类型的命名空间不匹配，修正后复验通过。常规和 S3 集成详见[传输回归](../../upload/changes/0018-review.md)。

在独立 PostgreSQL 16 对 dotnet-ef migrations script 导出的 SQL 验证 BlobThumbnails → CleanupInventory → BlobThumbnails → CleanupInventory。初次导出发现回填语句缺少终止符，补齐后验证迁移版本、归档函数、目录标记及升级前样本保留均通过。EF 工具 10.0.6 提示版本低于运行时 10.0.11。修正后再按[专项命令](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#集成评审回归)验证 5/5，通过准入、目录保护、未登记对象和两种重算异常。

按[容量说明](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#隔离容量验证)执行 Capacity/run.py pilot，3 个阶段各 1 项通过。10 万历史、1,000 新增、1 万手动关联和 5 万匹配，100 个并发普通上传与 1 GiB 的 128 片均零失败。历史游标 500、已提交 750 时终止首进程，重算 5 万份用时 80.06 秒，105 个任务零失败、零重试，关联和归档历史断言通过，临时集群已停止。本轮只复跑校准，历史[全量数据](0011-capacity.md)来自修复前，不将其作为本次性能成绩。
