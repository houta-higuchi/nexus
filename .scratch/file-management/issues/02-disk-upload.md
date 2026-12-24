Status: ready-for-agent
Blocked by: 01

# 02 磁盘普通上传与初始文件版本

## 交付内容

建立存储实例、文件、版本、Blob 和单分片会话。先实现普通上传及归档工作登记，阶段二接入执行器。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 1 · F01 F02 F03 · [联调场景](../../../docs/file/upload/design.md) 1

## 验收条件

- [x] Integration Test　上传联调客户端无凭证提交文件后可得到文件 ID 和 V1，归档任务与文件同事务登记。联调开关不改变其他入口。
- [x] Integration Test　两次独立同名上传保留两个文件。请求失败时不存在半提交的文件或版本。
- [x] Static Analysis　存储写入使用有界缓冲区，HTTP 类型留在控制器，物理写入不占用数据库长事务。

## Comments

基线 `c370caa`，参见[实施记录](../../../docs/file/upload/changes/0010-disk-upload.md)。在 `aspnet-core/` 执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays
dotnet restore Nexus.slnx -m:1 -p:NuGetAudit=false
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1 -v:q
/private/tmp/nexus-file-ef/dotnet-ef migrations add DiskUpload --context FileDbContext --project modules/file/src/Nexus.File.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator --no-build
dotnet build Nexus.slnx --no-restore -m:1 -v:q
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet vstest modules/file/test/Nexus.File.*/bin/Debug/net10.0/Nexus.File.*Tests.dll
```

解决方案构建零警告、零错误。架构 154 项和 File 13 项通过，均无跳过。新增 8 项 HTTP 集成用例覆盖默认关闭和生产禁用、其他入口保持匿名身份与健康检查行为、磁盘与 V1、同名并发、归档登记故障回滚、不可写存储、元数据和表单。真实 PostgreSQL 延迟触发器验证提交阶段回滚，失败时未留下已发布文件或版本。

源码静态检查核对存储缓冲固定为 64 KiB、HTTP 类型限制在 HTTP 适配层、控制器和服务禁用隐式工作单元、磁盘写入位于两次短事务之间。使用 Python 检查本地文档链接及目录，Ruby YAML 校验 10 项传输操作和 81 处引用，执行 `git diff --check`。同名同内容并发触发唯一冲突，因此在本单处理 Blob 复用与本次多余对象清理。正式网关、Worker 领取、大文件与其他后续能力未在本工单验收，无本单阻塞。
