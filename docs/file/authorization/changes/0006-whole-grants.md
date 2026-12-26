# 0006 整个文件授权及剩余资格

## 变更背景

[工单 03](../../../../.scratch/ai-file-qa/issues/03-whole-file-grants.md)依据[联合批准](../../../ai/assistant/changes/0073-file-qa-approval.md)补充指定版管理，处理后续版本和多来源撤回。

## 变更内容与范围

按[组 A 管理入口前四项](../../../ai/assistant/file-qa-review.md)增加 FileGrants 清单、整件授予与撤回、指定版来源及用户站点余权查询。升级 File 许可持久化和资格核验、File Admin 面板与真实站点联测。

## 不涉及范围

不代其他工单开通服务管理、委派、读取、单版拒绝或目录继承。不切换生产、共享环境或企业数据。

## 影响分析

按[公开契约](../file-qa.draft.yaml)使用 [IAM 0148](../../../iam/authorization/changes/0148-whole-grants.md)决策。新增操作默认关闭，必须另配整件管理范围及跨组织只读调查范围。单租户隔离库升级前停写备份，旧行保持 fixed，只有索引行映射为 index。回退关闭入口、保留历史和审计并隔离旧节点。

## 最终实施结果

已实现[管理与查询流程](../whole-grants.md)。FileGrants 前四个操作与原 VersionGrants 分别发布。网关为站点用户分别预判两个菜单权限。File 对指定版、整个文件、调查范围逐一核对。撤销按许可 ID 与原路径执行，余权只读查询保留所有仍有效的用户来源。

首次领域测试因缺少可空版本及主体信息编译失败，补齐后 GrantTests 通过 3/3。使用 dotnet-ef 10.0.6、运行时 10.0.11 生成迁移，检查快照只改 VersionGrant。旧行回填固定范围，新增有效行含空值的唯一约束。存在无法表示的新范围或服务行时禁止降级。DbMigrator 构建 0 警告、0 错误。

[真实联测](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/WholeGrantTests.cs)首次缺少 FileGrants，接通后测得 Transfer 切换后的追加上传被拒绝。保留原入口限制，V1～V3 与同内容副本通过切换前的 HTTP 上传准备，V4～V6 通过切换后上传互异内容的新文件，再由 [File 隔离夹具](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Fixtures/VersionPublication.cs)使用原业务版本发布服务追加并提交。IAM 联测仅链接测试夹具，生产依赖不变。指定 V3 与整件许可均保留时，V4 命中的只有整件许可。共享内容的另一文件和未授予的预览用途均被拒绝。撤销一处仍显示另一角色，撤销最后一处后下次请求拒绝。改授 V1、V2、V3、V5 后 V4 和后续 V6 仍拒绝。对照两次撤销日志的操作、文件、用途、许可 ID 和决策 ID。

NEXUS_BROWSER=1 运行 WholeGrantTests，隔离浏览器与 HTTP 联测通过 1/1。File Admin 明确确认整件授权，刷新后读取许可，查询指定用户余权，撤销后自动复查并再次刷新。页面与用户实际访问结果一致。

File Admin 初次页面测试未找到整件按钮，在本机高负载下等待后关闭。接入页面并串行复测，corepack pnpm test 通过 52/52，包括未确认不提交、只读来源无撤销和调查按钮。typecheck 与 build 通过。

本票分支复验通过。dotnet build Nexus.slnx 零警告、零错误。架构测试 183/183，File 许可领域 3/3、错误处理 1/1。NEXUS_BROWSER=1 复跑 VersionGrantTests 和 IAM 集成架构检查合计 8/8。静态核对 FileGrants 前四项的 HTTP 方法、路径、操作、功能、数据用途和默认停用配置，变更文档本地链接及 git diff --check 通过。仅覆盖隔离设计范围，未切换生产。
