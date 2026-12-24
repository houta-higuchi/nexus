Status: ready-for-agent
Blocked by: 14

# 16 文件夹上传与传输列表

## 交付内容

接入单文件、文件夹和批量上传，展示传输列表及可恢复的提交失败。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F01 F02 F06 · [联调场景](../../../docs/file/upload/design.md) 8 14 15 19 23

## 验收条件

- [x] Integration Test　保留多层相对路径和统一标签，按文件使用独立请求标识。只重试失败文件，已完成文件不重复创建。
- [x] Integration Test　暂停、继续、取消、重新选择原文件、浏览器重启和元数据修正均能按会话状态处理。上传结束后能定位文件。
- [x] Integration Test　区分已提交与正在异步合并。版本冲突由用户确认基础版本，重试不传重复正文。

## Comments

实施基线 `c5539dcfa6f4f139d89b248eb89f29548bea7b68` 已含工单 14。见[实施记录](../../../docs/file/explorer/changes/0006-transfers.md)。按 [File Admin 说明](../../../apps/file-admin/README.MD) 在 `apps/file-admin/` 执行。

```sh
corepack pnpm install --frozen-lockfile
test -f vendor/vben/internal/vite-config/dist/index.mjs
node --test tests/transfers.test.mjs
corepack pnpm typecheck
corepack pnpm test
node --test --test-isolation=none --test-name-pattern='普通上传响应|追加版本等' "$PWD/tests/transfers.test.mjs"
corepack pnpm build
```

依赖安装期间启动测试缺 Vben stub，安装结束后重跑。首个用例依次捕获上传按钮缺失和标签回填时序问题。开发期间使用临时 Vite 与 Playwright Chrome 进程逐个加载同一测试文件，分别确认暂停、刷新恢复、追加版本、普通上传、进度和合并中取消缺失，再逐项验证。普通追加版本补测中将 V2 定位限定为精确匹配，避免选中文件名。最后用标准命令回归，另复跑修正后的目录失效和分片版本冲突用例。关闭测试隔离后，Sass 导入器拒绝相对测试文件名，改用上方绝对路径通过。

在工作树根目录执行以下检查。

```sh
! rg -n 'iam-admin|apps/sso|https?://' apps/file-admin/{src/views/transfers,src/api/file,src/router/routes/modules/dashboard.ts}
git diff --exit-code HEAD -- apps/file-admin/{vendor,src/{bootstrap.ts,main.ts,utils/sso.ts,api/core,store}}
sed 's/name.endswith/name.lower().endswith/' /private/tmp/nexus07links.py | python3
git diff --check
git diff --cached --check
git merge-base --is-ancestor file-management-integration HEAD
```

Chrome 30 项通过，无跳过。目录失效及分片版本冲突专项 2 项复跑通过。另在本应用目录用临时 Node 脚本启动 Vite 静态预览（configFile 为 false）和 Playwright Chrome，向生产构建一次提交 3 个测试文件。拦截同源 BFF 和 File API 后，确认上传完成、合并中和提交失败可同时显示，9 次写入均带防伪头。未改上传或管理 API，沿用现有契约。浏览器检查不替代工单 19、20 的存储与容量验证。

File Admin 生产构建及最终类型检查通过。应用边界无新增跨应用依赖，5 份 Markdown 共 75 个本地链接及目录检查通过。无剩余阻塞。
