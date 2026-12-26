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

实施中，待验证。

领域先行测试在缺少可空版本及主体信息时编译失败，补齐后 GrantTests 通过 3/3。使用 dotnet-ef 10.0.6 与运行时 10.0.11 生成迁移，检查快照仅改 VersionGrant，补旧行映射及降级保护。DbMigrator 构建 0 警告、0 错误。隔离联测待完成。
