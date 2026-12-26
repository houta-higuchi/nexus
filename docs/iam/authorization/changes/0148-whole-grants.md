# 0148 整件授权决策及指定用户资格调查

## 变更背景

[工单 03](../../../../.scratch/ai-file-qa/issues/03-whole-file-grants.md)按[组 A 批准](../../../ai/assistant/changes/0073-file-qa-approval.md)支持新管理操作与受限调查，保留原资格决策。

## 变更内容与范围

按[公开决策契约](../file-qa.draft.yaml)增加站点用户分支及管理操作网关预判、目标和调查人校验、相关角色字段能力及审计。与 [File 0006](../../../file/authorization/changes/0006-whole-grants.md)联测。

## 不涉及范围

不签发证明，不为机器或任务开放读取，不改既有分配，不发布到共享或生产环境。

## 影响分析

新增受限执行器与可调查用户配置，无跨模块实现依赖。FileGrants 独立发布，默认停用，额外核验角色功能、行与字段。仅允许确认完整范围的调查，限制管理委派。不授予用户任何隐含权限。

## 最终实施结果

已实现 FileQaProfile=site 专用执行器及 FileGrants 站点用户决策。仅允许明确授权的用户目标与全局只读调查范围，按同一事务核对调查人和目标用户当前站点分配，确认无资格才返回空结果。操作提示限制在同一分配。菜单分别预判 List 与 Sources。发布、启用、行字段配置及回退见 [File 部署说明](../../../file/authorization/whole-grants.md)。

[真实隔离联测](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/WholeGrantTests.cs)覆盖网关拒绝未到站点、直调服务及应用契约拒绝、超调查名单和文件版本范围拒绝。分别注入用途不符、来源缺失、分配缺失与决策不可用，File 不返回资格结论。授权、撤回后的资格与同一用户的实际请求一致，核对 IAM 授权审计及 File 两次撤销日志。

NEXUS_BROWSER=1 运行 WholeGrantTests，隔离浏览器与 HTTP 联测通过 1/1。File Admin 明确确认整件授权，刷新后读取许可，查询指定用户余权，撤销后自动复查并再次刷新。页面与用户实际访问结果一致。

本票分支复验通过。dotnet build Nexus.slnx 零警告、零错误。架构测试 183/183，File 许可领域 3/3、错误处理 1/1。NEXUS_BROWSER=1 复跑 VersionGrantTests 和 IAM 集成架构检查合计 8/8。静态核对 FileGrants 前四项的 HTTP 方法、路径、操作、功能、数据用途和默认停用配置，变更文档本地链接及 git diff --check 通过。仅覆盖隔离设计范围，未切换生产。
