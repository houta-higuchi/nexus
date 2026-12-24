Status: ready-for-agent
Blocked by: 11

# 12 多存储实例、平滑只读与统计

## 交付内容

实现存储实例、默认选择、连接测试、状态转换、统计与配置接口。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 3 · F03 · [联调场景](../../../docs/file/upload/design.md) 20 24

## 验收条件

- [x] Integration Test　默认实例切换只影响新会话，历史版本仍从原实例读取。排空期间已有会话继续，转只读后禁止写，紧急停用后拒绝读写。
- [x] Integration Test　备用实例可写时模拟默认实例缺失或不可写，普通上传和创建会话都返回明确错误，备用实例写入数保持为零。
- [x] Integration Test　密钥加密保管且不得出现在查询、日志及错误中。已有内容的实例不能直接删除或改物理位置，容量和对象数量可复核。

## Comments

基线 `771f9f03d89ce5e9c0d36307f8c19b5dbf6f7d5c` 已合入 11。见[实施记录](../../../docs/file/upload/changes/0016-storage.md)、[配置与密钥](../../../aspnet-core/modules/file/src/Nexus.File.Storage/README.md#多实例管理)及[接口](../../../docs/file/upload/openapi.yaml)。

在 `aspnet-core/` 下执行。每次迁移前构建 DbMigrator。EF 工具为本机 10.0.6，提示低于运行时 10.0.11。检查新增列、种子更新、索引和回退脚本，迁移仅应用到隔离的 PostgreSQL。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -v:q
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add StorageLocations --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
/private/tmp/nexus-file-ef/dotnet-ef migrations add StorageCredentials --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 -v:q --logger 'console;verbosity=normal'
dotnet vstest modules/file/test/Nexus.File.*.Tests/bin/Debug/net10.0/Nexus.File.*Tests.dll
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 -v:q --logger 'console;verbosity=normal' --logger trx
WEED_BIN=/private/tmp/nexus-file-deps/weed modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh
WEED_BIN=/private/tmp/nexus-file-deps/weed modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh 'FullyQualifiedName~StorageCredentialsTests'
```

专项在集成测试项目目录用 `dotnet build --no-restore -m:1 -v:q` 和 `dotnet vstest bin/Debug/net10.0/Nexus.File.IntegrationTests.dll --TestCaseFilter:FullyQualifiedName~Original_disk_rejects --logger:'console;verbosity=normal'` 等命令按场景筛选。仅改测试时也用 `-p:BuildProjectReferences=false`。首次访问管理接口返回 404 或 405，停用后仍能上传分片、取消期间仍有写入时能转只读、旧磁盘变更根目录后仍接受上传，均返回了错误的成功响应。S3 实例创建最初返回 400。对应行为逐项修复并复跑。

在工作树根目录使用既有 OpenAPI 验证器，将预期路径数从 10 更新到 15。

```sh
checker=aspnet-core/modules/file/test/Nexus.File.IntegrationTests/obj/contract12
mkdir -p "$checker"
cp /private/tmp/nexus-file-contract.*/validate.csproj "$checker/"
sed 's/result.Diagnostic.Errors)/result.Diagnostic!.Errors)/' /private/tmp/nexus-file-contract.*/Program.cs > "$checker/Program.cs"
sed -i '' 's/Count==10/Count==15/' "$checker/Program.cs"
dotnet run --project "$checker/validate.csproj" -- docs/file/upload/openapi.yaml
python3 /private/tmp/nexus07links.py
git diff --check
git diff --cached --check
git merge-base --is-ancestor file-management-integration HEAD
```

旧版种子在首次写入时固定位置后，复跑解决方案构建、架构、三个 File 测试程序集、原盘配置漂移专项和凭据专项。凭据专项改为独立 Worker 进程，显式清除继承环境中的 S3 身份，只注入位置、保护密钥与必要的宿主配置。另在最终构建执行以下筛选。

```sh
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 -v:q --logger 'console;verbosity=normal' --logger trx --filter 'FullyQualifiedName~Storages|FullyQualifiedName~DiskUploadTests'
WEED_BIN=/private/tmp/nexus-file-deps/weed modules/file/test/Nexus.File.IntegrationTests/Fixtures/run-s3.sh 'FullyQualifiedName~Range_resume|FullyQualifiedName~Cancellation_seals|FullyQualifiedName~Async_failure_is_visible|FullyQualifiedName~Ordinary_file_above'
```

解决方案构建零警告、零错误。架构 158 项、领域 13 项、应用 1 项及 EF 1 项均通过。补旧版位置绑定前，File 默认集成 69 项、隔离 S3 26 项全通过。最终构建复跑存储和磁盘 17 项、隔离 S3 传输 5 项、真实 Worker 子进程凭据 1 项，均通过。TRX 无跳过，复跑与前述套件部分重叠。OpenAPI 15 条路径零错误零警告，脚本对照七个存储操作与控制器路由一致。10 份 Markdown 共 178 处相对链接与目录检查通过。Git 差异及集成基线检查通过。

配置路由与 DTO 随本单确定，宿主预配置位置别名，排空后由管理端显式请求只读。统计仅包含已登记物理 Blob。旧实例首次写入前需核对原位置。S3 验证限于隔离的 SeaweedFS，未验证其他厂商。无本单剩余阻塞。
