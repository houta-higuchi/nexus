# 0075 独立索引机器读取文件

## 变更背景

[批准记录](../../../ai/assistant/changes/0073-file-qa-approval.md) A 组工单 05 需要真实隔离服务验证索引机器。01 已有版本资格核验，尚缺机器读取。

## 变更内容与范围

Knowledge 通过独立索引客户端获取 File 受众令牌，按双 ID 逐次读取元数据和原文。限制固定 HTTPS 服务地址、响应类型和大小，拒绝代理用户。

## 不涉及范围

不开放用户委派、代用户任务、共享检索、消息同步、企业资料或生产切换。保留已批准 ADR。

## 影响分析

依赖[联合评审稿](../../../ai/assistant/file-qa-review.md)的 IAM 与 File 公开 HTTP 契约。FileRead 与 04 共用清单，操作默认关闭。隔离发布时独立核对基线、机器角色、操作启用、字段及本地授权。通过真实 IAM、WebGateway、File 和 Node 的公开 HTTP 及审计检查同版、越界、身份替换、撤权和故障。

## 最终实施结果

[Knowledge 索引读取器](../../knowledge/design.md#隔离验证的索引机器)通过 @nexus/file-access 取得单一 File 受众令牌，按顺序访问受控元数据与内容。身份、用途、地址不可由业务请求指定。接入点默认未装配，不写入共享索引。

Node 24.19.0 与 pnpm 10.33.4 通过冻结安装与依赖检查。file-access 和 Knowledge 分别通过构建及类型检查。额外启动的全工作区构建因本机负载过高主动停止，不计入通过项。file-access 10/10，Knowledge 接入临时 PostgreSQL 16 和真实页面读取服务复跑 29/29，无跳过。.NET 解决方案构建、机器读取与原资格联调 2/2 通过。Node 验证获准 V3 的原文字节，在元数据和内容之间撤回许可后只返回 denied，不交付部分资料。

使用隔离身份、临时数据库、Redis 和磁盘。[联调入口](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定版索引机器)开启 NEXUS_NODE_FILE_ACCESS=1。Node 经匿名管道转发到实际 AuthServer、WebGateway、IAM 和 File TestServer，未验证生产网络或 TLS。结果仅覆盖工单 05 与原机器资格，不代表 T10 整体、用户委派、共享索引或上线。
