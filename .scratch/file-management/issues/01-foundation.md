Status: ready-for-agent
Blocked by: None

# 01 建立 File 模块、宿主和独立迁移

## 交付内容

按架构建立七个模块项目、API 与 Worker 宿主和测试项目。让 DbMigrator 分别调度 File 与 IAM。

[实施规格](../spec.md) · [对应设计](../../../docs/file/architecture.md) · 阶段 1 · F01 F03

## 验收条件

- [x] Build Verification　解决方案构建通过，两个宿主可以独立装配和启动，业务宿主启动时不执行迁移。
- [x] Static Analysis　仅允许新增 Storage 对本模块 Domain 的必要引用，其他模块不能引用 File 实现。架构测试覆盖允许与拒绝样例。
- [x] Integration Test　隔离 PostgreSQL 空库可独立迁移 nexus_file，重复执行不重复建表，现有 IAM 迁移回归通过。

## Comments

基线 `31a8e04`，已合入 `564ad84`。新增工程、独立迁移和部署入口见[实施记录](../../../docs/file/upload/changes/0008-foundation.md)。以下命令在 `aspnet-core/` 执行。

```sh
unset Audit__RetentionDays
dotnet restore Nexus.slnx -p:NuGetAudit=false -m:2
dotnet build Nexus.slnx --no-restore -m:2
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet vstest modules/file/test/Nexus.File.*/bin/Debug/net10.0/Nexus.File.*Tests.dll
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~BootstrapTests|FullyQualifiedName~Admin_must_replace|FullyQualifiedName~IntegrationTests.Architecture'
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~NacosStartupTests|FullyQualifiedName~Gateway.CorrelationTests|FullyQualifiedName~Gateway.DataProtectionTests'
```

构建 62 项目，零警告、零错误。架构检查 154 项、File 5 项、IAM 迁移及架构回归 7 项、配置和网关回归 41 项通过，均无跳过。初始迁移只登记 EF 历史，工单 02 建业务表。独立工具 dotnet-ef 10.0.6 低于 EF 运行时 10.0.11，快照一致性及真实迁移均已验证。因命名冲突仅对受影响的测试调用补全 System.IO.File。
