Status: ready-for-agent
Blocked by: 08

# 09 目录配置与按文件增量归档

## 交付内容

实现规则维护、历史回填、标签修订、启停与归档异常。接通上传登记的后台任务。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/design.md) · 阶段 2 · F04 F05 F07 · [联调场景](../../../docs/file/upload/design.md) 9 18

## 验收条件

- [x] Unit Test　覆盖生产文件和条码示例、缺失标签、单分类多值、多分类多值冲突、区分大小写和路径可逆转义。
- [x] Integration Test　依据双修订号阻止旧任务写入，普通标签改名同步递增引用规则修订号。多批重算中断恢复后不漏文件或重复关联。
- [x] Integration Test　记录跨批次的事务边界。每个文件独立提交，在移除旧来源后注入故障，该文件保留原关联，先前已提交的文件不回滚。重启后从持久化游标继续，重复处理未记录进度的文件不产生重复来源。
- [x] Integration Test　停用冻结已有关系，重新启用补算，删除只解除当前规则来源。复用手动目录时保留创建来源和维护限制。

## Comments

基线 `669c93ca40dd38960d1b2b5f13423b13c27028ca` 已合入 08。[实施记录](../../../docs/file/organization/changes/0008-archive.md) · [管理契约](../../../docs/file/organization/openapi.yaml) · [Worker 配置](../../../aspnet-core/services/src/Nexus.File.Worker/README.md)。

在 `aspnet-core/` 执行构建、迁移和回归。两次迁移分别在对应建模后生成。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1 -p:NuGetAudit=false -v:q
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add ArchiveRules --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add ArchiveSources --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 -v:q --filter FullyQualifiedName~Read_plans
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 -v:q --logger trx
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 -v:q
dotnet vstest modules/file/test/Nexus.File.*.Tests/bin/Debug/net10.0/Nexus.File.*Tests.dll
/private/tmp/nexus-file-ef/dotnet-ef migrations has-pending-model-changes --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
```

每轮专项在 `aspnet-core/modules/file/` 执行 `dotnet test test/Nexus.File.Domain.Tests --no-restore -m:1 -v:q --filter FullyQualifiedName~ArchiveTests` 或 `dotnet test test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --logger 'console;verbosity=normal' --filter FullyQualifiedName~Rename_revises`。后续筛选词依次为 History_and_upload、Disabled_rules、Restart_replays、Read_plans、Concurrent_uploads_archive。失败测试加 `-p:BuildProjectReferences=false`。依次复现匹配策略缺失、路由 404、未装配处理器导致任务超时、缺失维护状态、进度未记录游标文件修订号、单文件未保存双修订和复用待删除目录。

在工作树根执行以下检查。

```sh
checker=aspnet-core/modules/file/test/Nexus.File.IntegrationTests/obj/contract09
mkdir -p "$checker"
cp /private/tmp/nexus-file-contract.*/validate.csproj "$checker/"
sed 's/Count==10/Count==17/' /private/tmp/nexus-file-contract.*/Program.cs > "$checker/Program.cs"
dotnet run --project "$checker/validate.csproj" -- docs/file/organization/openapi.yaml
sed 's|Files/File\]|Files/File Tags/Tag Archives/ArchiveRule]|;s/Get|Post|Put|Delete/Get|Post|Put|Delete|Patch/' /private/tmp/nexus07routes.rb | ruby --disable-gems
python3 /private/tmp/nexus07links.py
git diff --check
git diff --cached --check
git merge-base --is-ancestor file-management-integration HEAD
```

上述规则、故障、生命周期及双修订专项通过。构建零警告、零错误，架构 154、领域 13、应用 1、EF 1、File 集成 54 项全部通过。补测联调场景 18 后加入待删除路径保护，在 `aspnet-core/` 重新运行 `dotnet build Nexus.slnx --no-restore -m:1 -v:q`、`dotnet test test/Nexus.Architecture.Tests --no-build -m:1 -v:q` 和 `dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 -v:q --filter FullyQualifiedName~ArchiveTests --logger trx`。构建零警告、零错误，架构 154 与归档 6 项通过，无跳过。两次集成运行重叠 5 项。

EF 工具 10.0.6 低于运行时 10.0.11，快照无差异。原验证脚本固定检查传输契约的 10 条路径，解析无错误但返回 1，故仅在本工作树 obj 下复制并将预期值改为 17 后重跑成功。临时验证器编译出现 CS8602 可空性提示，管理 OpenAPI 17 路径零错误、零警告，26 个操作与显式路由一致。链接、目录、Git 差异、基线检查通过。无剩余阻塞。工单 20 再测容量。
