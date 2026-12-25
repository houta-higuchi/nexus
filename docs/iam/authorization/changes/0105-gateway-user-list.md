# 0105 网关拦截用户列表

## 变更背景

按[实施批准](0002-implementation.md)和[工单 05](../../../../.scratch/iam-authorization/issues/05-gateway-user-list.md)，已登录用户无管理资格时应在转发前拒绝，直连与应用服务仍各自校验。

## 变更内容

复用现有管理契约声明，提供 IAM 管理路由与用户准入决策协议。真实 WebGateway 识别入口并在 YARP 前预判，服务按实际操作和独立验证的凭据复核。

## 变更范围

IAM API 宿主、管理入口、已有本地授权契约及其实现、WebGateway 和 BFF、隔离集成测试、运行配置与接入文档。既有网关关联回放依赖同一测试流量，随目录及决策请求更新计数与父子追踪断言。

## 不涉及范围

不迁移 File，不拆分现有 IAM 功能码，不改变分配、会话、数据权限或业务表，不实现通用选择器、缓存与动态管理，不接触共享数据库。

## 影响分析

网关仅使用受信 HTTPS 配置及协议凭据，依赖 IAM 协议可用性，不访问模块内部。沿用现有用户会话和管理授权，无法确认授权返回 503。保留管理操作审计与相关性标识。

## 验证边界

按[已确认测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，T04 在 WebGateway HTTP 边界观察拒绝状态、目标请求数及实际列表。T05 经协议、服务直连与应用契约验证主体、操作和声明缺失的拒绝，网关测试不能替代直连验证。T21 构建与架构测试覆盖依赖及契约，不替代业务授权验收。仅使用隔离 PostgreSQL 和 Redis。

## 最终实施结果

[IAM 管理入口接入](../api-permission.md#iam-管理入口接入)已实现。网关和 IAM API 使用独立技术凭据，发布者、普通用户及未配置的网关均不能直接取得预判许可。为同时保持现有管理路由可用和未登记路径关闭，内置管理目录复用实际控制器上的契约声明。没有新增数据库表或向角色授予权限。当前协议限 IAM 用户模式和网关阶段，服务内部直接验证用户会话及操作，未开放任意外部服务或 File 的授权目录。

### 回归过程

- [真实 WebGateway 用户列表](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GatewayAuthorizationTests.cs)先复现无功能权时业务请求数为 1。接入预判后降为 0。随后注入网关调用凭据失效，复现用户收到错误的 401，改按协议错误码映射为 503。
- 直连检查先复现合法用户携带错误操作时可读取列表。服务按实际动作比对，仅允许相符的操作头。未指定操作头也需经过原有完整授权。协议检查发现相同权限的两次决策使用不同快照，改用当前主体、API、目录版本和本次授权的有效权限集生成指纹，每次决策仍有独立标识。
- 初次通用架构检查报告四个文件目录不符合规范，已迁入 HttpApi 的 Controllers/Authorization 目录。

### 验证结果

- 在 aspnet-core 下执行 `dotnet restore Nexus.slnx -m:1`、`dotnet build Nexus.slnx --no-restore -m:1`。合入 `f4abbf2` 后构建 0 警告、0 错误。按 `dotnet test <项目> --no-build -m:1` 验证通用架构 158/158，IAM Application 20/20。
- 集成测试使用独立 PostgreSQL 和 Redis，按 `FullyQualifiedName~GatewayAuthorizationTests|FullyQualifiedName~Gateway.CorrelationTests|FullyQualifiedName~Gateway.SiteSessionTests|FullyQualifiedName~Gateway.GatewayTests|FullyQualifiedName~IntegrationTests.Architecture` 筛选，16/16 通过，0 项跳过。包含协议资格、目录版本、真实用户列表、转发计数、站点隔离、双向 TLS 及 IAM 装配。
- 未登录、无功能权、无准入、路径未登记分别返回 401、403、403、404。网关凭据失效或未配置时返回 503。所有拒绝均未增加业务请求数。有权时按用户名过滤后只返回 reader，业务端收到一次请求。直连和应用调用均拒绝无权限用户，缺失声明的应用操作也被拒绝。
- 既有遥测回放脚本通过 `python3 -m py_compile` 静态检查。实际双向 TLS 和关联链路由 [CorrelationTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/CorrelationTests.cs) 验证。未启动独立 SigNoz 平台回放，平台面板结果不计入本工单证据。未修改前端实现，浏览器及全量集成回归由集成分支统一执行。
