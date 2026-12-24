Status: ready-for-agent
Blocked by: 14

# 15 扫码、标签组合和批量文件操作

## 交付内容

接入服务端检索、归档筛选和批量选择。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F04 F05 F06

## 验收条件

- [x] Integration Test　键盘扫码并回车后，完全匹配标签值优先。验证分类精确检索、大小写、含斜杠工单及 AND 和 OR 组合。
- [x] Integration Test　验证文件名、时间、大小、类型、来源、目录子树及归档状态筛选。扩展属性仅展示。分页 total 与实际文件数一致。
- [x] Integration Test　当前页与全部匹配项的批量操作范围可区分。验证批量下载、关联、移动、标签及删除恢复。

## Comments

实施基线 `c5539dcfa6f4f139d89b248eb89f29548bea7b68`，含工单 14。见[实施记录](../../../docs/file/explorer/changes/0005-search.md)和[管理契约](../../../docs/file/organization/openapi.yaml)。

后端先复现扫码未过滤（预期 3 个文件却返回 4 个）、子树检索只返回父目录中的另一份文件、带筛选条件的 Restore 被受理。逐项补齐 FileSelection、任务入口保护和 HTTP 测试。在 `aspnet-core/` 执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
I=modules/file/test/Nexus.File.IntegrationTests
dotnet restore Nexus.slnx -v:q -m:1
dotnet test "$I" --no-restore -m:1 -v:q --filter FullyQualifiedName~SearchTests --logger 'console;verbosity=normal'
dotnet test "$I" --no-restore -m:1 -v:q --filter FullyQualifiedName~Combined_filters --logger 'console;verbosity=normal'
dotnet test "$I" --no-restore -m:1 -v:q --filter FullyQualifiedName~Search_batch --logger 'console;verbosity=normal'
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 -v:q
dotnet vstest modules/file/test/Nexus.File.*.Tests/bin/Debug/net10.0/Nexus.File.*Tests.dll
dotnet test "$I" --no-build -m:1 --filter 'FullyQualifiedName~SearchTests|FullyQualifiedName~MergeBatchTests|FullyQualifiedName~ExplorerTests|FullyQualifiedName~RecycleTests' --logger 'console;verbosity=normal'
dotnet test "$I" --no-build -m:1 --filter 'FullyQualifiedName~pinned_downloads|FullyQualifiedName~Range_resume' --logger 'console;verbosity=normal'
```

构建零错误零警告，架构 158 项、File 单元 16 项、检索和关联的批量及回收站集成 20 项和下载回归 2 项通过。没有变更实体、迁移和快照。

前端在 `apps/file-admin/` 执行。机器默认 Node 20 导致 postinstall 出错，按应用约定切换到 Node 24 后安装成功。Chrome 分别复现缺少扫码、筛选和批量入口，未触发下载，子树结果仍能剪切和移除。测试从监听请求改为检查 Chrome 的 download 事件和 URL，避免同源下载绕过请求拦截后误判。首轮完整测试 26/27 通过，回收站弹窗第二次选择全部匹配后仍提交当前页。已阻止初始化完成前的输入。测试数据与同源接口使用浏览器夹具，未连接外部工厂设备。

```sh
export PATH="$HOME/.nvm/versions/node/v24.19.0/bin:$PATH"
corepack pnpm install --frozen-lockfile
node --test --test-name-pattern='扫码|筛选|批量' tests/explorer.test.mjs
node --test --test-name-pattern='批量操作' tests/explorer.test.mjs
node --test --test-name-pattern='批量下载' tests/explorer.test.mjs
node --test --test-name-pattern='批量恢复' tests/explorer.test.mjs
node --test --test-name-pattern='扫码' tests/explorer.test.mjs
corepack pnpm test
corepack pnpm typecheck
corepack pnpm build
```

在工作树根执行。沿用工单 14 的临时 Microsoft.OpenApi 验证方式，28 条路径解析为零错误零警告。未引入其他前端应用实现。

```sh
checker=aspnet-core/modules/file/test/Nexus.File.IntegrationTests/obj/contract15
dotnet run --project "$checker/validate.csproj" --no-build -- docs/file/organization/openapi.yaml
! rg -n 'iam-admin|apps/sso|https?://' apps/file-admin/{src/views/{explorer,recycle-bin},src/api/file}
git diff --exit-code HEAD -- apps/file-admin/{vendor,src/{bootstrap.ts,main.ts,utils/sso.ts,api/core,store}} aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations
sed 's/name.endswith/name.lower().endswith/' /private/tmp/nexus07links.py | python3
git diff --check
git diff --cached --check
git merge-base --is-ancestor file-management-integration HEAD
```

工单基线下修正弹窗输入时序后，类型检查、生产构建和完整 Chrome 27 项通过。跨页下载观察到 21 个不同文件的固定版本下载事件，另验证只下载当前选中的一个版本。传输字节与断点续传由真实 File HTTP 专项验证。6 份文档、75 个相对链接检查通过。

同步工单 16 的集成提交 `e05f3e9` 后，在 File Admin 运行 `node --test --test-isolation=none --test-name-pattern='扫码|批量恢复|文件夹在当前目录' "$PWD"/tests/*.test.mjs`，三项通过。随后同步工单 17 的 `3924b7b`，保留预览窗格、上传、追加和历史版本入口以及预览与过滤器的独立错误码。沿用工单 17 的本机 SkiaSharp 依赖包。合并后在 aspnet-core 运行以下命令，并重跑前述解决方案构建、架构检查与 File 单元测试。

```sh
dotnet restore Nexus.slnx -m:1 -p:RestoreAdditionalProjectSources=/private/tmp/nexus17-nupkg -v:q
dotnet test "$I" --no-build -m:1 --filter 'FullyQualifiedName~SearchTests|FullyQualifiedName~Search_batch|FullyQualifiedName~ExplorerTests|FullyQualifiedName~Disabled_preview|FullyQualifiedName~Timeout_revokes|FullyQualifiedName~Thumbnail_retry|FullyQualifiedName~pinned_downloads|FullyQualifiedName~Batch_delete_and_restore' --logger 'console;verbosity=normal'
```

合并后在 File Admin 重跑 `corepack pnpm test`、`corepack pnpm typecheck` 和 `corepack pnpm build`。在工作树根核对合并时的工单差异。

```sh
git diff --exit-code --cached file-management-integration -- aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations
git diff --cached --check file-management-integration
sed -e 's/name.endswith/name.lower().endswith/' -e "s/'HEAD'/'file-management-integration'/" /private/tmp/nexus07links.py | python3
```

合并后解决方案构建零警告零错误，架构 158 项、File 单元 16 项、跨工单集成 11 项通过。File Admin 类型检查、生产构建、Chrome 全量 36 项通过，无跳过。管理契约 28 条路径解析无错误或警告，EF 迁移及快照与集成分支一致，6 份文档和 92 个相对链接检查通过。批量下载由浏览器逐个下载，需允许站点下载多个文件。未重复部署工单 17 的 kkFileView。本单无剩余阻塞。
