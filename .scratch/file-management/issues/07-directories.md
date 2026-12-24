Status: ready-for-agent
Blocked by: 06

# 07 虚拟目录树、文件关联和独立副本

## 交付内容

实现父子目录、目录操作、文件和关联来源，补充目录及复制接口契约。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/domain-model.md) · 阶段 2 · F02 F04

## 验收条件

- [x] Unit Test　根级及同级目录名称区分大小写，禁止完全重名和目录环。文件允许同名。
- [x] Integration Test　同一位置手动来源和两个规则来源只展示一行。并发解除和追加来源不产生孤立关联。最后一个来源解除后文件保留。
- [x] Integration Test　复制只带当前内容、描述及扩展属性，从 V1 开始，默认不复制标签。剪切移动手动来源。删除目录保留文件及版本。

## Comments

基线 `1213da0` 已合入 06。见[实施记录](../../../docs/file/organization/changes/0006-directories.md)和[管理契约](../../../docs/file/organization/openapi.yaml)。在 `aspnet-core/` 执行以下命令。两个迁移分别在对应模型加入时生成。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1 -p:NuGetAudit=false -v:q
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add VirtualDirectories --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add DirectorySources --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet vstest modules/file/test/Nexus.File.*/bin/Debug/net10.0/Nexus.File.*Tests.dll
```

从 `aspnet-core/modules/file` 执行 `dotnet test test/Nexus.File.Domain.Tests --no-restore -m:1 -v:q --filter FullyQualifiedName~DirectoryTests`。从同一目录执行 `dotnet test test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --logger 'console;verbosity=normal' --filter FullyQualifiedName~Tree_is_authenticated` 并依次用 Concurrent_sources、Delete_subtree、Upload_target、Clipboard、Large_tree 替换筛选词。部分失败用例加 `-p:BuildProjectReferences=false` 复用已有构建。

先后复现缺少目录模型、移动方法与来源仓储，目录入口 404、删除 405、上传拒绝 directoryId、剪切 404、501 个子目录仍同步删除。修复后各专项通过。补测排队期间的写入，子目录创建意外返回 200，增加父链检查后重新构建，执行架构检查及 `dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 --filter FullyQualifiedName~DirectoryTests --logger 'console;verbosity=normal'`。

工作树根对 docs/file 下 organization 和 upload 的 openapi.yaml 分别执行 `dotnet /private/tmp/nexus-file-contract.*/bin/Debug/net10.0/validate.dll` 并传入文件名，9 和 10 条路径均零错误、零警告。另执行 `python3 /private/tmp/nexus07links.py` 检查改动文档位置、相对链接及锚点，以及 `git diff --check`、`git diff --cached --check` 和 `git merge-base --is-ancestor file-management-integration HEAD`。

运行 `ruby --disable-gems /private/tmp/nexus07routes.rb` 比较新控制器和管理契约，12 项匹配。从 aspnet-core 执行 `/private/tmp/nexus-file-ef/dotnet-ef migrations has-pending-model-changes --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build`，无待迁移差异。EF 工具 10.0.6 低于运行时 10.0.11，重复迁移及快照验证均通过。

解决方案构建零警告、零错误。架构 154 项通过，File 领域 10、应用 1、EF 1、集成 44 全部通过，无跳过。最后补充排队删除保护后重新构建，架构 154 和目录集成 6 项均通过。目录与关联合计超过 500 条转入 Worker，验证样本为 501 个子目录。规则来源通过领域仓储写入，默认副本通过新文件 V1、独立身份和标签修订 0 验证。真实标签及选择性复制、规则计算及维护关系依赖后续工单。本单无剩余阻塞。
