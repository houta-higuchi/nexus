Status: ready-for-agent
Blocked by: 14

# 17 kkFileView 预览与图片缩略图

## 交付内容

通过受控入口接入可选 kkFileView。按版本区分缓存，异步生成图片缩略图，其他格式使用类型图标。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F06

## 验收条件

- [x] Integration Test　在隔离部署使用代表性样本验证双击大窗、全屏、右侧预览及历史版本。相同文件名和不同版本不串档，记录实际通过的格式。
- [x] Integration Test　禁用、超时和不支持格式均显示原因，不影响浏览、上传和下载。缩略图失败后可重新生成，同一内容可复用缩略图。
- [x] Static Analysis　不向浏览器下发存储密钥或物理路径。预览文件来源受到限定。

## Comments

2026-12-25 从 c5539dc 开始，已同步 e05f3e9（含 5ba24db）。[实施记录](../../../docs/file/explorer/changes/0007-preview.md)包含样本大小、正文比对、部署差异、回源限制和验收边界。

- 在 aspnet-core 目录设置 `DOTNET_PROCESSOR_COUNT=2` 并取消 Audit__RetentionDays。使用本地缓存补充 SkiaSharp 3.119.4，执行 `dotnet restore Nexus.slnx -m:1 -p:RestoreAdditionalProjectSources=/private/tmp/nexus17-nupkg`、`dotnet build Nexus.slnx --no-restore -m:1`，零错误零警告。执行 `dotnet test test/Nexus.Architecture.Tests --no-build -m:1` 通过 158 项。对 modules/file/test 下 Domain、Application、EntityFrameworkCore 的 Tests 工程分别执行 `dotnet test <工程> --no-build -m:1`，14、1、1 项通过。EF 工具 10.0.6 提示低于运行时 10.0.11，已核对迁移只创建 BlobThumbnails 表，隔离空库迁移及模型快照一致性通过。
- 按[测试说明](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#版本预览与图片缩略图)配置 NEXUS_FILE_KK、NEXUS_FILE_PORT 和 NEXUS_FILE_SAMPLES。使用测试筛选 PreviewTests、ExplorerTests、VersionTests 执行 `dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~PreviewTests|FullyQualifiedName~ExplorerTests|FullyQualifiedName~VersionTests' --logger trx`。组合回归 12/13，一项在 PostgreSQL 初始化时 SSLRequest 收到非预期响应 H，未进入预览逻辑。加上 NEXUS_FILE_BROWSER 并用筛选 `FullyQualifiedName~Isolated_renderer` 在新测试库中独立复跑通过，涵盖真实服务和 Chrome。其他三项预览测试独立及组合均通过。
- 在 apps/file-admin 使用 Node 24.19.0，执行 `CI=true corepack pnpm install --frozen-lockfile`、`corepack pnpm typecheck`、`corepack pnpm build` 和 `corepack pnpm test`。同步工单 16 前浏览器 23 项通过，包含 504 没有错误正文时按状态码提示、关闭和不支持提示、保留浏览与固定版本下载链接。首次误用系统 Node 20 的安装未完成，已切换到 Node 24 重装。
- Microsoft.OpenApi 解析[预览契约](../../../docs/file/explorer/openapi.yaml)两条路径，0 错误 0 警告。核对控制器返回值、前端预览模块、契约与构建产物不包含存储配置、密钥、对象路径或内部回源地址。回源不接受用户 URL，不跟随重定向，临时票据按文件和版本定位，超时后重放返回 404。隔离服务中使用 localhost 替代受信主机返回 403。
- 同步工单 16 后复跑 `corepack pnpm typecheck`、`corepack pnpm build` 及带 NEXUS_FILE_BROWSER 的 Isolated_renderer 集成测试，全部通过。实际访问右侧 PNG、双击 PDF 和 DOCX 大窗、全屏及历史 DOCX。异常用例另验证预览失败后仍可进入上传页。变更文件相对链接、目录、`git diff --check` 通过。
