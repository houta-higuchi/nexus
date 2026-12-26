# 0079 三种身份读取同一版本

## 变更背景

[联合评审批准](0073-file-qa-approval.md)后，04～06 分别具备独立验证。[工单 07](../../../../.scratch/ai-file-qa/issues/07-same-version-access.md)要求对同一份隔离手册核对授权、交付和审计。

## 变更内容与范围

在 IAM 集成测试复用真实 IAM、File、网关、Assistant 任务和 Knowledge 索引客户端。对同一 V3 分别收窄用户、在线调用服务、Worker 和机器权限，检查同次快照、独立重试与恢复、凭据混用、预热后换人及授权中断。复验 06 合入后的通用架构检查。

## 不涉及范围

不接入企业数据、共享环境或生产，不更改授权设计、清单模板和生产配置，不扩展问答生成、预览下载或重排，不宣告 T10、R0 或 Phase 2 通过。

## 影响分析

仅在隔离测试按[批准范围](../file-qa-review.md)启用既有操作与独立角色。复用公开 HTTP、任务入口、实际响应与授权审计，不新增运行时依赖、业务入口或访问权。

## 最终实施结果

[同版用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#三种身份读取同一-v3)在同一个已发布目录上装配隔离角色。第 06 票的在线调用只获 FileRead.Check，初次尝试签发 FileRead.Content 时收到 403。本票单独加入该操作和机器站点的 FileRead.IndexMetadata、FileRead.IndexContent，保留原有清单模板与默认关闭状态。

Node 24.19.0 与 pnpm 10.33.4 离线锁定安装，AI API 和 Knowledge 构建通过。第 06 票合入后的 f8a5a108 基线通用 .NET 架构检查通过 183/183。同步 7b64a745 后重新冻结安装并构建 AI API 及其项目引用、IAM 集成工程和引用的宿主。启用 NEXUS_NODE_FILE_ACCESS=1，三身份联调 1/1、IAM 架构检查 5/5 通过。

- [联调场景](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/TaskDelegationTests.cs)用同一组 AuthServer、IAM、WebGateway、File、PostgreSQL 和 Redis，上传四版可区分的隔离文本，固定 V3。Node 在线委派、Worker 和 Knowledge 分别取得该版正文。[响应与审计核对](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/SameVersionReads.cs)从真实许可来源取标识，用调用号、链路号和决策号关联 IAM 与 File，核对实际主体、用途、版本和命中的用户与服务或机器许可。
- 同一在线服务读过 V3 后，换有操作资格却无本地许可的第二名用户只能得到 404。单独撤回在线许可后 Worker 仍可读。撤回 Worker 许可再重启 Node，恢复与重试均重新签发，并在目标返回 404，重新授权后才成功。撤回用户许可后两种委派都失效，机器仍可按索引用途读取。换机器令牌、伪造任务标识均被拒。
- 通过测试传输在 IAM 已提交目标服务决策后收窄索引角色，本次仍返回 V3，原令牌下一次经网关和直调均为 403。恢复角色后再撤回本地索引许可，均为 404。网关凭据失效和 File 接收决策中断时返回 503。网关拒绝时请求未到达 File。拒绝响应无文件名、正文、地址、下载头或重定向。
- 测试使用匿名管道与 TestServer 转送真实请求，未验证生产网络、浏览器或后续历史、模型、重排、预览及下载链路。完整 T10 和 R0 仍待后续联调。
