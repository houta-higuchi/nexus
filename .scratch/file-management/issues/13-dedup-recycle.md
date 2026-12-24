Status: ready-for-agent
Blocked by: 12

# 13 共享内容、回收站及历史保留

## 交付内容

落实内容去重、临时文件清理、回收站、操作历史和延迟回收。阶段一创建的文件应兼容最终模型。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/domain-model.md) · 阶段 3 · F02 F03 F08 · [联调场景](../../../docs/file/upload/design.md) 5 10 11 22

## 验收条件

- [x] Integration Test　并发上传相同内容，同一实例保留一份有效 Blob 和独立文件。回收站内历史版本仍保护 Blob，恢复会重新归档。
- [x] Integration Test　最后引用消失后等待 24 小时。再次引用取消待清理，实际删除时禁止新引用，失败可重试。残留分片清理不误删共享内容。
- [x] Unit Test　可控时钟覆盖回收站 30 天、任务明细 90 天、永久删除后历史 180 天。未变化的重算不产生业务变更日志。

## Comments

基线 `af4b4bf4b53aa87738624f604f9a0bee0d8b9ad8` 已含 12。见[实施记录](../../../docs/file/organization/changes/0010-retention.md)、[管理接口](../../../docs/file/organization/openapi.yaml)、[清理与保留](../../../aspnet-core/services/src/Nexus.File.Worker/README.md#清理和保留)。

在 `aspnet-core/` 下执行。每份新增迁移前重新构建迁移宿主。EF 工具 10.0.6 提示低于运行时 10.0.11。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
dotnet restore Nexus.slnx -v:q
project=modules/file/src/Nexus.File.EntityFrameworkCore
for name in RecycleFiles FileOperations CleanupRetention; do
  dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
  /private/tmp/nexus-file-ef/dotnet-ef migrations add "$name" --context FileDbContext --project "$project" --startup-project services/src/Nexus.DbMigrator --no-build
done
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 -v:q --logger 'console;verbosity=normal'
dotnet vstest modules/file/test/Nexus.File.*.Tests/bin/Debug/net10.0/Nexus.File.*Tests.dll
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 -v:q --logger 'console;verbosity=normal' --logger trx
WEED_BIN=/private/tmp/nexus-file-deps/weed modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh
```

按场景在 `aspnet-core/modules/file/src/` 运行，先测保留策略，再测单个 HTTP 或 Worker 行为。只改测试时也使用 `-p:BuildProjectReferences=false`。首轮测试复现了保留类型缺失、回收站和历史接口 404、批量操作 400、待清理内容被重新引用后时间戳仍在、清理后仍有过期会话和任务。回收站用例补齐了测试所需的已注册普通标签。首次 Worker 清理在事务外逐条查保护对象时未能完成，调整为认领会话的事务内按实例和对象键批量复核。旧版无期限完成会话初测仍残留 1 条，补齐创建时间起算的期限。

```sh
dotnet test ../test/Nexus.File.Domain.Tests --no-restore -m:1 -v:q --filter FullyQualifiedName~FileRetentionTests
I=../test/Nexus.File.IntegrationTests
dotnet build "$I" --no-restore -m:1 -v:q
dotnet vstest "$I/bin/Debug/net10.0/Nexus.File.IntegrationTests.dll" --TestCaseFilter:FullyQualifiedName~RecycleTests --logger:'console;verbosity=normal'
dotnet vstest "$I/bin/Debug/net10.0/Nexus.File.IntegrationTests.dll" '--TestCaseFilter:FullyQualifiedName~Concurrent_purge|FullyQualifiedName~Cleanup_skips|FullyQualifiedName~Worker_purges|FullyQualifiedName~Reuse_cancels' --logger:'console;verbosity=normal'
```

在 `aspnet-core/` 重新构建解决方案并执行架构、三个测试程序集、旧版会话与并发专项。以下 SQL 脚本只在一次性 PostgreSQL 16.16 实例执行。migration13.sql 由两段 EF 脚本生成，在 DiskUpload 提交后写一份文件、V1、物理内容登记，升级后断言当前指针、Blob 和初始可引用状态。回退至 StorageCredentials 后再次升级并重复断言。

```sh
dotnet vstest modules/file/test/Nexus.File.IntegrationTests/bin/Debug/net10.0/Nexus.File.IntegrationTests.dll '--TestCaseFilter:FullyQualifiedName~Legacy_upload|FullyQualifiedName~Cleanup_removes' --logger:'console;verbosity=normal'
WEED_BIN=/private/tmp/nexus-file-deps/weed modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh 'FullyQualifiedName~Legacy_upload|FullyQualifiedName~Concurrent_purge|FullyQualifiedName~Cleanup_removes'
project=modules/file/src/Nexus.File.EntityFrameworkCore
for pair in "0 CleanupRetention" "CleanupRetention StorageCredentials"; do
  /private/tmp/nexus-file-ef/dotnet-ef migrations script "${pair% *}" "${pair#* }" --context FileDbContext --project "$project" --startup-project services/src/Nexus.DbMigrator --no-build -o "$project/obj/${pair#* }.sql"
done
/private/tmp/nexus-file-ef/dotnet-ef migrations has-pending-model-changes --context FileDbContext --project "$project" --startup-project services/src/Nexus.DbMigrator --no-build
(cd "$project/obj" && /usr/bin/python3 /private/tmp/nexus-file-pg/with-pg.py psql -X -w -v ON_ERROR_STOP=1 -f migration13.sql)
```

在工作树根目录执行契约和文档检查。沿用临时 Microsoft.OpenApi 验证工程。

```sh
checker=aspnet-core/modules/file/test/Nexus.File.IntegrationTests/obj/contract13
mkdir -p "$checker"
cp /private/tmp/nexus-file-contract.*/validate.csproj "$checker"
count=$(grep -c '^  /api/file/' docs/file/organization/openapi.yaml)
sed -e 's/result.Diagnostic.Errors)/result.Diagnostic!.Errors)/' -e "s/Count==10/Count==$count/" /private/tmp/nexus-file-contract.*/Program.cs > "$checker/Program.cs"
dotnet run --project "$checker/validate.csproj" -- docs/file/organization/openapi.yaml
python3 /private/tmp/nexus07links.py
git diff --check
git diff --cached --check
git merge-base --is-ancestor file-management-integration HEAD
```


解决方案构建零警告、零错误。架构 158 项，领域 14 项，应用和 EF 各 1 项通过。File 默认集成 76 项和隔离 SeaweedFS 32 项通过，TRX 无跳过。两套回归覆盖新增的 6 项回收站测试。另加永久删除与上传争锁、取消后在途写入保护和旧版无期限兼容三项，磁盘锁与保留期专项 4 项通过。补齐旧版期限后重跑解决方案构建、架构和三个测试程序集，以及磁盘会话 2 项和 S3 会话及并发 3 项，均通过。专项与整套回归有重叠。早期清理失败的 3 项在修正引用查询后的整套回归均通过。

EF 检查无模型差异。早期文件升级、三份迁移回退与再升级通过。管理契约 27 条路径零错误零警告。10 份 Markdown、194 处相对链接及目录检查通过。重算无变化使用 PostgreSQL 与 Worker 的 Integration Test 直接核验操作历史。删除失败注入使用磁盘，S3 实测限隔离 SeaweedFS。只有初始化而未登记会话的 S3 上传仍沿用桶侧生命周期。无剩余工单阻塞。
