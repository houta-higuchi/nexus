# 0005 一级标签识别定义

## 变更背景

[工单 #312](https://github.com/houta-higuchi/nexus/issues/312) 要求维护产品条码等一级标签的[识别定义](../recognition-schemes.md)，改名后可重开，存量标签默认关闭。按 Q2、Q7、Q64、Q65 登记功能变更。用户已确认沿用 File 六层和 PostgreSQL，以一级标签 ID 唯一定位、按修订保护并发，限隔离迁移验证。

## 变更内容与范围

在 File 内增加定义校验、本地管理服务、EF 映射和迁移，更新定义及授权边界说明。使用已确认的测试边界。公开领域行为覆盖单值和多值、示例、格式、新子值约束。应用服务与隔离 PostgreSQL 迁移覆盖默认关闭、保存重开、改名、过期修订、拒绝和受限字段保护。核查外部未开放，运行架构检查及构建。

## 不涉及范围

不发布方案，不扫描文件，不生成标签或子值，不改上传，不修改既有 ADR 或发布授权、HTTP 契约、管理页面，不执行共享环境迁移。

## 影响分析

File 管理员读取与整份保存均需独立授权，核验主体、目标标签、用途、字段及生效限制。未评审的路径拒绝，旧标签管理及文件读取许可不扩权。保留既有 HTTP 标签维护接口和返回结构。识别定义未发布 HTTP 入口。只在隔离测试装配中模拟受控许可。沿用 File 数据库和标签事务，不增加跨模块依赖。

## 最终实施结果

已在隔离环境中实现定义维护，复用标签行锁和 File 本地事务。标签改名不变更定义，已有定义按现有「标签仍在使用」规则保护，删除受阻。新增本地契约 GetAsync、SaveAsync。默认授权提供者拒绝，契约与实现均禁远程。没有新的 HTTP 方法、网关映射、页面、任务、权限清单或运行配置。既有入口不返回识别定义。真实许可与管理员端到端操作待独立评审。

授权提供者按当前会话主体和标签返回本次的完整字段读写许可。读写不可跨业务范围，保存还核对已存定义范围。受限定义不进入自动审计。结构化日志记录保存受理和拒绝的主体、标签、操作，保存受理另记目标修订。受理日志不能单独证明事务提交成功。

| 验收 | 证据与限制 |
| --- | --- |
| FR04.1 | [本地管理与持久化](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/TagProfileTests.cs) 首个用例先于实现撰写。主机过载时静态确认缺少公开契约，未运行该用例的首次红灯。在 PostgreSQL 16 宿主保存、改名、重开、停用、删除保护和[存量升级](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/TagProfileMigrationTests.cs)均通过 |
| FR04.2 | [领域测试](../../../../aspnet-core/modules/file/test/Nexus.File.Domain.Tests/Recognition/TagRecognitionProfileTests.cs) 已观察初始类型缺失、9 项非法定义未拒绝、修订方法缺失，分轮实现后 12 项通过。加入持久化字段后领域全集 32 项通过 |
| FR04.3 | [本地服务](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/TagProfileTests.cs)及[默认关闭](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/ClosedTagProfileTests.cs)均通过。验证无许可、撤权、授权超时、缺字段、变更前后越界均拒绝且原值不变。检查拒绝日志无原文。首次保存与已有定义更新中各两个同修订请求，仅一份提交，另一份收到修订冲突。核对 MVC 控制器未发布定义服务 |
| FR04.4 | DbMigrator 已构建，0 个警告和错误。Application.Tests 8 项、EntityFrameworkCore.Tests 模型一致性 1 项通过。File.IntegrationTests 及其依赖的 API、Worker、迁移宿主构建通过，0 个警告和错误。识别专项 6 项及[既有标签回归](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Tags/TagTests.cs) 5 项通过。合计 52 项，0 失败、0 跳过 |

[迁移](../../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations/20261227105011_TagRecognitionProfiles.cs)只新增 TagRecognitionProfiles 表。TagId 主键引用 Tags 并禁止级联删除。Revision 为正数，EF 使用并发标记。Definition 整体写入 JSONB。生成时 dotnet-ef 10.0.6 提示与运行时 10.0.11 有补丁版差异，已核对生成内容与快照范围。无存量回填或共享库操作。回退应停写、备份并保留定义。向下迁移会删除该表。

## 验证经过

首轮真实宿主测试使用仓库原有 Testcontainers 和 PostgreSQL 16。高负载下初次保存合法正例在正则异常分支被拒，同一输入在下一用例通过。保留 256 字符模式上限、非回溯引擎和每例长度限制，将单次匹配超时从 100 毫秒调至 2 秒。另一用例确认授权提供者超时会直接传出 TimeoutException。现将授权超时和网络异常转为带拒绝日志的授权失败，保留调用方主动取消。

检查本次改动未新增项目引用、跨模块内部依赖、控制器或网关映射。分支验证限上述 File 工程。全解架构检查和既有网关回归由集成分支统一执行，本记录不将它们计入通过数。

在 `aspnet-core/` 下使用 Docker 和 .NET 10 复验。仅使用隔离容器和测试身份。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
file=modules/file/test/Nexus.File.IntegrationTests
dotnet build "$file" -m:1
dotnet test "$file" --no-build -m:1 --filter 'FullyQualifiedName~Recognition.'
dotnet test "$file" --no-build -m:1 --filter 'FullyQualifiedName~.Tags.TagTests'
dotnet test modules/file/test/Nexus.File.Domain.Tests -m:1
dotnet test modules/file/test/Nexus.File.Application.Tests -m:1
dotnet test modules/file/test/Nexus.File.EntityFrameworkCore.Tests -m:1
```
