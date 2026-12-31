# 指定文件会话撤权与历史搜索

## 变更背景

按[第 21 票](../../../../.scratch/ai-file-qa/issues/21-revoked-history.md)和[隔离实施批准](../../../ai/assistant/changes/0073-file-qa-approval.md)，旧结果、派生内容和引用均须依赖当前许可。

## 变更内容与范围

按[评审稿](../../../ai/assistant/file-qa-review.md)接通 GET /api/ai/file-qa/conversations 和 FileQa.Search，更新助手、IAM 授权、清单与隔离联调。经已确认的浏览器、HTTP、SSE 和授权记录验证已答后撤权与独立结果保留。

## 不涉及范围

不改 File 服务、个人会话、生产配置、审计历史或披露上限，不接入企业资料。

## 影响分析

新用户操作默认关闭。隔离首次发布按当前基线单独启用和授权，按本人、检索字段和排序字段核验。复用现有 File 在线委派与指定版核验，无新增跨模块依赖。无法确认来源时禁止输出依赖内容。

## 最终实施结果

[本人文件历史搜索](../file-qa-online.md#本人文件历史搜索)使用独立的 Assistant.FileQa.Search。仅允许受信网关和 service / site 执行器。为隐藏的 text 字段限定本操作的 filter 选项，沿用完整分配校验，不能借用其他角色的读取、检索或排序权限。未变更既有个人会话、File 端许可、委派凭据或生产角色。

[联调夹具](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#文件历史与回放撤权)按隔离首次发布启用，使用管理账号分别撤回原件的用户预览和问答许可。首次联调在重放旧请求时发现 Playwright 不能传递 JsonElement，已改为传递原始命令。在 e07e0be8 上执行 IAM 集成工程构建和[真实站点专项](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileHistoryBrowserTests.cs)，浏览器 1/1 和架构 5/5 通过，零跳过。撤回 text 过滤权后网关阻断、目标零到达，服务直调拒绝。允许和拒绝核对 IAM 审计。切换窄用户、注入 FileRead.Check 授权故障、撤销预览与问答的各项结果见 [Assistant 0093](../../../ai/assistant/changes/0093-revoked-history.md)。清单、路由、文档链接与差异检查通过。未发布共享环境或生产。
