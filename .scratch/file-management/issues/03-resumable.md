Status: ready-for-agent
Blocked by: 02

# 03 分片续传、完整性与上传大小边界

## 交付内容

实现持久化上传会话、分片进度、合并和校验。提供查询与取消入口。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 1 · F01 · [联调场景](../../../docs/file/upload/design.md) 2 4 12 21

## 验收条件

- [x] Unit Test　仅用长度和分片计算验证默认分片 8,388,608 字节，10 GiB（10,737,418,240 字节）恰好 1,280 片。编号从 1 开始，校验末片、序号 0、越界及两种入口超限一字节，无需生成或传输 10 GiB 文件。
- [x] Integration Test　实传 1 GiB（1,073,741,824 字节，默认 128 片），验证合并结果完整。乱序并行上传，服务重启后只补缺片。相同分片幂等，不同内容返回冲突，查询和重放不续期。
- [x] Integration Test　缺片或完整摘要不符时不发布文件。取消后禁止继续提交，临时数据可由清理任务识别。

## Comments

基线 `52eed0b`，详见[实施记录](../../../docs/file/upload/changes/0011-resumable.md)。在 `aspnet-core/` 执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1 -p:NuGetAudit=false -v:q
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add ResumableUpload --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet vstest modules/file/test/Nexus.File.*/bin/Debug/net10.0/Nexus.File.*Tests.dll
```

逐项运行 `dotnet test modules/file/test/Nexus.File.Domain.Tests --no-restore -m:1 --filter FullyQualifiedName~UploadSessionTests` 和构建后带 `--Tests` 的 `dotnet vstest`。曾复现超限未拒绝、宿主中断、并发重放 500、错误摘要通过、取消路由缺失及默认磁盘不可写仍可创建会话，修正后复测通过。EF 工具 10.0.6 低于运行时 10.0.11，空库迁移和模型快照均已实际验证。

普通上传另测 129 MiB。1 GiB 用真实 Kestrel、隔离 PostgreSQL 与临时磁盘，四路并发乱序写入 128、2、4、3，重启 API 后只补其余 124 片，合并大小及 SHA-256 一致。10 GiB 仅测长度与分片编号，未生成或传输 10 GiB。已验证取消后拒绝写入和提交，保留可识别的分片供清理。清理执行、过期策略、故障后找回和租约在后续工单接入。

解决方案构建零警告、零错误。架构 154 项、File 20 项全部通过，无跳过。以 Python 检查变更文档相对链接与目录，Ruby YAML 检查传输 OpenAPI 10 项操作、81 处引用及大小字段。执行 `git diff --check` 与 `git diff --cached --check`。无本工单阻塞。
