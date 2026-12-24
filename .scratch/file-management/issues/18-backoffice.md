Status: ready-for-agent
Blocked by: 15, 16, 17

# 18 归档、存储和任务管理页面

## 交付内容

接入标签、目录配置、归档异常、存储配置与统计、后台任务和文件操作日志，完成前端回归。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F03 F05 F06 F07 F08

## 验收条件

- [x] Integration Test　浏览器操作覆盖规则启停、冲突清单、归档异常和存储状态，存储编辑不回显原始密钥。
- [x] Integration Test　按类型、时间和状态查询任务，验证进度、异常明细、失败重试、暂停恢复和取消。传输列表与系统任务分开。
- [x] Build Verification　File Admin 构建通过，菜单和路由均可装配。
- [x] Static Analysis　File Admin 类型检查及应用目录边界检查通过。

## Comments

### 基线与覆盖

从 `file-management-integration` 的 `3689bb3` 创建工单分支。先登记[实施记录](../../../docs/file/explorer/changes/0008-backoffice.md)。原有任务、存储、归档规则与异常、标签及冲突契约可复用。原操作历史按文件查询，无法列出全部文件事件，已补充 [GET /api/file/files/operations](../../../docs/file/organization/openapi.yaml)。沿用同一历史表，无新增迁移。

在 `aspnet-core/` 执行，设置 `DOTNET_PROCESSOR_COUNT=2`。新日志用例先观察到未登录访问预期 401、实际 404。新增路由与应用查询后验证跨文件、按文件、按动作和翻页，回收站与历史测试 9 项通过。构建无错误或警告，架构 158、File 分层 1 + 14 + 1 项通过。

```sh
dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --filter FullyQualifiedName~Operation_list
dotnet test modules/file/test/Nexus.File.IntegrationTests -m:1 --no-restore --filter 'FullyQualifiedName~RecycleTests'
dotnet build Nexus.slnx -m:1
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
for i in modules/file/test/*.Tests; do dotnet test "$i" --no-build -m:1 || break; done
```

在 `apps/file-admin/` 使用 Node 24.19 和 Chrome。浏览器先复现管理菜单进入占位页、缺少列表和操作。逐项接入后，新增规则用例发现多选框宽度塌缩，已设置宽度。编辑与子标签弹窗回填完成后再展示输入。截图使用测试数据。测试通过同源 HTTP 拦截检查页面与写请求，不启动真实网关、存储或 kkFileView。

```sh
corepack pnpm install --frozen-lockfile
test -f vendor/vben/internal/vite-config/dist/index.mjs
FILE_ADMIN_SCREENSHOT=/private/tmp/file18.png corepack pnpm test
corepack pnpm typecheck
corepack pnpm build
! rg -n 'iam-admin|apps/sso|https?://|/vendor/' src/views/{operations,rules,tags,tasks,storages,statistics,exceptions} src/components/file src/api/file src/hooks/file-grid.ts src/router/routes/modules/dashboard.ts
! rg 'pending|coming-soon' src/router/routes/modules/dashboard.ts
git diff --exit-code HEAD -- vendor src/{bootstrap.ts,main.ts,utils/sso.ts,api/core,store}
node --test --test-name-pattern='高级筛选提交' tests/explorer.test.mjs
corepack pnpm test
```

类型检查和生产构建通过。Node 核对 87 个相对导入均在应用目录内，7 条管理路由各自映射到实际页面。YAML 解析检查 189 个内部引用可解析、40 个操作 ID 唯一。高级筛选测试首次回归和单跑均等待含标签请求超时。改为确认应用筛选按钮可用后再输入，所有原断言保持，单跑已通过。

生产构建额外使用 `node --input-type=module` 调用 Playwright 和本机 Chrome，拦截测试源请求为 dist 文件、测试用户与空列表，逐项点击侧栏并检查地址和可见标题。两次从标签管理跳转到目录配置时，地址已变但下一页标题未显示。给标签页增加单一根节点后重跑 `corepack pnpm build`，七个页面连续导航成功，无页面异常。补充从子标签跳转到目录配置的断言，执行 `node --test --test-name-pattern='标签合并保留' tests/management.test.mjs` 通过。

首次整套测试通过 41/42，唯一失败为上述高级筛选。修正测试初始化时机后，整套回归通过 42/42，无跳过。新增的子标签导航断言在整套回归启动后加入，按上文单独复测，并重跑类型检查通过。检查受影响文档与工单的 106 个本地链接及锚点、功能目录、`git diff --cached --check` 和 `git merge-base --is-ancestor file-management-integration HEAD`，均通过。无未解决的工单阻塞。
