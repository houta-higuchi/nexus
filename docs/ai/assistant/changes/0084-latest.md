# 另询最新版本与换版保护

## 变更背景

按[0073 批准范围](../../../ai/assistant/changes/0073-file-qa-approval.md)实施[工单 12](../../../../.scratch/ai-file-qa/issues/12-latest-version.md)，避免等待或交付期间把过期结果当作最新版本。

## 变更内容与范围

助手前端、Assistant 与 File 访问适配器接入[联合契约](../../../ai/assistant/file-qa-review.md)中的 FileQa.Latest、FileRead.Current 和 requireCurrent。用户显式选择原范围内一份文件，新会话独立绑定获准版本。复用指定版等待，读取、模型外发和首次交付前核对条件。

## 不涉及范围

不自动追版，不改原会话，不接入企业资料、生产环境、其他格式或知识库同步。

## 影响分析

[助手入口](../file-answer.md#另询最新版本)使用本人范围，原会话读取与单文件另询分别核验。新增来源会话、请求唯一约束与首次交付状态，须先迁移再启用。未确认首次交付时继续要求当前版。

清单默认关闭，隔离验收单独授权。沿用在线和代用户委派，Current 只给在线委派，File 解析指针并向 IAM 补充 resolvedVersionId。无法确认时隐藏，无跨模块实现依赖。

## 最终实施结果

在 68d57d01 上实施。浏览器只传原会话范围内的单个文件 ID 和请求 ID。显式另询创建独立会话，数据库按本人、来源会话和请求去重，旧会话、旧版引用与固定选版不变。完成响应发送成功后记录首次交付，若登记失败仍保留当前版条件。按[上线与回退说明](../file-answer.md#另询最新版本)执行 Assistant 迁移。File 与 IAM 的变更见 [0016](../../../file/authorization/changes/0016-latest.md) 和 [0158](../../../iam/authorization/changes/0158-latest.md)。

[真实浏览器测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileLatestBrowserTests.cs) 1/1 通过。Chrome 经 SSO 进入 File Admin，固定 V3 回答 75℃，另询后按需解析并交付 V4 的 65℃。在同一次 V5 发布时，分别保留未读、模型发送前和已生成未交付三条任务。前两条在 File 拒绝，第三条不得从快照、历史或事件交付。已确认新版可见时返回 409 Recheck，撤销当前版权限后统一不可见。已交付 V4、另选固定 V4 和原 V3 仍按各自许可读取。执行器仅读取 V3 和 V4，受控模型未收到 V5。

Node 回归 77/77 和助手浏览器 12/12 通过，均无跳过。[按需处理](../../../../nodejs/services/ai-api/test/file-answer-processing.test.mjs)使用隔离 PostgreSQL、pgvector 核对全局索引没有新增候选。[知识库范围回归](../../../../nodejs/services/ai-api/test/latest.test.mjs)以合成来源和真实持久化确认仅选历史库不能从另一库取得最新版本。助手及 API 构建、类型检查、依赖与清单检查通过。

首次联调补齐代码相同的 IAM 管理端构建产物。重建隔离 PostgreSQL 后补启 vector 扩展并重新跑完整回归。独立复现 Playwright 对象转换自动附加的 $id 后，改在原 Chrome 页面内序列化 JSON 并核对精确响应字段。固定 V4 的快照与事件并发读取曾返回 503，已修复 IAM 的过期记录清理竞争并加严浏览器断言，同时核对页面、快照和事件。仅验证本机 TXT 和受控模型，不包含来源同步、正式 T16、生产切换或其他格式。
