# 0006 文件名识别方案草稿与合成样本预览

## 变更背景

[工单 #313](https://github.com/houta-higuchi/nexus/issues/313) 承接[标签识别定义](0005-tag-profiles.md)，覆盖 Q8、Q9、Q10、Q14、Q68 的手工文件名规则部分。Q64 已确认沿用 File PostgreSQL 隔离库，以稳定方案 ID 和修订管理可编辑草稿。

## 变更内容与范围

File 功能变更。在现有六层内增加草稿、文件名提取和组合条件，支持简单、高级共用配置和预览原因，增加本地应用契约、隔离持久化及验证。按已确认的测试边界，公开领域行为检查组合和预算，应用服务与隔离 PostgreSQL 检查保存重开、权限、停用和零正式写入。核查本地契约未暴露，构建受影响工程。

## 不涉及范围

不读取真实文件或内容，不生成 AI 草稿，不发布、不试运行、不正式绑定，不触发归档或任务。不开放页面、HTTP、网关、权限清单或执行器，不修改既有 ADR 和共享数据库。

## 影响分析

复用 File 受信会话及标签定义，不增加跨模块依赖。草稿读取、保存和预览须独立核对方案、主体、字段、目标及其范围，预览仅接受获准的合成样本。未配置许可时拒绝，隔离宿主模拟授权。目标标签与定义变化后重新校验。

## 最终实施结果

已在本地服务和隔离 PostgreSQL 16 验证按稳定方案 ID 保存重开、简单编辑保留高级约束、按修订预览合成样本、复核许可和目标、拒绝过期写入。只按整份草稿读写。简单模式省略高级条件，高级模式显式提交三组。按本地演练约定限制最多 16 条规则和合计 16 条条件，每个模式最长 256 个 UTF-16 代码单元，文件名最长 1024 个代码单元，匹配超时 2 秒。详见[示例与原因说明](../recognition-schemes.md)。

### 隔离验证经过

- FR05.2 先运行[组合条件测试](../../../../aspnet-core/modules/file/test/Nexus.File.Domain.Tests/Recognition/FilenameConditionsTests.cs)，从缺少类型到七个样本通过。追加正则限额用例后，原实现未拒绝超长模式。增加非回溯校验、长度、数量和匹配超时后八项通过。
- FR05.1 [本地服务测试](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/SchemeDraftTests.cs)首次构建缺少契约。保存、重开和简单编辑保留高级条件用例随后在隔离宿主通过。
- [迁移](../../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations/20261227145142_SchemeDrafts.cs)只新增 SchemeDrafts，SchemeId 为主键，ScopeId 可空，Revision 为正数并参与并发检查。配置整体写入 JSONB。初次使用系统默认 dotnet-ef 8.0.8，改用本机缓存 10.0.6 重新生成，提示与运行时 10.0.11 有补丁版本差异。迁移 Up 和 Down 内容完全相同，快照比基线仅增加草稿实体。回退时停写并备份，向下迁移删除草稿表。

### 本地入口与许可

[本地契约](../../../../aspnet-core/modules/file/src/Nexus.File.Application.Contracts/Recognition/ISchemeDraftAppService.cs)面向受信 File 会话。每次按当前会话主体和方案请求[独立许可](../../../../aspnet-core/modules/file/src/Nexus.File.Application/Recognition/Authorization/ISchemeDraftAuthorization.cs)。当前仅隔离宿主模拟。真实角色复核待接入。测试装配的目标列表仅代表该范围内的定义使用许可，不授予标签管理、发布或正式绑定。新增操作无 HTTP 方法、网关映射、控制器、后台任务、菜单、清单或配置变化。正式接入仍需[独立评审](../authorization.md)。

| 调用 | 用途和检查 |
| --- | --- |
| GetAsync | 读取整份草稿，核对范围、当前目标与全部可见字段。停用后仍可重开修订 |
| SaveAsync | 要求完整读写许可，核对已有及提交的目标和修订。每个目标须是同一范围内启用定义的启用分类 |
| PreviewAsync | 核对整份可见字段及派生值、当前修订、当前目标与定义。逐字比对本次许可内的合成文件名。没有匹配许可时禁止预览 |

默认实现不给任何许可。仅在隔离宿主注入合成主体与样本。没有文件内容、Blob、标签写入、子值生成或目录维护服务依赖。停用、授权不明和超时均不返回部分预览。禁用自动请求审计，结构化日志记录保存受理、预览原因或授权拒绝，包含操作、主体和方案 ID，不记录样本、名称或提取值。受理日志不证明提交成功。

### FR05.3 预览与停用回归

[默认宿主检查](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/ClosedSchemeDraftTests.cs)已确认仅有 File 会话无法直调读取、保存或预览，MVC 未发布控制器。

- 缺少预览契约时，使用同一测试工程已有程序集编译新增用例，报告缺少 SchemePreviewDto。接入后，双字段样本按目标顺序得到 WO001、SN002，偏移为 0、6。空白模板返回排除原因，缺失、格式不符和过期修订分别处理。通过现有 API 检查标签数量不变及文件、子值、目录为空。
- 撤权测试首先发现停用目标能阻止预览，但仍可保存引用它的草稿。保存和预览共用当前标签与定义核验后，授权样本、未授权样本、撤权、只读许可、范围变更、授权超时、定义停用和分类停用均按预期处理。日志有拒绝记录且不含合成样本、提取值和草稿名称。

### 并发回归与集成

同一方案的首次并发保存曾在数据库提交时发生唯一冲突，应用层无法统一返回修订冲突。改用 PostgreSQL 事务级咨询锁，先按稳定方案 ID 串行保存与预览，再按目标 ID 顺序获取标签锁。首次并发创建和后续同修订编辑各只接受一次，另一个请求得到 SchemeDraftConflict，读取结果与成功方一致。

同步 [#354 归档预演](0008-archive-simulation.md) 和 [#310 存量来源](0003-legacy-sources.md) 后，分支基线为 f6943ff4。存量来源使用独立 SQL 迁移，草稿迁移排在其后，不改动来源表。

审查复现了重复提交同一目标时在加载定义阶段抛出 ArgumentException 的问题。已由独立保存契约验证目标唯一性，并在读取目标前构造不可变领域配置。重复输入被 ABP 拒绝，仍能读回原修订。

### FR05.4 构建与回归

- Build Verification · File.IntegrationTests、DbMigrator 和涉及的 File 模块、API、Worker 工程构建通过，零警告、零错误。
- Unit Test · Domain 44 项、Application 8 项通过。
- Static Analysis · EntityFrameworkCore 设计时模型和快照一致性检查 1 项通过。核对 9 份 Markdown 文档、目录结构、153 个相对链接和 Git 空白检查。未新增项目引用、跨模块依赖或控制器。
- Integration Test · 隔离 PostgreSQL 16 及 File 宿主 14 项通过，含草稿 6 项、标签定义 7 项和空库迁移 1 项。四个工程共 67 项通过，零失败、零跳过。

在 `aspnet-core/` 下运行，Docker 仅用于隔离 PostgreSQL 16。草稿迁移使用本机 dotnet-ef 10.0.6 离线生成。已还原各工程依赖后执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
file=modules/file/test/Nexus.File.IntegrationTests
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1
dotnet build "$file" --no-restore -m:1
for suite in Domain Application EntityFrameworkCore; do
    dotnet test "modules/file/test/Nexus.File.$suite.Tests" --no-restore -m:1
done
dotnet test "$file" --no-build -m:1 \
    --filter 'FullyQualifiedName~SchemeDraft|FullyQualifiedName~TagProfile|FullyQualifiedName~Bootstrap.MigrationTests'
```

仅在本地测试授权下演练，未完成真实管理员、网关直调、受控浏览器和生产权限联调。不发布清单，不启用草案路由。未重复运行全解或既有网关回归，GitHub 证据回填另计。
