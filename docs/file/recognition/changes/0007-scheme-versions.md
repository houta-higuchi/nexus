# 0007 方案试运行与版本切换

## 变更背景

[#314](https://github.com/houta-higuchi/nexus/issues/314) 承接 [#313 的隔离草稿与合成文件名预览](0006-scheme-drafts.md)，集成基线 926ec44e。对应 [Q25、Q28、Q70](../requirements.md)。已确认 Q64 存储边界，沿用 File PostgreSQL 隔离库。

## 变更内容与范围

File 功能变更。在既有六层内为稳定方案保存独立试运行候选、指标和不可变版本，按修订保护当前版本选择。复用草稿锁、标签锁及文件名预览，复核定义及其修订、材料、权限与风险。更新本地服务、隔离迁移、自动化测试和当前说明。

## 不涉及范围

不使用真实文件或真实发布，不开放页面、HTTP 路由、网关、清单、执行器和生产许可。不确认候选、不写正式标签、不补全、不归档、不回填或改写历史。不接入 AI、不调整既有 ADR、不部署、不迁移共享库。

## 影响分析

没有新增跨模块依赖。受信 File 会话按操作独立核验主体、方案、目标、范围、全部字段与合成材料。生产默认拒绝，高风险质量依据未批准时禁止启用。试运行数据不进入正式流程，拒绝须记原因，审计不得包含合成原文。

## 验证边界

已确认由应用服务和隔离 PostgreSQL 检查保存重开、并发、授权、停用、版本及零正式写入，按需用公开领域行为检查业务约束，检查 File 宿主直调和未开放的远程入口。构建受影响工程并检查架构、目录和链接。隔离授权不证明真实网关及用户权限已接入。

## 最终实施结果

[本地服务](../../../../aspnet-core/modules/file/src/Nexus.File.Application/Recognition/SchemeVersionAppService.cs)提供单份合成材料试运行及读取、指定版本对照、当前选择、发布、停用和回退。受信 File 会话需要[逐项独立许可](../authorization.md)，服务和契约明确禁远程。仅隔离测试宿主模拟授权。实际 HTTP 方法及路由、清单、运行配置、角色、执行器和网关映射均未增加。没有文件、目录、补全、Worker 或 AI 调用。普通确认路由未实现，受限试运行不能交给这些流程。[验证用例](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Recognition/SchemeVersionTests.cs)限 File 本地执行，不代表真实管理员、网关、浏览器或生产授权已经联调。

### 隔离存储

[迁移](../../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations/20261227152746_SchemeVersions.cs)使用本机缓存 dotnet-ef 10.0.6 和 DbMigrator 离线生成，运行时为 10.0.11，工具报告补丁版本差异。SchemeDrafts 增加独立选择修订和可空的当前版本指针，不设置默认启用版本。SchemeVersions 限定同一方案及草稿修订只能发布一次，当前指针使用同方案复合外键。规则与定义快照为 JSONB。SchemeTrials 不连接文件、标签值、正式确认或任务，独立保存合成材料、候选、计数和到期时间。隔离库随测试销毁，不运行长期留存任务。降级将删除试运行及版本历史，回退需停写并保留同一时点的备份，不在共享环境执行。

### 自动化验收经过

- FR06.2 先由缺少本地契约和授权类型的编译错误开始，在独立作用域重开合成试运行，核对候选 A123、定义修订和计数。普通确认草案路由直调为 404。比较 PostgreSQL public 下除 SchemeTrials 之外全部表的内容，未新增正式子值、标签、补全、归档、操作历史或任务。
- FR06.1 初次缺少版本和选择返回类型。实现后发布版本 1、编辑并发布版本 2、比较两份配置、回退到版本 1、停用和重开历史均通过。选择修订从 0 变为 4，草稿编辑不切换版本。
- FR06.3 起初缺少普通风险依据仍能发布。改为核验由受信许可方明确列举的草稿修订与全部目标定义修订，未知及高风险禁止启用，包括回退。隔离演练要求所有目标取得合格候选。缺少试运行和全部拒绝的试运行均拒绝发布。首轮复测夹具只恢复了第一版的普通风险资格，第二版被质量策略拦截，补齐第二版测试许可后通过。
- FR06.3 复现缺少写入字段许可仍可生成试运行，已要求本次 RunTrial 完整写许可。ReadVersion 还需明确的历史定义可见许可。逐操作撤权、目标撤权、材料撤回和换版、授权过期、范围越界、超时、停用权限独立验证通过。
- FR06.3 复现定义变化时管理者无法取得停用所需修订。当前定义变更后，旧试运行不能发布，新试运行也不能继承旧定义的普通风险资格。已选版本无效时返回不可用原因和选择修订，允许获准的操作者停用，历史版本仍保留原定义。旧版回退、分类停用后的试运行与发布均拒绝。
- FR06.3 在隔离宿主推进时钟至授权材料到期点，续发许可不能复用旧试运行。使用 File 宿主的 TimeProvider 提供统一 UTC 时间。两个并发发布只允许一个成功，发布和停用争用同一选择修订时一个成功、另一个返回版本冲突。旧草稿试运行不能配合新修订发布。日志区分草稿与目标修订、试运行 ID、变更前后选择和实际主体。拒绝时只记录错误码或异常类别和必要标识，不记录原文。受理日志不单独证明工作单元提交。

### 本地验证入口

从 aspnet-core/ 执行。沿用 Docker Testcontainers PostgreSQL 16，每个测试独立创建和销毁隔离库。先还原涉及的测试工程及依赖。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
file=modules/file/test/Nexus.File.IntegrationTests
dotnet build services/src/Nexus.DbMigrator --no-restore -m:1
dotnet build "$file" --no-restore -m:1
dotnet test "$file" --no-build -m:1 \
  --filter 'FullyQualifiedName~SchemeVersion|FullyQualifiedName~SchemeDraft|FullyQualifiedName~TagProfile|FullyQualifiedName~Bootstrap.MigrationTests'
for suite in Domain Application EntityFrameworkCore; do
    dotnet test "modules/file/test/Nexus.File.$suite.Tests" --no-restore -m:1
done
dotnet test test/Nexus.Architecture.Tests -m:1
```

### FR06.4 构建和回归

- Build Verification · DbMigrator、File.IntegrationTests 及涉及的 File 模块、API 和 Worker 工程构建通过，零警告、零错误。
- Integration Test · 隔离宿主 20 项通过，包括版本 6 项、草稿及默认拒绝 6 项、标签定义 7 项和空库迁移 1 项。仅有受信 File 会话时七个版本操作均拒绝，MVC 未发布版本服务。
- Unit Test · 领域 44 项、应用 8 项通过。
- Static Analysis · EF 模型与迁移快照一致性 1 项、架构 183 项通过。合计 256 项，零失败、零跳过。核对 9 份 Markdown 的 159 个本地链接、目录及 Git 空白。没有引入跨模块依赖或修改现有授权清单。
- 仅在工单工作树验证以上范围。未启动真实网关联调，未运行全仓回归或共享库迁移，GitHub 证据回填和集成验收另计。
