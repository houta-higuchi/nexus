# 另询最新版本与换版保护

## 变更背景

按[0073 批准范围](../../../ai/assistant/changes/0073-file-qa-approval.md)实施[工单 12](../../../../.scratch/ai-file-qa/issues/12-latest-version.md)，避免等待或交付期间把过期结果当作最新版本。

## 变更内容与范围

File 受限读取和资源许可核验接入[联合契约](../../../ai/assistant/file-qa-review.md)中的 FileQa.Latest、FileRead.Current 和 requireCurrent。用户显式选择原范围内一份文件，新会话独立绑定获准版本。复用指定版等待，读取、模型外发和首次交付前核对条件。

## 不涉及范围

不自动追版，不改原会话，不接入企业资料、生产环境、其他格式或知识库同步。

## 影响分析

[File 授权说明](../file-qa-online.md#另询最新版本)补充只供在线委派调用的 GET /internal/file/files/{fileId}/qa/current。File 目标复核前解析指针，IAM 响应后在同一读取快照内确认指针、实际版本、双方许可和字段，再返回元数据。无 File 数据迁移。

清单默认关闭，隔离验收单独授权。沿用在线和代用户委派，Current 只给在线委派，File 解析指针并向 IAM 补充 resolvedVersionId。无法确认时隐藏，无跨模块实现依赖。

## 最终实施结果

在 68d57d01 上新增在线委派专用 Current。只开放默认关闭的清单项。File 将实际版本送交 IAM 复核，校验决策回显，并在读取许可和元数据的同一个可重复读事务中再次确认版本。在线与任务读取逐次绑定 requireCurrent，任务不得调用 Current。无 File 迁移。

[真实浏览器测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileLatestBrowserTests.cs) 1/1 通过。V3 另询只返回 V4，V5 发布后读取前与模型外发前的 File 检查分别返回 404，无 V5 正文读取，显式固定 V4 仍可处理。撤销在线端 QaCurrent 后无法查询新版，缺失授权决策的 resolvedVersionId 时拒绝交付。预览仍走独立的原版行范围。受影响 .NET 工程构建、IAM 架构 5/5、通用架构 183/183 与清单检查通过。限隔离环境，未切换生产。
