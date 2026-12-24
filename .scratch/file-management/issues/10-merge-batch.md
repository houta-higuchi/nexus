Status: ready-for-agent
Blocked by: 09

# 10 普通标签合并与批量任务控制

## 交付内容

实现普通标签合并、批量文件与目录操作和任务控制接口。管理端页面留到阶段四。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/design.md) · 阶段 2 · F04 F05 F07

## 验收条件

- [x] Integration Test　同一条启用或停用规则同时引用源、目标标签时拒绝整次合并，返回冲突清单，无部分写入。
- [x] Integration Test　正常合并去重、更新文件与规则修订并触发重算，完成后停用源标签。并发修改不能导致过期结果写回。
- [x] Integration Test　验证批量操作分页、失败明细、暂停后恢复与重试。取消支持取消的任务时，保留已成功提交的批次。

## Comments

基线 `1dae9798dc74866dddfa0c00317550c661d3a6b0` 已合入 09。见[实施记录](../../../docs/file/organization/changes/0009-merge-batch.md)、[管理契约](../../../docs/file/organization/openapi.yaml)和 [Worker 说明](../../../aspnet-core/services/src/Nexus.File.Worker/README.md)。

在 `aspnet-core/modules/file/` 按顺序执行专项。首次冲突用例也用 `dotnet test --no-restore -m:1 -v:q --filter FullyQualifiedName~Merge_conflicts` 在测试项目根执行，随后补用正常日志确认 404。失败阶段复用上轮业务程序集，补齐实现后去掉最后一个参数。以下展示首个筛选词，后续依次为 Merge_replaces、Task_controls、Batch_move、Matching_batch、Batch_tags、Large_tree_deletion。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet test test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --logger 'console;verbosity=normal' --filter FullyQualifiedName~Merge_conflicts --no-build
dotnet test test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --logger 'console;verbosity=normal' --filter FullyQualifiedName~Merge_replaces -p:BuildProjectReferences=false
dotnet test test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --logger 'console;verbosity=normal' --filter FullyQualifiedName~Merge_replaces
```

先后复现合并缺路由、无冲突时未受理、无任务查询、无批量入口、匹配条件被拒、标签数组无法绑定和删除进度缺失。批量标签首次负例收到模型绑定错误，调换断言顺序后确认有效请求缺少 tags 的绑定。专项随后逐项通过。首轮 BatchFiles 迁移生成暴露错误字段未映射，补齐显式私有写入后生成成功。

在 `aspnet-core/` 还原、构建和验证。三次生成迁移分别在对应建模后执行。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add TagMerge --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add TaskControl --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add BatchFiles --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 -v:q
dotnet vstest modules/file/test/Nexus.File.*.Tests/bin/Debug/net10.0/Nexus.File.*Tests.dll
/private/tmp/nexus-file-ef/dotnet-ef migrations has-pending-model-changes --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 -v:q --logger trx
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 -v:q --filter 'FullyQualifiedName~MergeBatchTests|FullyQualifiedName~DirectoryTests|FullyQualifiedName~Concurrent_uploads_archive' --logger trx
```

工作树根的静态检查复用上传契约验证器，在当前工作树 obj 内把路径预期值从 10 改为 23，补上可空性标记，复用目录路由脚本并加入标签、规则、任务控制器。

```sh
checker=aspnet-core/modules/file/test/Nexus.File.IntegrationTests/obj/contract10
mkdir -p "$checker"
cp /private/tmp/nexus-file-contract.*/validate.csproj "$checker/"
sed 's/Count==10/Count==23/;s/result.Diagnostic.Errors)/result.Diagnostic!.Errors)/' /private/tmp/nexus-file-contract.*/Program.cs > "$checker/Program.cs"
dotnet run --project "$checker/validate.csproj" -- docs/file/organization/openapi.yaml
sed 's|Files/File\]|Files/File Tags/Tag Archives/ArchiveRule Tasks/FileTask]|;s/Get|Post|Put|Delete/Get|Post|Put|Delete|Patch/' /private/tmp/nexus07routes.rb | ruby --disable-gems
python3 /private/tmp/nexus07links.py
git diff --check
git diff --cached --check
git merge-base --is-ancestor file-management-integration HEAD
```

解决方案构建零警告、零错误，架构 154、领域 13、应用 1、EF 1 和 File 集成 61 项全部通过，无跳过。完整回归启动后，进一步补测大型目录删除控制和进度。补齐操作名称及已处理数量，防止剩余规模低于阈值时重复删除绕过暂停。重新构建并复跑架构、领域、应用、EF 和 13 项相关集成，全部通过，13 项与完整回归重叠。EF 工具 10.0.6 低于运行时 10.0.11，未发现模型差异。OpenAPI 23 条路径零警告、零错误，32 项操作与显式控制器一致。脚本首轮编译的可空性提示已在临时验证器中处理。9 份 Markdown、135 处相对链接、目录结构及 Git 差异检查通过。

批量操作显式 ID 上限按 1000 个实现。全部匹配使用列表条件和创建时间上限，逐页读取当前结果。普通文件批量任务支持取消，合并、重算与目录树删除支持暂停恢复和失败重试。回收站操作及保留策略由 13 接入，扩展筛选和批量下载由 15 接入。无本单剩余阻塞。
