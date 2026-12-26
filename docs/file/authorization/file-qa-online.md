# 在线问答的版本许可与交付

[工单 04](../../../.scratch/ai-file-qa/issues/04-online-delegation.md)在隔离环境接入[在线委派](../../iam/authorization/file-qa-online.md)。申请委派时，IAM 校验双方当前权限。实际读取时，File 重建调用参数，请 IAM 复核并消费证明，再查租户内同一文件和版本的当前状态与许可。

## 配置与发布

依照[联合约定](../../ai/assistant/file-qa-review.md)配置 File:Authorization:Authority、Revision 和 FileQaSite。OnlineTarget 保存目标执行器凭据，OnlineClientId 与 OnlineRoleId 固定受信在线服务客户端及角色。生产及共享环境保持关闭。

全局授权管理员在 File:Authorization:ServiceGrantAdministrators 中逐项配置 RoleId、Scope=global、FileId、Principal=online、VersionScope=fixed、VersionId 与 Purposes 数组。整件需另配 VersionScope=wholeFile 并省略 VersionId。只给获准范围内的 qa 授权。独立授予来源查看、服务授予与撤销功能、行范围及字段。发布者必须核对已有角色和操作覆盖，新增操作默认关闭。

| 实际操作 | 业务入口 | 功能 |
| --- | --- | --- |
| POST /api/file/files/{fileId}/delegate-grants | File.VersionGrant.GrantService | GrantCaller |
| DELETE /api/file/files/{fileId}/delegate-grants/{grantId} | File.VersionGrant.RevokeService | RevokeCaller |
| POST /internal/file/files/{fileId}/versions/{versionId}/qa/check | FileRead.Check | QaCheck |
| GET /internal/file/files/{fileId}/versions/{versionId}/qa/metadata | FileRead.Metadata | QaMetadata |
| GET /internal/file/files/{fileId}/versions/{versionId}/qa/content | FileRead.Content | QaContent |

服务管理经用户站点和目标双重核验。读取使用独立 HTTPS 内网通道，不向站点代理开放。仅接受 File 受众机器令牌、X-Nexus-Upstream-Proof、X-Nexus-Call-Id 和明确的 requireCurrent=false。无会话委派、实参被替换或证明已用时拒绝。按[契约](file-qa.draft.yaml)分别返回空响应、指定版元数据或无下载头的原始流。多份分配只在命中同一用途的许可后合并各自能读的字段。缺失用户或服务许可均不交付。依赖故障和未知约束拒绝，不回退到站点下载。
