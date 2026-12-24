Status: ready-for-agent
Blocked by: 03

# 04 请求幂等、会话找回与元数据修正

## 交付内容

实现首次创建快照、当前元数据和请求映射。统一普通上传及分片完成时的恢复流程。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 1 · F01 F02 · [联调场景](../../../docs/file/upload/design.md) 3 7 8 11 22 23

## 验收条件

- [x] Integration Test　响应丢失后按 requestId 找回结果。合并结果登记或业务提交失败时，客户端重试完成不再传输已验证的内容。
- [x] Integration Test　修改当前元数据后重放原请求，返回原会话且不覆盖修改值。用同一标识提交不同创建参数时拒绝。
- [x] Unit Test　可控时钟覆盖 24 小时空闲、7 天会话和 30 天成功映射。取消和过期后旧标识可查终态且不能复活会话，新请求换标识。

## Comments

基线 `cf71792`，已包含 03。见[实施记录](../../../docs/file/upload/changes/0012-request-recovery.md)。在 `aspnet-core/` 执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1 -p:NuGetAudit=false -v:q
dotnet test modules/file/test/Nexus.File.Domain.Tests --no-restore -m:1 --filter FullyQualifiedName~UploadSessionTests
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add UploadRequestRecovery --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1 -v:q
dotnet vstest modules/file/test/Nexus.File.IntegrationTests/bin/Debug/net10.0/Nexus.File.IntegrationTests.dll --Tests:Ordinary_form_retry,Simultaneous_ordinary,Completion_retry
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet vstest modules/file/test/Nexus.File.*/bin/Debug/net10.0/Nexus.File.*Tests.dll
```

分项测试曾复现请求标识被拒绝、缺少修正路由、重放普通上传产生新结果、登记失败后完成返回 400 或 500、表单重发误报存储不可用。已逐项修复。隔离 PostgreSQL 的延迟触发器分别中断合并结果登记和业务事务，普通与分片上传均可在重启后凭原标识取回已写入内容并完成，分片场景移除了临时对象。用例另覆盖同标识并发、同长度不同正文冲突、修正后按首次快照重放、取消和过期不可复活及会话清理后找回成功结果。可控 UTC 时间验证 24 小时、7 天、30 天及配置覆盖。

解决方案构建零警告、零错误，架构测试 154 项、File 测试 34 项均通过，无跳过。File 包含 26 项集成测试，覆盖 1 GiB 实传和空库重复迁移。EF 工具 10.0.6 低于运行时 10.0.11，实际迁移和快照检查通过。Python 检查变更文档目录与相对链接，Ruby YAML 核对 10 项操作和 81 处内部引用。执行 `git diff --check` 和 `git diff --cached --check`。无本单阻塞。租约接管和定期清理按计划留给工单 06 与 13。
