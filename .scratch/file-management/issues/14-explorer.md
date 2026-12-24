Status: ready-for-agent
Blocked by: 13

# 14 资源管理器、目录浏览和文件详情

## 交付内容

接入 File Admin 四组菜单、默认首页、目录列表、详情、文件操作和回收站。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F02 F04 F06

## 验收条件

- [x] Integration Test　浏览器集成验证上次目录恢复、返回、上一级、输入路径、列表及图标视图。全部文件按文件 ID 去重，副本独立显示。
- [x] Integration Test　验证多选、快捷键、右键、拖拽及剪切、复制、关联、移除、删除与回收站恢复。检查版本和操作历史。
- [x] Static Analysis　保持现有应用登录与同源调用，不依赖其他前端应用的内部实现。

## Comments

基线 `ea7368d3b4005791043f66c12ba3e9352bb0fa88` 已含工单 13。见[实施记录](../../../docs/file/explorer/changes/0004-explorer.md)与[管理契约](../../../docs/file/organization/openapi.yaml)。

在 `apps/file-admin/` 执行。首轮 Chrome 分别复现首页没有文件、无路径输入、选择和快捷键、右键操作、删除确认、版本详情及内部链接不可用。修正测试拦截路径，避免匹配 Vite 模块。macOS 使用 ControlOrMeta 多选，限定列表框内的选中项，避免计算排序选项。截图使用测试数据。

```sh
corepack pnpm install --frozen-lockfile
test -f vendor/vben/internal/vite-config/dist/index.mjs
node --test tests/explorer.test.mjs
node --test --test-name-pattern='输入' tests/explorer.test.mjs
node --test --test-name-pattern='Ctrl' tests/explorer.test.mjs
node --test --test-name-pattern='右键' tests/explorer.test.mjs
node --test --test-name-pattern='Delete|详情' tests/explorer.test.mjs
node --test --test-name-pattern='详情' tests/explorer.test.mjs
node --test --test-name-pattern='内部链接' tests/explorer.test.mjs
corepack pnpm typecheck
corepack pnpm build
FILE_SCREENSHOT=/private/tmp/file14.png corepack pnpm test
```

在 `apps/sso/` 和 `apps/iam-admin/` 各运行 `corepack pnpm install --frozen-lockfile` 和 `corepack pnpm build` 生成登录测试所需的静态页面。以下在 `aspnet-core/` 运行。新测试先观察到版本查询 404、创建时间排序返回错误文件、同级名称精确过滤未生效。分别补齐实现再回归。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
I=modules/file/test/Nexus.File.IntegrationTests
dotnet restore Nexus.slnx -v:q
dotnet test "$I" --no-restore -m:1 -v:q --filter FullyQualifiedName~ExplorerTests --logger 'console;verbosity=normal'
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 -v:q
dotnet vstest modules/file/test/Nexus.File.*.Tests/bin/Debug/net10.0/Nexus.File.*Tests.dll
dotnet test "$I" --no-build -m:1 -v:q --logger trx
dotnet test "$I" --no-build -m:1 --filter FullyQualifiedName~Concurrent_uploads_archive --logger 'console;verbosity=normal'
NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~FileSsoTests|FullyQualifiedName~DeliveryTests' --logger 'console;verbosity=normal'
```

在工作树根检查。沿用前序工单的临时 Microsoft.OpenApi 工程，校验路径数为 28。链接检查兼容 README.MD 的大写扩展名。

```sh
checker=aspnet-core/modules/file/test/Nexus.File.IntegrationTests/obj/contract14
dotnet run --project "$checker/validate.csproj" -- docs/file/organization/openapi.yaml
! rg -n 'iam-admin|apps/sso|https?://' apps/file-admin/{src/views/{explorer,recycle-bin},src/api/file,src/router/routes/modules/dashboard.ts}
git diff --exit-code HEAD -- apps/file-admin/{vendor,src/{bootstrap.ts,main.ts,utils/sso.ts,api/core,store}}
sed 's/name.endswith/name.lower().endswith/' /private/tmp/nexus07links.py | python3
git diff --check
git diff --cached --check
git merge-base --is-ancestor file-management-integration HEAD
```

解决方案构建零错误零警告，架构检查 158 项、领域 14 项、应用和 EF 各 1 项通过。默认 File 集成回归 82 项无跳过，81 项首轮通过。Concurrent_uploads_archive_during_backfill_but_cannot_reuse_a_pending_deletion 在 WaitAsync 超时，单独复跑通过，未更改等待时限或归档处理器。3 项新增 ExplorerTests 单独和整套均通过。管理契约 28 条路径解析零错误零警告。未引入其他应用依赖。File Admin 生产构建、类型检查和 22 项 Chrome 测试通过。用 node --input-type=module 临时运行 Vite 静态预览（configFile 为 false）和 Playwright Chrome，对生产构建拦截目录 API 验证根目录新增、非空二次确认和提交异步删除，三次写请求均带防伪头。IAM 登录专项 2 项通过，未改变 IAM 的授权判定。7 份 Markdown 的目录及相对链接检查通过。传输、搜索和批量、预览及后台管理页面留给 15～18。无本单剩余阻塞。
