Status: ready-for-agent
Blocked by: 05

# 06 持久化任务、分组调度与租约恢复

## 交付内容

接入独立 Worker、Nacos 启动快照、持久化任务表与异步上传完成。支持按部署选择运行的任务组。

[实施规格](../spec.md) · [对应设计](../../../docs/file/architecture.md) · 阶段 2 · F01 F07 · [联调场景](../../../docs/file/upload/design.md) 9 13 18

## 验收条件

- [x] Unit Test　验证默认重试间隔为 10 秒、30 秒、2 分钟、10 分钟、30 分钟。业务冲突不反复重试，提交失败等待客户端重试。
- [x] Integration Test　两个实例同时领取，只有有效租约持有者可提交。宕机后接管，旧执行者不能覆盖结果。并发完成请求只启动一次合并。
- [x] Integration Test　按实例验证七组并发及配置隔离。历史重算占满其分组时，单文件归档仍可领取。重启后能继续未完成的持久化任务。

## Comments

基线 `3479568` 已合入 05。见[实施记录](../../../docs/file/upload/changes/0014-worker.md)。在 `aspnet-core/` 执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1 -p:NuGetAudit=false -v:q
dotnet test modules/file/test/Nexus.File.Domain.Tests --no-restore -m:1 -v:q --filter FullyQualifiedName~RetryTests
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add FileTaskLeases --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:minimal --filter FullyQualifiedName~Only_live_lease
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --filter FullyQualifiedName~Seven_groups
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --filter FullyQualifiedName~Transient_failure --logger 'console;verbosity=normal'
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --filter FullyQualifiedName~Concurrent_completion --logger 'console;verbosity=normal'
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --filter FullyQualifiedName~Async_failure --logger 'console;verbosity=normal'
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q --filter FullyQualifiedName~Async_publication -p:BuildProjectReferences=false --logger 'console;verbosity=normal'
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet vstest modules/file/test/Nexus.File.*/bin/Debug/net10.0/Nexus.File.*Tests.dll
```

先后复现缺少重试策略、租约队列和处理器入口，业务冲突停留在 Running，异步完成仍同步返回 200，故障原因未反馈给上传方。[调度测试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Tasks/WorkerTests.cs) 和[上传测试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Uploads/ResumableTests.cs) 分项修复通过。架构检查首次发现接口属性访问器不符合约定，改用 GetGroup()。

首次完整回归通过架构 154 项和 File 46 项（领域 7、应用 1、EF 快照 1、集成 37），无跳过。另补 [登录身份测试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Files/VersionTests.cs)，通过异步发布后归档任务的 CreatorId 和不同登录账号的会话查询验证身份隔离。随后将单一超时异常换成 HttpRequestException 内嵌 SocketException，复现误判为永久失败。修正异常分类后重新构建并执行架构检查和以下受影响的集成测试。

```sh
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~WorkerTests|FullyQualifiedName~Async_failure|FullyQualifiedName~Concurrent_completion|FullyQualifiedName~Async_publication'
```

在工作树根执行 `dotnet /private/tmp/nexus-file-contract.*/bin/Debug/net10.0/validate.dll docs/file/upload/openapi.yaml`，微软 OpenAPI 解析器识别 10 条路径，零错误、零警告。Python 检查改动 Markdown 的目录、相对链接与锚点。执行 `git diff --check`、`git diff --cached --check` 和 `git merge-base --is-ancestor file-management-integration HEAD`。

末次构建零警告、零错误，架构 154 项和受影响集成 7 项均通过，无跳过。文件变更包含 10 份 Markdown，检查了 114 处相对链接及锚点。EF 工具 10.0.6 提示低于运行时 10.0.11，重复迁移与快照检查通过。启动快照使用回环 Nacos 协议端点验证。当前仅装配 UploadMerge 业务处理器，其余处理器按对应工单实施，调度测试通过受控处理器占满各组。无本单剩余阻塞。
