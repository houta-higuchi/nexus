Status: ready-for-agent
Blocked by: 07

# 08 两级标签、生命周期与上传校验

## 交付内容

建立标签、子标签、文件标签关联及管理接口。接入会话创建与最终提交校验。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/design.md) · 阶段 2 · F01 F05 · [联调场景](../../../docs/file/upload/design.md) 6 14

## 验收条件

- [x] Unit Test　一级名称不区分大小写，子标签值区分大小写。普通标签不能带值，分类必须带值。保留含分隔符的原值。
- [x] Integration Test　并发创建同一子标签只保存一条。数据库拒绝跨分类引用及重复普通标签。停用后不新增关联，已使用的标签不能删除。
- [x] Integration Test　缺少一级标签时拒绝创建会话。传输期间目录或标签失效时，修正元数据后继续提交。

## Comments

基线 `78564b671fda8b2c12407a83e64500badbfdd0fd` 已合入 07。见[实施记录](../../../docs/file/organization/changes/0007-tags.md)、[管理契约](../../../docs/file/organization/openapi.yaml)和[传输契约](../../../docs/file/upload/openapi.yaml)。在 `aspnet-core/` 使用下列命令。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1 -p:NuGetAudit=false -v:q
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add FileTags --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet vstest modules/file/test/Nexus.File.*.Tests/bin/Debug/net10.0/Nexus.File.*Tests.dll
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1
/private/tmp/nexus-file-ef/dotnet-ef migrations has-pending-model-changes --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
```

每轮专项在 `aspnet-core/modules/file/` 运行 `dotnet test test/Nexus.File.Domain.Tests --no-restore -m:1 -v:q --filter FullyQualifiedName~TagTests` 或 `dotnet test test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --logger 'console;verbosity=normal' --filter FullyQualifiedName~Database_rejects`，后续分别替换筛选词为 Management_protects、Uploads_validate、Correct_tags、Revise_file_tags。部分失败用例加 `-p:BuildProjectReferences=false`。依次复现类型缺失、标签表不存在、管理路由 404、上传创建和元数据修正拒绝 tags、文件调整 404。各轮实施后专项通过。EF 工具 10.0.6 低于运行时 10.0.11，迁移生成成功，快照无待迁移差异。

在工作树根执行以下检查。

```sh
dotnet /private/tmp/nexus-file-contract.*/bin/Debug/net10.0/validate.dll docs/file/organization/openapi.yaml
dotnet /private/tmp/nexus-file-contract.*/bin/Debug/net10.0/validate.dll docs/file/upload/openapi.yaml
sed 's|Files/File\]|Files/File Tags/Tag]|;s/Get|Post|Put|Delete/Get|Post|Put|Delete|Patch/' /private/tmp/nexus07routes.rb | ruby --disable-gems
python3 /private/tmp/nexus07links.py
git diff --check
git diff --cached --check
git merge-base --is-ancestor file-management-integration HEAD
```

管理和传输 OpenAPI 分别 14、10 条路径，均零错误、零警告。21 个管理操作与路由一致。Markdown 位置与链接、Git 差异及集成基线检查通过。

File 集成 49 项全过，含目录失效与 5 项标签专项。随后用 `dotnet test test/Nexus.File.Domain.Tests --no-restore -m:1 -v:q --filter FullyQualifiedName~TagTests -p:BuildProjectReferences=false --logger 'console;verbosity=normal'` 复现跨分类构造未抛业务异常，补充领域检查。重新执行解决方案构建、三个 File 测试程序集、架构测试并用 `dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 --filter FullyQualifiedName~TagTests` 回归。构建零警告、零错误，架构 154、领域 12、应用 1、EF 1、标签集成 5 项全过，无跳过。未扩大到规则处理，归档验证到任务可领取。无剩余阻塞。
