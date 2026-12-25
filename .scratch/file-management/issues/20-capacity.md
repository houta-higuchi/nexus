Status: ready-for-agent
Blocked by: 19

# 20 容量验证与五阶段验收汇总

## 交付内容

在可复现的隔离环境生成数据，记录机器资源、实例数、批次、并发数、原始命令和结果。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/design.md) · 阶段 5 · F01 F02 F03 F04 F05 F06 F07 F08 · [联调场景](../../../docs/file/upload/design.md) 18 21

## 验收条件

- [x] Integration Test　覆盖千万级文件、百万文件单目录、五百万匹配归档、单文件 50 标签及每日新增十万文件基准。检查分页、重算恢复和数据正确性。
- [x] Integration Test　覆盖 100 个并发上传客户端和 1 GiB 单文件实传（默认 128 片），记录吞吐、延迟、内存、事务时间和失败数。验证历史重算期间新文件仍可被独立处理。
- [x] Static Analysis　汇总 F01～F08 及场景编号对应的实测证据，分列 1 GiB 实传结果和[工单 03](03-resumable.md) 的 10 GiB 无大载荷边界测试结果。明确未覆盖项，不将设计目标或缩小规模的结果记为全量达标。

## Comments

### 基线与校准

从 file-management-integration 的 862a2501f3ab3dca8343e77490f8769cbeca8039 创建 file-management-20，19 已合入。先登记[变更和五阶段证据](../../../docs/file/organization/changes/0011-capacity.md)。测试先得到目录总数 0/10,000、游标 0/500、发布数 0/100 及 100/101 的预期失败，再逐步增加造数、真实 Worker、普通和分片传输。

以下在 aspnet-core/ 执行。复现脚本和依赖见[测试说明](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#隔离容量验证)。

```sh
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
export DOTNET_PROCESSOR_COUNT=4
export PGBIN=/private/tmp/nexus-file-pg/pg16/bin
file=modules/file/test/Nexus.File.IntegrationTests
dotnet build Nexus.slnx -m:1 -p:NuGetAudit=false
dotnet build "$file" --no-restore -m:1 -p:BuildProjectReferences=false
/usr/bin/python3 "$file/Capacity/run.py" pilot
```

最终校准脚本强制核对三个 TRX 各有一个通过的用例。10 万历史、1,000 新增、1 万直接关联和 5 万匹配通过，含独立上传和恢复，105 项任务无失败或重试。该组仅用于校准。macOS 上的 PeakWorkingSet64 返回 0，改为按 100 ms 采样实际 RSS。

### 构建及回归

```sh
export DOTNET_PROCESSOR_COUNT=2
dotnet build Nexus.slnx --no-restore -m:1
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
for i in modules/file/test/*.Tests; do dotnet test "$i" --no-build -m:1; done
dotnet test modules/file/test/Nexus.File.Domain.Tests --no-build -m:1 --filter FullyQualifiedName~UploadSessionTests
dotnet test "$file" --no-build -m:1 --filter 'FullyQualifiedName~RecoveryTests|FullyQualifiedName~ArchiveTests|FullyQualifiedName~ExplorerTests' --results-directory "$file/obj/cap-regression" --logger trx
```

构建 0 警告、0 错误，架构 158/158，应用、领域、EF 各 1、14、1 项通过，受影响的恢复、归档和列表集成 10/10，通过用例无跳过。UploadSessionTests 另跑 5/5，10 GiB 整数长度对应 1,280 片，两种入口均拒绝多一字节。未生成 10 GiB 载荷。本单没有更改生产接口、迁移或前端。双存储和浏览器复用工单 19 的实测记录。

### 全量执行与结果

复现命令为 `DOTNET_PROCESSOR_COUNT=4 /usr/bin/python3 "$file/Capacity/run.py" full`，沿用上方 PGBIN。实际长跑期间在同一独立实例分段执行，先启动造数，开发、校准和构建后续测试，再用同一数据库和临时存储完成传输、重算。仓库脚本已将以下三个阶段串联。脚本重新生成端口和目录，不复用下方本次运行的路径。

```sh
export DOTNET_PROCESSOR_COUNT=4
export file NEXUS_FILE_CAPACITY=full NEXUS_FILE_METRICS=/private/tmp/cap20-full.txt
/usr/bin/python3 /private/tmp/nexus-file-pg/with-pg.py bash --norc
# 以下在包装脚本创建的 shell 中执行，目录取自当次启动信息
export NEXUS_FILE_DISK=/private/tmp/nexus-file-pg/run-trqropy7/storage
dotnet test "$file" --no-build -m:1 --filter FullyQualifiedName~CapacityTests.Load --logger trx >/private/tmp/cap20-full.log 2>&1
for method in Upload_concurrent Recover_archive; do
  dotnet test "$file" --no-build -m:1 --filter "FullyQualifiedName~CapacityTests.$method" --results-directory "$file/obj/cap-full" --logger "trx;LogFileName=$method.trx" >> /private/tmp/cap20-full.log 2>&1 || break
done
psql -X -w -v ON_ERROR_STOP=1 -qAt <<'SQL'
SELECT "Status","Progress","RetryCount" FROM "FileTasks" WHERE "Type"='Recalculate';
SELECT "Uses" FROM "ArchiveRuleDirectories";
SELECT wal_bytes FROM pg_stat_wal;
SELECT temp_bytes FROM pg_stat_database WHERE datname=current_database();
SQL
exit
```

本次三个 TRX 各 1/1 通过，实际用例时长分别为 39 分 02.88 秒、43.63 秒和 1 小时 39 分 35.91 秒。造数阶段 Npgsql 使用默认连接池上限 100，最终脚本统一采用后两阶段的上限 120。造数阶段为单路，未改变分布或断言。独立脚本启动时校验集群、回环地址与版本。包装脚本正常停止并移除本次临时库和存储。

- 历史 1,000 万、当日批量新增 10 万、百万目录第 1、2、10,000 页及 50 个标签通过。
- 100 个并发普通上传 8.824 秒，1 GiB 分 128 片传输 27.974 秒并完整回读。两组均无失败。
- 历史游标 500、已提交 750 时独立处理新文件，终止首进程后接管。5,000,000 份重算 5,913.97 秒，105 个任务均完成，全部关联和归档历史检查通过。详细口径、未覆盖项及[原始指标](../../../docs/file/organization/changes/0011-capacity-metrics.txt)见[验收记录](../../../docs/file/organization/changes/0011-capacity.md)。

### 静态检查

在工单根目录执行 `python3 /private/tmp/cap20-links.py`、`ruby --disable-gems /private/tmp/cap20-contract.rb`。检查当前文档、工单和测试说明的本地链接、锚点、19 张前置工单勾选、F01～F08 和 24 行双存储通过记录。三份 OpenAPI 有 60 个不重复操作 ID，297 处内部引用均可解析。工单和功能文档沿用现有目录。运行 `git diff --check`、`git diff --cached --check`、`git merge-base --is-ancestor file-management-integration HEAD`。无剩余阻塞。
