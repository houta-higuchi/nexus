# 指定文件问答等待与恢复

## 变更背景

依照[批准范围](../../../ai/assistant/changes/0073-file-qa-approval.md)实施[工单 11](../../../../.scratch/ai-file-qa/issues/11-wait-recovery.md)，补齐未就绪原版资料的等待与重启。

## 变更内容与范围

IAM 复核 Cancel 与代用户任务的数据用途，按已评审的 Tasks 字段契约开放本人任务创建顺序的独立排序授权选项，扩展真实 SSO 和 File 浏览器联调。复用 06 任务委派与 10 问答契约，仅在隔离环境使用测试资料。

## 不涉及范围

不开放生产、企业资料、索引、原文交付、最新版本、共享知识库或新格式。不保留用户令牌。

## 影响分析

沿用[联合契约](../../../ai/assistant/file-qa-review.md)。FileQa.Cancel 及任务操作默认关闭。站点和任务执行器独立配置，任务按受保护发起关系与当前许可复核，File 仍按原版双 ID、qa 用途及用户和机器许可交集决定。独立发布者按当前基线发布，逐项确认启用和实际授权。

## 最终实施结果

在[现有委派](../file-qa-jobs.md#文件等待的数据用途)上支持 FileQa.Run 提交后的逐用途复核。独立配置的 taskData 执行器只能验证与其 Worker 配对的受保护 taskId 和发起人。复用当前应用、功能、角色数据范围和字段审核。FileQa.Cancel、FileQa.Tasks 与 FileQa.Ack 由网关和站点分别核对，关联系统按本人、租户、原资料再次鉴权。File 仍校验两次任务回查，不获得索引许可。回退须停任务提交与领取，再停用新增操作及专用执行器。

在 aea6fbfb 上通过[真实 SSO 浏览器联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileWaitBrowserTests.cs) 1/1、IAM 架构 5/5 及 .NET 通用架构 183/183，均无跳过。独立进程恢复前撤回 RunFileQa 或停用账户，均无正文读取或模型外发。允许任务的每次跨服务调用均验证两跳机器回查成功。退出后原浏览器取回返回 401，重新登录且仍获准才可读取。在线角色撤权后旧答案拒绝读取。取消命令经网关和直调核验，错误字段拒绝。任务列表先经网关和直调成功，收回独立 sort 后两者均返回 403。构建、清单及路由检查通过。

首次回查因 IAM 在启动时读取可信源、夹具在启动后才配置地址而返回 503。改为启动前预留端口并配置，保留 HTTPS 和机器授权检查。首次任务列表因隐藏字段无法选择排序权限返回 403。按[字段上限](../../../ai/assistant/file-qa-review.md)仅新增 Assistant / FileQa / FileQa.Tasks / QaConversation / Read / tasks 下 createdAt 的 sort 选项，未放开读取及其他字段。相关角色仍须单独授权。联调结果与范围见 [Assistant 0083](../../../ai/assistant/changes/0083-wait-recovery.md)。
