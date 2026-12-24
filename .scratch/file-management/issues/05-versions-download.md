Status: ready-for-agent
Blocked by: 04

# 05 追加版本、历史恢复与范围下载

## 交付内容

完成磁盘传输链路和两个下载入口。复用两个上传入口追加版本，保留已有文件属性。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 1 · F01 F02 F03 · [联调场景](../../../docs/file/upload/design.md) 14 16 17 19

## 验收条件

- [x] Integration Test　同时基于 V3 追加只能有一次生成 V4。另一会话修正 baseVersion 后复用原内容。缺少基础版本被拒绝。
- [x] Integration Test　恢复历史版本生成新版本。当前版本 ID 和编号一致，固定版本下载不会串档。检查磁盘范围读取和切换版本续传。
- [x] Static Analysis　对照传输 OpenAPI 检查路由、参数、返回体、流式响应及 ABP 错误结构。

## Comments

基线 `adb78df` 已合入 04。见[实施记录](../../../docs/file/upload/changes/0013-versions-download.md)。在 `aspnet-core/` 执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1 -p:NuGetAudit=false -v:q
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add VersionDescription --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:minimal --filter FullyQualifiedName~Concurrent_appends
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:minimal --filter FullyQualifiedName~File_session_validation
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:minimal --filter FullyQualifiedName~Restore_appends
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:minimal --filter FullyQualifiedName~Range_resume
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet vstest modules/file/test/Nexus.File.*/bin/Debug/net10.0/Nexus.File.*Tests.dll
```

[集成测试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Files/VersionTests.cs) 首次分别复现合法追加返回 400、修正不接受 baseVersion、不同身份可读同一会话、下载与恢复路由缺失、跨文件下载错误返回 500、Range 被忽略及认证依赖异常 503 缺少错误体。修复后分项通过。两个会话同时基于 V3，只有一次生成 V4。失败方保留 Merged，修正到 4 后重放初始创建参数仍定位原会话，完成得到 V5。历史恢复生成 V3，当前下载 ETag 与新版本 ID 一致，固定历史版本分别返回原内容。续传时验证 200、206、416、偏移、长度及正文。

工作树根执行 `dotnet /private/tmp/nexus-file-contract.*/bin/Debug/net10.0/validate.dll docs/file/upload/openapi.yaml`，Microsoft.OpenApi 解析 10 条路径，零错误警告。Ruby YAML 对照控制器路由与 OpenAPI，检查 11 项操作（十项传输及一项恢复）、路径和头参数、204 空响应、二进制 200/206 与 416 头、ABP 错误结构和 88 处内部引用。磁盘提供程序使用 RandomAccess 定位，按区间剩余字节限制每次读取。代码检查确认追加仅更新文件版本指针与编号，版本说明和原始文件名保存在版本记录。未修改描述、扩展属性或标签修订号。

解决方案构建零警告、零错误。架构测试 154 项、File 测试 39 项通过，无跳过。File 含 31 项集成测试（含 1 GiB 实传）、6 项领域测试、1 项应用测试和 1 项 EF 快照测试。EF 工具 10.0.6 低于运行时 10.0.11，空库重复迁移与快照检查通过。用 Python 检查改动的 Markdown 目录结构与相对链接，执行 `git diff --check` 和 `git diff --cached --check`。

基线仅有匿名上传入口，补齐与现有认证中心的会话复核。测试使用受控的认证中心 HTTP 响应，未运行真实网关登录和证书部署。没有本单阻塞。目录校验和 S3 仍按后续工单验证。
