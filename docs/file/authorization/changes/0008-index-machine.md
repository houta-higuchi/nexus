# 0008 独立索引机器读取文件

## 变更背景

[批准记录](../../../ai/assistant/changes/0073-file-qa-approval.md) A 组工单 05 需要真实隔离服务验证索引机器。01 已有版本资格核验，尚缺机器读取。

## 变更内容与范围

增加 FileRead 对指定版的 GET index/metadata 与 index/content，绑定实际路径、索引机器、受信决策和本地许可。独立复核，不交付下载头或地址。

## 不涉及范围

不开放用户委派、代用户任务、共享检索、消息同步、企业资料或生产切换。保留已批准 ADR。

## 影响分析

依赖[联合评审稿](../../../ai/assistant/file-qa-review.md)的 IAM 与 File 公开 HTTP 契约。FileRead 与 04 共用清单，操作默认关闭。隔离发布时独立核对基线、机器角色、操作启用、字段及本地授权。通过真实 IAM、WebGateway、File 和 Node 的公开 HTTP 及审计检查同版、越界、身份替换、撤权和故障。

## 最终实施结果

[部署说明](../index-machine.md)列出两项索引入口、受信配置、手动启用和回退。按 03 的本地许可仓储核验 index 主体、用途及版本范围。File 在一次调用内绑定实际操作和双 ID，受控流无下载头、地址或重定向。清单、OpenAPI 的方法、路径、用途、字段和默认关闭状态已核对。

.NET 解决方案串行构建通过。机器读取与原资格联调 2/2，同版 V3 成功，未授权 V4、伪造上游、直接应用调用、越用途、仅有问答许可、失配决策及 IAM 不可用均拒绝。原令牌在撤回后不能再取得名称或正文。File 领域 19/19，解决方案架构 183/183，声明文件流返回类型后再次通过索引读取与 IAM 架构 6/6。

使用隔离身份、临时数据库、Redis 和磁盘。[联调入口](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定版索引机器)开启 NEXUS_NODE_FILE_ACCESS=1。Node 经匿名管道转发到实际 AuthServer、WebGateway、IAM 和 File TestServer，未验证生产网络或 TLS。结果仅覆盖工单 05 与原机器资格，不代表 T10 整体、用户委派、共享索引或上线。
